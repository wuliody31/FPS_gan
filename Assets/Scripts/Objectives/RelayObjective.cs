using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using FPSGan.Core;
using FPSGan.Gameplay;

namespace FPSGan.Objectives
{
    /// <summary>
    /// relay 交互（SPEC §4.1）。数值来自 CombatConfig.relay。
    /// - 靠近后按住 E 读条；每名正在"协助"的队友缩短读条时间（指令见 Squad.SquadOrders）。
    /// - 第一次开始读条会拉响警报（AlarmRaised）：预兆之后一波敌人赶来。
    /// - 松手 / 离开不清零，进度按比例衰减；读条时挨打会被打断一小段时间。
    /// - 读条完成 → GameState.CutRelay(id)，触发对应 flag（alert / blackout / reinforce_cancel）。
    /// - A 固定第一：B、C 在 A 切断前不可交互。
    /// </summary>
    public class RelayObjective : MonoBehaviour
    {
        [Tooltip("数值来源，由 SceneBuilder 赋值；为空时用代码默认值")]
        public CombatConfig config;
        public string relayId = "A";
        public bool fixedFirst;

        public static readonly List<RelayObjective> All = new List<RelayObjective>();
        /// <summary>某个 relay 第一次开始读条。</summary>
        public static event System.Action<RelayObjective> AlarmRaised;
        public static event System.Action<RelayObjective> Interrupted;
        public static event System.Action<RelayObjective> Completed;

        public float Progress { get; private set; }      // 0–1
        public bool IsCut { get; private set; }
        public bool IsInteracting { get; private set; }
        public bool PlayerInRange { get; private set; }
        public bool HasRaisedAlarm { get; private set; }
        /// <summary>被打断后还要等多久才能继续读条。</summary>
        public float InterruptRemaining { get; private set; }
        public float InteractRadius => T.interactRadius;
        public bool IsLocked => relayId != "A" && (GameState.Instance == null || !GameState.Instance.Alert);

        /// <summary>bot 用：等同于按住 E。走的是和真实按键相同的逐帧读条逻辑。</summary>
        public bool ExternalHold { get; set; }

        RelayTuning T => config != null ? config.relay : RelayTuning.Default;

        Transform player;
        Health playerHealth;
        Renderer lamp;
        Renderer beam;
        MaterialPropertyBlock mpb;
        bool automated;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            All.Clear();
            AlarmRaised = null;
            Interrupted = null;
            Completed = null;
        }

        void Awake()
        {
            automated = DevFlags.Automated;
            var lampT = transform.Find("Lamp");
            if (lampT != null) lamp = lampT.GetComponent<Renderer>();
            var beamT = transform.Find("Beam");
            if (beamT != null) beam = beamT.GetComponent<Renderer>();
            mpb = new MaterialPropertyBlock();
        }

        void OnEnable() { if (!All.Contains(this)) All.Add(this); }

        void OnDisable()
        {
            All.Remove(this);
            if (playerHealth != null) playerHealth.Damaged -= OnPlayerDamaged;
        }

        /// <summary>现在有几名队友站在旁边帮忙读条（§5.3 的"协助"指令；走到跟前才算）。</summary>
        public int AssistingTeammates => Squad.SquadOrders.AssistingCount(this);

        /// <summary>当前读满一次需要的秒数：每名协助的队友缩短 assistBonusPerTeammate，不低于 minTime。</summary>
        public float Duration => Mathf.Max(T.minTime, T.baseTime - AssistingTeammates * T.assistBonusPerTeammate);

