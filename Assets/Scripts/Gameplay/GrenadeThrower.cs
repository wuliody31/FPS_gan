using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using FPSGan.Core;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// EMP 手雷（SPEC §7.6）：G 投掷，两个投掷能力里"对范围造成伤害"的那个（另一个是 BlinkThrower 的瞬移信标）。数值来自 CombatConfig.player。
    /// 抬手期间不能开火；出手后按引信时间引爆，只影响敌人：范围伤害 + 脉冲（狗 / 枪兵瘫痪、无人机坠毁、精英露出散热口）。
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
        BlinkThrower blink;
        bool automated;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Detonated = null;

        void Awake()
        {
            weapon = GetComponent<Weapon>();
            stim = GetComponent<StimPack>();
            health = GetComponent<Health>();
            blink = GetComponent<BlinkThrower>();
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
            if (blink != null && blink.IsRaising) return false; // 两只手各忙各的不行：一次只抬一样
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
            EmpGrenade.Spawn(origin, velocity, T.empFuse, T.empRadius, T.empHeight, T.empDamage, T.empDamageEdge, gameObject);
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
}
