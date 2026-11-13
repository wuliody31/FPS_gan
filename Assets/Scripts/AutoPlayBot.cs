using UnityEngine;
using System.IO;
using System.Text;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace FPSGan
{
    /// <summary>
    /// 玩法反馈闭环：自动试玩 + 帧率监控 + 关卡日志。
    ///
    /// 用法：菜单 FPSGan/Autoplay/Toggle Enabled 开启后进 Play，bot 自动推进，
    /// 把"是否通关 / 崩溃 / 帧率 / 卡点"写进 &lt;项目&gt;/Autoplay/*.log。
    /// agent 读该 log 判断玩法是否跑通，再针对性修。
    ///
    /// 开关存 EditorPrefs：静态字段进 Play Mode 会被域重载重置，EditorPrefs 不会，
    /// 所以开一次就一直开着，直到再次切换。
    /// </summary>
    public class AutoPlayBot : MonoBehaviour
    {
#if UNITY_EDITOR
        const string EnabledPrefKey = "FPSGan.AutoPlayBot.Enabled";
        public static bool Enabled
        {
            get => EditorPrefs.GetBool(EnabledPrefKey, false);
            set => EditorPrefs.SetBool(EnabledPrefKey, value);
        }
#else
        public static bool Enabled = false;
#endif

        public float fpsLogInterval = 5f;

        StringBuilder log = new StringBuilder();
        string logPath;
        float fpsTimer, fpsAccum;
        int fpsFrames;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void EnsureExists()
        {
            if (FindFirstObjectByType<AutoPlayBot>() == null)
            {
                var go = new GameObject("[AutoPlayBot]");
                var bot = go.AddComponent<AutoPlayBot>();
                DontDestroyOnLoad(go);
                bot.Init();
            }
        }

        void Init()
        {
            var dir = Path.Combine(Application.dataPath, "..", "Autoplay");
            Directory.CreateDirectory(dir);
            logPath = Path.Combine(dir, $"run_{System.DateTime.Now:yyyyMMdd_HHmmss}.log");
            Log($"[AutoPlayBot] enabled={Enabled}");
        }

        void Log(string msg) => log.AppendLine($"[{Time.time:F1}s] {msg}");

        /// <summary>供其他系统（如 Director 日志）写入同一份 log。</summary>
        public void AppendLine(string msg) => Log(msg);

        void Update()
        {
            // 帧率统计
            fpsAccum += Time.unscaledDeltaTime;
            fpsFrames++;
            fpsTimer += Time.unscaledDeltaTime;
            if (fpsTimer >= fpsLogInterval)
            {
                Log($"[FPS] {fpsFrames / fpsAccum:F1} @ {Time.time:F0}s");
                fpsTimer = 0; fpsAccum = 0; fpsFrames = 0;
            }

            if (!Enabled) return;

            // ===== TODO(agent): 在这里接入真实对象，驱动自动试玩 =====
            // 建议用 SceneBuilder 暴露的接口（GameState / Relay / Enemy 引用），
            // 按状态机推进：FindObjective → MoveTo → Interact → Combat → WinCheck。
            // 每过一个目标调 ReportCheckpoint("cut relay 1")；
            // 结束调 ReportWin() / ReportLose()。
            // ======================================================
        }

        /// <summary>记录一个可验证节点（如 "cut relay 1"）。</summary>
        public void ReportCheckpoint(string name) => Log($"[CHECKPOINT] {name}");

        /// <summary>自动试玩通关。</summary>
        public void ReportWin() { Log("[RESULT] WIN"); Flush(); }

        /// <summary>自动试玩失败。</summary>
        public void ReportLose() { Log("[RESULT] LOSE"); Flush(); }

        void Flush()
        {
            Log($"[AutoPlayBot] log -> {logPath}");
            File.WriteAllText(logPath, log.ToString());
        }

        void OnDestroy() => Flush();

#if UNITY_EDITOR
        [MenuItem("FPSGan/Autoplay/Toggle Enabled")]
        public static void Toggle()
        {
            Enabled = !Enabled;
            Debug.Log("[AutoPlayBot] Enabled = " + Enabled);
        }
#endif
    }
}
