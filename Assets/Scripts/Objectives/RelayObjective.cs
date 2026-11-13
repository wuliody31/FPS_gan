using UnityEngine;
using UnityEngine.InputSystem;
using FPSGan.Core;

namespace FPSGan.Objectives
{
    /// <summary>
    /// relay 交互（SPEC §4.1）：
    /// - 靠近后按住 E 读条，基础 5 s；每名"协助"队友 −1.5 s（最低 2 s）。
    /// - 松手 / 离开不清零，进度每秒衰减 10%。
    /// - 读条完成 → GameState.CutRelay(id)，触发对应 flag（alert / blackout / reinforce_cancel）。
    /// - A 固定第一：B、C 在 A 切断前不可交互。
    /// </summary>
    public class RelayObjective : MonoBehaviour
    {
        [Header("数据")]
        public string relayId = "A";
        public bool fixedFirst;
        public float baseTime = 5f;
        public float assistBonusPerTeammate = 1.5f;
        public float minTime = 2f;
        public float decayRate = 0.10f;   // 每秒衰减 10% 进度
        public float interactRadius = 2.5f;
        public float lockoutUntilCut = -1f; // 大于 0 表示以此为 id 的 relay 未切断前锁定

        public float Progress { get; private set; }      // 0–1
        public bool IsCut { get; private set; }
        public bool IsInteracting => interacting;

        bool interacting;
        bool playerInRange;
        int assistingTeammates;
        bool automated;

        /// <summary>bot 用：等同于按住 E。走的是和真实按键相同的逐帧读条逻辑。</summary>
        public bool ExternalHold { get; set; }

        void Awake() => automated = DevFlags.Automated;

        /// <summary>队友"协助"指令是否生效（§5.3）。M2b 接入，接口先留着。</summary>
        public void SetAssistingCount(int count) => assistingTeammates = Mathf.Max(0, count);

        /// <summary>测试 / bot 用：模拟"按住 E"推进给定秒数。</summary>
        public void DebugHold(float seconds)
        {
            var gs = GameState.Instance;
            if (gs == null || IsCut)
            {
                Debug.Log($"[RELAY] DebugHold ignored: gs={(gs != null)} cut={IsCut} locked={IsLocked(gs)}");
                return;
            }
            if (IsLocked(gs)) { Debug.Log($"[RELAY] {relayId} locked"); return; }

            float duration = Mathf.Max(minTime, baseTime - assistingTeammates * assistBonusPerTeammate);
            Progress = Mathf.Clamp01(Progress + seconds / duration);
            if (Progress >= 1f) Cut(gs);
        }

        /// <summary>测试 / bot 用：模拟松手，进度按衰减率倒退。</summary>
        public void DebugRelease(float seconds)
        {
            Progress = Mathf.Max(0f, Progress - decayRate * seconds);
        }

        void Update()
        {
            var gs = GameState.Instance;
            if (gs == null || IsCut) return;

            if (IsLocked(gs)) return;

            var player = GameObject.FindGameObjectWithTag("Player");
            if (player == null) return;

            playerInRange = Vector3.Distance(transform.position, player.transform.position) <= interactRadius;
            var kb = Keyboard.current;
            bool keyHeld = !automated && kb != null && kb.eKey.isPressed;
            interacting = playerInRange && (keyHeld || ExternalHold);

            if (interacting)
            {
                float duration = Mathf.Max(minTime, baseTime - assistingTeammates * assistBonusPerTeammate);
                Progress += Time.deltaTime / duration;
                if (Progress >= 1f)
                {
                    Progress = 1f;
                    Cut(gs);
                }
            }
            else if (Progress > 0f)
            {
                // 离开或被打断：每秒衰减 10%（不是清零）
                Progress = Mathf.Max(0f, Progress - decayRate * Time.deltaTime);
            }
        }

        bool IsLocked(GameState gs)
        {
            if (relayId == "A") return false;
            // B / C 在 A 未切断前锁定
            return lockoutUntilCut > 0f ? true : !gs.Alert;
        }

        void Cut(GameState gs)
        {
            IsCut = true;
            interacting = false;
            gs.CutRelay(relayId);
            Debug.Log($"[RELAY] {relayId} cut, flags alert={gs.Alert} blackout={gs.Blackout} reinforce_cancel={gs.ReinforceCancel}");
            var renderer = GetComponent<Renderer>();
            if (renderer != null)
            {
                var mat = new Material(Shader.Find("HDRP/Lit"));
                mat.SetColor("_BaseColor", new Color(0.3f, 0.3f, 0.3f));
                renderer.sharedMaterial = mat;
            }
        }

        void OnGUI()
        {
            if (IsCut) return;
            var gs = GameState.Instance;
            if (gs != null && IsLocked(gs) && playerInRange)
            {
                Label("需要先切断中继器 A", Color.gray);
                return;
            }
            if (!playerInRange) return;

            if (Progress <= 0f)
            {
                Label("按住 E 切断中继器", Color.white);
                return;
            }

            float w = 260f, h = 14f;
            var rect = new Rect((Screen.width - w) * 0.5f, Screen.height * 0.62f, w, h);
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = new Color(1f, 0.65f, 0.15f);
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width * Progress, rect.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(rect.x, rect.y - 22f, rect.width, 20f), $"切断中 {Progress * 100f:F0}%");
        }

        static GUIStyle centered;

        void Label(string text, Color color)
        {
            if (centered == null)
                centered = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 18 };
            var prev = GUI.color;
            GUI.color = color;
            GUI.Label(new Rect(0f, Screen.height * 0.62f, Screen.width, 24f), text, centered);
            GUI.color = prev;
        }
    }
}
