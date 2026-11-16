using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using FPSGan.Core;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// EMP 手雷（SPEC §7.6）：G 投掷。数值来自 CombatConfig.player。
    /// 抬手期间不能开火；出手后按引信时间引爆，只影响敌人：狗瘫痪、无人机坠毁、精英露出散热口。
    /// </summary>
    public class GrenadeThrower : MonoBehaviour
    {
        [Tooltip("数值来源，由 SceneBuilder 赋值；为空时用代码默认值")]
        public CombatConfig config;

        public int Count { get; private set; }
        public int Max => T.empMax;
        public bool IsRaising { get; private set; }
        public int Thrown { get; private set; }

        public System.Action Raised;
        /// <summary>有 EMP 引爆了：(中心, 半径, 影响到的敌人数)。HUD / 音效 / 统计用。</summary>
        public static event System.Action<Vector3, float, int> Detonated;

        PlayerTuning T => config != null ? config.player : PlayerTuning.Default;

        Weapon weapon;
        StimPack stim;
        Health health;
        bool automated;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Detonated = null;

        void Awake()
        {
            weapon = GetComponent<Weapon>();
            stim = GetComponent<StimPack>();
            health = GetComponent<Health>();
            Count = Mathf.Min(T.empStart, T.empMax);
            automated = DevFlags.Automated;
        }

        void Update()
        {
            var kb = automated ? null : Keyboard.current;
            if (kb != null && kb.gKey.wasPressedThisFrame) TryThrow();
        }

        /// <summary>朝准星方向扔一个。没有了、正在抬手、正在打针、已阵亡时返回 false。</summary>
        public bool TryThrow() => Begin(null);

        /// <summary>bot / 测试用：扔向一个点，引信烧完时正好落在那里。</summary>
        public bool TryThrowAt(Vector3 point) => Begin(point);

        bool Begin(Vector3? at)
        {
            if (IsRaising || Count <= 0 || !isActiveAndEnabled) return false;
            if (health != null && health.IsDead) return false;
            if (stim != null && stim.IsUsing) return false;
            StartCoroutine(Throw(at));
            return true;
        }

        IEnumerator Throw(Vector3? at)
        {
            IsRaising = true;
            Count--;
            if (weapon != null) weapon.Suppressed = true;
            Raised?.Invoke();
            yield return new WaitForSeconds(T.empRaiseTime);
            IsRaising = false;
            if (weapon != null && (stim == null || !stim.IsUsing)) weapon.Suppressed = false;
            if (health != null && health.IsDead) yield break;

            var cam = weapon != null ? weapon.cam : Camera.main;
            Vector3 origin = cam != null ? cam.transform.position + cam.transform.forward * 0.6f : transform.position + Vector3.up * 1.5f;
            Vector3 velocity;
            if (at.HasValue)
            {
                // 解抛物线：fuse 秒后正好到达目标点
                float t = Mathf.Max(0.2f, T.empFuse);
                velocity = (at.Value - origin) / t - 0.5f * Physics.gravity * t;
            }
            else
            {
                Vector3 fwd = cam != null ? cam.transform.forward : transform.forward;
                velocity = fwd * T.empThrowSpeed + Vector3.up * 3f;
            }

            Thrown++;
            EmpGrenade.Spawn(origin, velocity, T.empFuse, T.empRadius, gameObject);
        }

        /// <summary>拾取 / 战利品：加 amount 个，不超过上限。返回实际加了几个。</summary>
        public int Add(int amount)
        {
            int before = Count;
            Count = Mathf.Min(T.empMax, Count + Mathf.Max(0, amount));
            return Count - before;
        }

        void OnDisable()
        {
            // 抬手途中被禁用（阵亡）：协程停了，别把状态卡住
            IsRaising = false;
        }

        internal static void NotifyDetonated(Vector3 center, float radius, int affected) => Detonated?.Invoke(center, radius, affected);
    }

    /// <summary>飞行中的 EMP 手雷：一个会弹的小球，引信烧完就放出脉冲。</summary>
    public class EmpGrenade : MonoBehaviour
    {
        static Material bodyMat;

        float fuse, radius;
        float age;
        bool done;

        public static EmpGrenade Spawn(Vector3 origin, Vector3 velocity, float fuse, float radius, GameObject thrower)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "EmpGrenade";
            go.transform.position = origin;
            go.transform.localScale = Vector3.one * 0.14f;

            if (bodyMat == null)
            {
                bodyMat = new Material(Shader.Find("HDRP/Lit")) { hideFlags = HideFlags.DontSave };
                bodyMat.SetColor("_BaseColor", new Color(0.1f, 0.2f, 0.35f));
                if (bodyMat.HasProperty("_EmissiveColor")) bodyMat.SetColor("_EmissiveColor", new Color(0.2f, 0.7f, 1f) * 6f);
            }
            go.GetComponent<MeshRenderer>().sharedMaterial = bodyMat;

            // 不和扔的人自己碰撞
            var col = go.GetComponent<Collider>();
            if (thrower != null)
                foreach (var other in thrower.GetComponentsInChildren<Collider>())
                    Physics.IgnoreCollision(col, other);

            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.4f;
            rb.linearDamping = 0.1f;
            rb.angularDamping = 0.5f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.linearVelocity = velocity;

            var g = go.AddComponent<EmpGrenade>();
            g.fuse = fuse;
            g.radius = radius;
            return g;
        }

        void Update()
        {
            age += Time.deltaTime;
            if (!done && age >= fuse) Detonate();
        }

        void Detonate()
        {
            done = true;
            Vector3 center = transform.position;
            int affected = Pulse(center, radius);
            GrenadeThrower.NotifyDetonated(center, radius, affected);
            ExplosionFlash.Spawn(center, radius, new Color(0.25f, 0.7f, 1f) * 6f, 0.4f);
            SquadNoise.ReportLoud(center);
            Destroy(gameObject);
        }

        /// <summary>放出一次 EMP 脉冲：radius 内所有敌人各吃一次 OnEmp。返回影响到的数量。</summary>
        public static int Pulse(Vector3 center, float radius)
        {
            // 先收集再触发：OnEmp 可能让敌人从登记表里消失（无人机坠毁）
            var targets = new List<IEmpTarget>();
            foreach (var e in EnemyRegistry.All)
            {
                if (e == null || !e.IsAlive) continue;
                if (Vector3.Distance(e.AimPoint, center) > radius) continue;
                if (e is IEmpTarget t) targets.Add(t);
            }
            foreach (var t in targets) t.OnEmp(center);
            return targets.Count;
        }
    }

    /// <summary>EMP 拾取点（SPEC §7.6：C 区入口固定 1 个）：走过去自动把 EMP 补到上限，只能拿一次。</summary>
    public class EmpPickup : MonoBehaviour
    {
        public float radius = 1.8f;
        public int amount = 2;

        public static readonly List<EmpPickup> All = new List<EmpPickup>();
        public static event System.Action<EmpPickup> Taken;

        public bool Used { get; private set; }

        Transform player;
        GrenadeThrower thrower;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            All.Clear();
            Taken = null;
        }

        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() => All.Remove(this);

        void Update()
        {
            if (Used) return;
            if (player == null)
            {
                var go = GameObject.FindGameObjectWithTag("Player");
                if (go == null) return;
                player = go.transform;
                thrower = go.GetComponent<GrenadeThrower>();
            }
            if (thrower == null || thrower.Count >= thrower.Max) return; // 满了就留着，回头再来拿

            Vector3 d = player.position - transform.position;
            d.y = 0f;
            if (d.magnitude > radius) return;

            int got = thrower.Add(amount);
            Used = true;
            Debug.Log($"[PICKUP] {name}: EMP +{got}");
            Taken?.Invoke(this);
            foreach (var r in GetComponentsInChildren<Renderer>()) r.enabled = false;
        }
    }
}
