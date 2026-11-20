using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using System.Linq;

namespace FPSGan.Editor
{
    /// <summary>
    /// 编译 / 冒烟构建闭环。
    ///
    /// 编译检查（agent 用）：
    ///   Unity.exe -batchmode -nographics -quit -projectPath <项目路径> \
    ///     -executeMethod FPSGan.Editor.BuildScript.CompileAndReport
    ///
    /// 说明：`-executeMethod` 只在"本次编译成功"后才会执行。若编译失败，
    /// Unity 会把 `error CSxxxx` 打到日志并退出。agent 直接 grep "error CS" 即为编译反馈，
    /// 修完重跑，直到 0 error。
    ///
    /// 注意：编辑器打开着本工程时不要跑 batchmode（项目被占用会失败），
    /// 此时走 unity-pipeline 的 `script recompile` / `recompile_status`。
    /// </summary>
    public static class BuildScript
    {
        [MenuItem("FPSGan/Build/Compile Check (Batch)")]
        public static void CompileAndReport()
        {
            Debug.Log("[BuildScript] === COMPILE CHECK START ===");

            var scenes = AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Scenes" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .ToArray();
            Debug.Log($"[BuildScript] 场景数 = {scenes.Length}");
            foreach (var s in scenes)
                Debug.Log("[BuildScript]   " + s);

            Debug.Log("[BuildScript] SceneBuilder 存在: " + TypeExists("FPSGan.Core.SceneBuilder"));
            Debug.Log("[BuildScript] AssetRefs   存在: " + TypeExists("FPSGan.Core.AssetRefs"));
            Debug.Log("[BuildScript] GameState   存在: " + TypeExists("FPSGan.Core.GameState"));

            Debug.Log("[BuildScript] === COMPILE CHECK END ===");
            Debug.Log("[BuildScript] 若上方日志无 'error CS'，即编译通过。");
        }

        static bool TypeExists(string fullName)
        {
            foreach (var asm in System.AppDomain.CurrentDomain.GetAssemblies())
                if (asm.GetType(fullName) != null)
                    return true;
            return false;
        }

        /// <summary>
        /// Windows 冒烟包：只打游戏场景，输出到 Build/FPS_gan.exe（Build/ 不进版本库）。
        /// 打完之后用命令行参数跑自检 / bot（见 DevFlags）：FPS_gan.exe -selftest -quitwhendone -logFile Build/selftest.log
        /// 结果另写一份到 Build/build_result.txt：构建会把编辑器卡住几分钟到几十分钟，agent 靠轮询这个文件知道它完了没有。
        /// </summary>
        [MenuItem("FPSGan/Build/Windows Smoke Build")]
        public static void BuildWindows()
        {
            const string resultPath = "Build/build_result.txt";
            System.IO.Directory.CreateDirectory("Build");
            System.IO.File.WriteAllText(resultPath, "RUNNING");
            var started = System.DateTime.Now;

            var report = BuildPipeline.BuildPlayer(
                new[] { FPSGan.Core.AssetRefs.BootstrapScene },
                "Build/FPS_gan.exe",
                BuildTarget.StandaloneWindows64,
                BuildOptions.None);

            var s = report.summary;
            string line = $"{s.result} errors={s.totalErrors} warnings={s.totalWarnings} sizeMB={s.totalSize / 1048576f:F0} " +
                          $"seconds={(System.DateTime.Now - started).TotalSeconds:F0}";
            System.IO.File.WriteAllText(resultPath, line);
            Debug.Log("[BuildScript] 构建结果: " + line);
            if (s.result == BuildResult.Failed)
                Debug.LogError("[BuildScript] 构建失败，见上方错误。");
        }

        /// <summary>
        /// 给 agent 用：下一帧再开始构建，这次调用马上返回（构建期间编辑器不响应，等它的命令会超时）。
        /// </summary>
        public static string BuildWindowsDeferred()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "REFUSED: editor is in Play Mode";
            System.IO.Directory.CreateDirectory("Build");
            System.IO.File.WriteAllText("Build/build_result.txt", "SCHEDULED");
            EditorApplication.delayCall += BuildWindows;
            return "scheduled: poll Build/build_result.txt";
        }
    }
}