        void Update()
        {
            UpdateLamp();

            var gs = GameState.Instance;
            if (gs == null || IsCut || gs.IsOver) { IsInteracting = false; return; }

            if (!BindPlayer()) return;

            Vector3 d = player.position - transform.position;
            d.y = 0f;
            PlayerInRange = d.magnitude <= T.interactRadius;

            if (InterruptRemaining > 0f) InterruptRemaining -= Time.deltaTime;

            var kb = automated ? null : Keyboard.current;
            bool held = ExternalHold || (kb != null && kb.eKey.isPressed);
            // 倒地的人读不了条；正在扶人的时候 E 归扶人用（倒地的队友就躺在 relay 旁边时，先救人）
            IsInteracting = held && PlayerInRange && !IsLocked && InterruptRemaining <= 0f &&
                            playerHealth != null && !playerHealth.IsOut && !Downable.PlayerReviving;

            if (IsInteracting)
            {
                if (!HasRaisedAlarm)
                {
                    HasRaisedAlarm = true;
                    AlarmRaised?.Invoke(this);
                }

                Progress += Time.deltaTime / Duration;
                if (Progress >= 1f)
                {
                    Progress = 1f;
                    Cut(gs);
                }
            }
            else if (Progress > 0f)
            {
                // 松手、离开或被打断：按比例衰减（不是清零），所以撤下来打一会儿再回来是合法选择
                Progress = Mathf.Max(0f, Progress - T.decayRate * Time.deltaTime);
            }
        }

        bool BindPlayer()
        {
            if (player != null) return true;
            var go = GameObject.FindGameObjectWithTag("Player");
            if (go == null) return false;
            player = go.transform;
            playerHealth = go.GetComponent<Health>();
            if (playerHealth != null) playerHealth.Damaged += OnPlayerDamaged;
            return true;
        }

        void OnPlayerDamaged(float damage, float remaining)
        {
            if (!IsInteracting) return;
            InterruptRemaining = T.interruptSeconds;
            IsInteracting = false;
            Interrupted?.Invoke(this);
        }

        void Cut(GameState gs)
        {
            IsCut = true;
            IsInteracting = false;
            gs.CutRelay(relayId);
            Debug.Log($"[RELAY] {relayId} cut, flags alert={gs.Alert} blackout={gs.Blackout} reinforce_cancel={gs.ReinforceCancel}");
            Completed?.Invoke(this);
        }

        /// <summary>顶灯：锁定时暗；可用时橙色；读条时快闪；警报后发红；切断后熄灭。</summary>
        void UpdateLamp()
        {
            // 光柱只在"现在能切"的时候亮：B、C 的位置要切断 A 之后才知道
            if (beam != null) beam.enabled = !IsCut && !IsLocked;
            if (lamp == null) return;
            Color c;
            if (IsCut) c = Color.black;
            else if (IsLocked) c = new Color(0.3f, 0.3f, 0.35f) * 0.5f;
            else if (IsInteracting) c = new Color(1f, 0.6f, 0.1f) * (10f + 8f * Mathf.Sin(Time.time * 25f));
            else if (HasRaisedAlarm) c = new Color(1f, 0.1f, 0.05f) * (7f + 5f * Mathf.Sin(Time.time * 8f));
            else c = new Color(1f, 0.55f, 0.1f) * 9f;
            lamp.GetPropertyBlock(mpb);
            mpb.SetColor("_EmissiveColor", c);
            lamp.SetPropertyBlock(mpb);
        }

        // ---------- 测试入口：只推进 / 回退进度，不拉警报 ----------

        /// <summary>测试用：把进度推进"按住 seconds 秒"的量。不触发警报、不看距离。</summary>
        public void DebugHold(float seconds)
        {
            var gs = GameState.Instance;
            if (gs == null || IsCut) return;
            if (IsLocked) { Debug.Log($"[RELAY] {relayId} locked"); return; }

            Progress = Mathf.Clamp01(Progress + seconds / Duration);
            if (Progress >= 1f) Cut(gs);
        }

        /// <summary>测试用：模拟松手 seconds 秒，进度按衰减率倒退。</summary>
        public void DebugRelease(float seconds)
        {
            Progress = Mathf.Max(0f, Progress - T.decayRate * seconds);
        }
    }
}
