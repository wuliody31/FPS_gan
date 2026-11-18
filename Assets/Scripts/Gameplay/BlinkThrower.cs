using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using FPSGan.Core;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// 瞬移信标：T 投掷，两个投掷能力里"产生位移"的那个（另一个是 GrenadeThrower 的 EMP 手雷）。数值来自 CombatConfig.player。
    /// 信标落到朝上的面上的那一刻，把人传到落点旁边最近的可站立位置（NavMesh 上、而且没被别的东西占着）。
    /// 落点周围没有能站人的地方（集装箱顶、围墙外）就不传送，信标返还。
    /// 传送本身没有声音：不算枪声，不会惊动周围的敌人——可以用来脱身，也可以摸到没察觉的敌人背后。脚步声和视线照常算。
    /// </summary>
    public class BlinkThrower : MonoBehaviour
    {
        [Tooltip("数值来源，由 SceneBuilder 赋值；为空时用代码默认值")]
        public CombatConfig config;

        public int Count { get; private set; }
        public int Max => T.blinkMax;
        public bool IsRaising { get; private set; }
        /// <summary>信标已经出手、还没落地。</summary>
        public bool InFlight => beacon != null;
        public int Thrown { get; private set; }
        /// <summary>成功传送了几次。</summary>
        public int Blinks { get; private set; }
        /// <summary>落点没法站人、被返还了几次。</summary>
        public int Refunds { get; private set; }

        /// <summary>传送完成：(出发点, 到达点)。HUD / 音效 / 统计用。</summary>
        public static event System.Action<Vector3, Vector3> Blinked;
        /// <summary>信标落在没法站人的地方，已返还：(落点)。</summary>
        public static event System.Action<Vector3> Fizzled;

        static readonly Color FlashColor = new Color(0.7f, 0.4f, 1f) * 6f;
        static readonly Collider[] Overlaps = new Collider[16];

        PlayerTuning T => config != null ? config.player : PlayerTuning.Default;

        PlayerMotor motor;
        CharacterController body;
        Weapon weapon;
        StimPack stim;
        Health health;
        GrenadeThrower grenades;
        BlinkBeacon beacon;
        bool automated;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Blinked = null;
            Fizzled = null;
        }

        void Awake()
        {
            motor = GetComponent<PlayerMotor>();
            body = GetComponent<CharacterController>();
            weapon = GetComponent<Weapon>();
            stim = GetComponent<StimPack>();
            health = GetComponent<Health>();
            grenades = GetComponent<GrenadeThrower>();
            Count = Mathf.Min(T.blinkStart, T.blinkMax);
            automated = DevFlags.Automated;
        }

        void Update()
        {
            var kb = automated ? null : Keyboard.current; // 自检 / bot 在跑时不读真实键盘
            if (kb != null && kb.tKey.wasPressedThisFrame) TryThrow();
        }

        /// <summary>朝准星方向扔一个。没有了、正在抬手、上一个还在飞、正在打针 / 扔 EMP、已阵亡时返回 false。</summary>
        public bool TryThrow() => Begin(null);

        /// <summary>bot / 测试用：扔向一个点，信标正好落在那里。</summary>
        public bool TryThrowAt(Vector3 point) => Begin(point);

        bool Begin(Vector3? at)
        {
            if (IsRaising || InFlight || Count <= 0 || !isActiveAndEnabled) return false;
            if (health != null && health.IsDead) return false;
            if (stim != null && stim.IsUsing) return false;
            if (grenades != null && grenades.IsRaising) return false; // 一次只抬一样
            StartCoroutine(Throw(at));
            return true;
        }

        IEnumerator Throw(Vector3? at)
        {
            IsRaising = true;
            Count--;
            if (weapon != null) weapon.Suppressed = true;
            yield return new WaitForSeconds(T.blinkRaiseTime);
            IsRaising = false;
            if (weapon != null && (stim == null || !stim.IsUsing)) weapon.Suppressed = false;
            if (health != null && health.IsDead) yield break;

            var cam = weapon != null ? weapon.cam : Camera.main;
            Vector3 origin = cam != null ? cam.transform.position + cam.transform.forward * 0.6f : transform.position + Vector3.up * 1.5f;
            Vector3 velocity;
            if (at.HasValue)
            {
                // 解抛物线：飞行时间按出手速度估，到点时正好落在目标上
                Vector3 flat = at.Value - origin;
                flat.y = 0f;
                float t = Mathf.Clamp(flat.magnitude / Mathf.Max(1f, T.blinkThrowSpeed), 0.35f, Mathf.Max(0.4f, T.blinkMaxFlight * 0.8f));
                velocity = (at.Value - origin) / t - 0.5f * Physics.gravity * t;
            }
            else
            {
                Vector3 fwd = cam != null ? cam.transform.forward : transform.forward;
                velocity = fwd * T.blinkThrowSpeed + Vector3.up * 3f;
            }

            Thrown++;
            beacon = BlinkBeacon.Spawn(origin, velocity, T.blinkMaxFlight, this);
        }

        /// <summary>信标落地了（由 BlinkBeacon 调用）：找得到落脚点就传送，找不到就返还。</summary>
        internal void OnBeaconLanded(Vector3 point)
        {
            beacon = null;
            if (!isActiveAndEnabled || (health != null && health.IsDead)) return;

            if (motor != null && TryFindStandPoint(point, out var destination))
            {
                Vector3 from = transform.position;
                motor.Teleport(destination + Vector3.up * 0.1f);
                Blinks++;
                ExplosionFlash.Spawn(from + Vector3.up, 1.6f, FlashColor, 0.25f);
                ExplosionFlash.Spawn(destination + Vector3.up, 1.6f, FlashColor, 0.25f);
                Blinked?.Invoke(from, destination);
            }
            else
            {
                Count = Mathf.Min(T.blinkMax, Count + 1);
                Refunds++;
                Fizzled?.Invoke(point);
            }
        }

        /// <summary>落点旁边最近的、站得下一个人的位置：先看 NavMesh 上离落点最近的点，被占着就在它周围一圈里找。</summary>
        bool TryFindStandPoint(Vector3 point, out Vector3 destination)
        {
            destination = point;
            if (!NavMesh.SamplePosition(point, out var hit, Mathf.Max(0.5f, T.blinkSnapRadius), NavMesh.AllAreas)) return false;
            if (CanStandAt(hit.position)) { destination = hit.position; return true; }

            // 落点上有东西（敌人、油桶、队友）：挪开一步
            for (int i = 0; i < 8; i++)
            {
                float angle = i * 45f * Mathf.Deg2Rad;
                Vector3 beside = hit.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 1.5f;
                if (!NavMesh.SamplePosition(beside, out var near, 1f, NavMesh.AllAreas)) continue;
                if (!CanStandAt(near.position)) continue;
                destination = near.position;
                return true;
            }
            return false;
        }

        /// <summary>脚踩在 ground 上时，身体的胶囊里有没有别的碰撞体（自己的不算）。</summary>
        bool CanStandAt(Vector3 ground)
        {
            float radius = body != null ? body.radius : 0.4f;
            float height = body != null ? body.height : 1.8f;
            float low = radius + 0.15f; // 抬高一点：不把地面本身算进去
            Vector3 a = ground + Vector3.up * low;
            Vector3 b = ground + Vector3.up * Mathf.Max(low, height - radius);
            int n = Physics.OverlapCapsuleNonAlloc(a, b, radius * 0.95f, Overlaps, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (!Overlaps[i].transform.IsChildOf(transform)) return false;
            return true;
        }

        /// <summary>拾取 / 战利品：加 amount 个，不超过上限。返回实际加了几个。</summary>
        public int Add(int amount)
        {
            int before = Count;
            Count = Mathf.Min(T.blinkMax, Count + Mathf.Max(0, amount));
            return Count - before;
        }

        void OnDisable()
        {
            // 抬手途中被禁用（阵亡）：协程停了，别把状态卡住；还在飞的信标作废
            IsRaising = false;
            if (beacon != null) Destroy(beacon.gameObject);
            beacon = null;
        }
    }
}
