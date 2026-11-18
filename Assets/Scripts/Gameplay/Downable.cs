using System.Collections.Generic;
using UnityEngine;
using FPSGan.Core;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// 倒地与扶起（SPEC §5.5）：挂在玩家和队友身上。数值在 CombatConfig.squad。
    /// HP 归零时先倒地（Health.IsDowned）：不再掉血，敌人不拿他当目标，开始流血计时。
    ///   有人在旁边扶满 reviveSeconds → 站起来，血量 reviveHP。被扶的时候流血暂停；没人扶的时候进度按 reviveDecay 往回掉（现在是 0：不掉）。
    ///   流血流完 → 真的死了（玩家 = 任务失败；队友 = 等下一次切断 relay 时重新部署）。
    ///   玩家倒地、而且没有一名队友能来救（都倒地 / 阵亡）→ soloLoseSeconds 后直接判负（SPEC §4.2）。
    /// 谁去扶：玩家按住 E（MateAid）；队友自己会去（SquadMate 的"扶人"）。
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class Downable : MonoBehaviour
    {
        [Tooltip("数值来源，由 SceneBuilder 赋值；为空时用代码默认值")]
        public CombatConfig config;

        /// <summary>场景里所有能倒地的人（启用着的）。</summary>
        public static readonly List<Downable> All = new List<Downable>();
        public static event System.Action<Downable> WentDown;
        public static event System.Action<Downable> GotUp;
        /// <summary>流血流完 / 无人能救，死了。</summary>
        public static event System.Action<Downable> BledOut;
        /// <summary>玩家正在扶人（按着 E、而且够得着）。这时 E 不读 relay。由 MateAid 写入。</summary>
        public static bool PlayerReviving;

        public Health Health { get; private set; }
        public bool IsDowned => Health != null && Health.IsDowned;
        public bool IsPlayer { get; private set; }
        public float BleedRemaining { get; private set; }
        /// <summary>扶起进度 0–1。</summary>
        public float ReviveProgress { get; private set; }
        /// <summary>这一刻有没有人在扶。</summary>
        public bool BeingRevived => Time.time - lastReviveTime < 0.25f;
        public GameObject Reviver { get; private set; }
        /// <summary>上一次是谁把我扶起来的（日志用）。</summary>
        public GameObject LastReviver { get; private set; }
        /// <summary>玩家倒地而且没有人能救：还有多少秒判负。不是这种情况时为 -1。</summary>
        public float HopelessRemaining { get; private set; } = -1f;
        /// <summary>本局倒地过几次。</summary>
        public int TimesDowned { get; private set; }

        SquadTuning S => config != null ? config.squad : SquadTuning.Default;

        float lastReviveTime = -99f;
        int lastReviveFrame = -1;
        float hopelessTime;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            All.Clear();
            WentDown = null;
            GotUp = null;
            BledOut = null;
            PlayerReviving = false;
        }

        void Awake()
        {
            Health = GetComponent<Health>();
            Health.canBeDowned = true;
            Health.Downed += OnDowned;
            Health.Revived += OnRevived;
            IsPlayer = CompareTag("Player");
        }

        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() => All.Remove(this);

        void OnDowned()
        {
            BleedRemaining = S.bleedSeconds;
            ReviveProgress = 0f;
            hopelessTime = 0f;
            HopelessRemaining = -1f;
            Reviver = null;
            TimesDowned++;
            Debug.Log($"[SQUAD] {name} downed, bleeding out in {BleedRemaining:F0} s");
            WentDown?.Invoke(this);
        }

        void OnRevived()
        {
            LastReviver = Reviver;
            ReviveProgress = 0f;
            HopelessRemaining = -1f;
            Reviver = null;
            Debug.Log($"[SQUAD] {name} back up, hp={Health.currentHP:F0}");
            GotUp?.Invoke(this);
        }

        void Update()
        {
            if (!Health.IsDowned) return;
            float dt = Time.deltaTime;
            bool revived = BeingRevived;

            if (!revived)
            {
                Reviver = null;
                ReviveProgress = Mathf.Max(0f, ReviveProgress - S.reviveDecay * dt);
            }

            if (IsPlayer)
            {
                if (SomeoneCanHelp())
                {
                    hopelessTime = 0f;
                    HopelessRemaining = -1f;
                }
                else
                {
                    hopelessTime += dt;
                    HopelessRemaining = Mathf.Max(0f, S.soloLoseSeconds - hopelessTime);
                    if (hopelessTime >= S.soloLoseSeconds)
                    {
                        Finish("倒地后无人能救");
                        return;
                    }
                }
            }

            // 被扶的时候流血暂停：SPEC 没写，但扶到一半流完了太冤
            if (!revived) BleedRemaining -= dt;
            if (BleedRemaining <= 0f) Finish("流血过多");
        }

        void Finish(string playerLoseReason)
        {
            BleedRemaining = 0f;
            Debug.Log($"[SQUAD] {name} died: {(IsPlayer ? playerLoseReason : "bled out")}");
            BledOut?.Invoke(this);
            if (IsPlayer) GameState.Instance?.Lose(playerLoseReason);
            Health.Kill();
        }

        /// <summary>还有没有站着的小队成员（不算自己）。</summary>
        bool SomeoneCanHelp()
        {
            foreach (var m in SquadRegistry.Members)
                if (m != null && m != Health && !m.IsOut) return true;
            return false;
        }

        /// <summary>
        /// reviver 这一帧在扶我：每帧调用。够不着（超过 reviveRange）、reviver 自己倒了、或者我没倒地，返回 false。
        /// 两个人同时扶不会更快：一帧只算一次。扶满就站起来。
        /// </summary>
        public bool TickRevive(GameObject reviver, float dt)
        {
            if (!Health.IsDowned || reviver == null) return false;
            Vector3 d = reviver.transform.position - transform.position;
            d.y = 0f;
            if (d.magnitude > S.reviveRange) return false;
            var rh = reviver.GetComponent<Health>();
            if (rh != null && rh.IsOut) return false;

            lastReviveTime = Time.time;
            if (lastReviveFrame == Time.frameCount) return true;
            lastReviveFrame = Time.frameCount;
            Reviver = reviver;
            ReviveProgress += dt / Mathf.Max(0.1f, S.reviveSeconds);
            if (ReviveProgress >= 1f) Health.GetUp(S.reviveHP);
            return true;
        }

        /// <summary>测试用：把流血计时改成还剩 seconds 秒。</summary>
        public void DebugSetBleed(float seconds) => BleedRemaining = seconds;
    }
}
