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

        [MenuItem("FPSGan/Build/Windows Smoke Build")]
        public static void BuildWindows()
        {
            var report = BuildPipeline.BuildPlayer(
                new[] { "Assets/Scenes/Bootstrap.unity" },
                "Build/FPS_gan.exe",
                BuildTarget.StandaloneWindows64,
                BuildOptions.None);

            Debug.Log("[BuildScript] 构建结果: " + report.summary.result);
            if (report.summary.result == BuildResult.Failed)
                Debug.LogError("[BuildScript] 构建失败，见上方错误。");
        }
    }
}
