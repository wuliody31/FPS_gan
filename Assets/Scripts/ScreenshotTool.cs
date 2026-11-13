using UnityEngine;
using UnityEngine.InputSystem;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace FPSGan
{
    /// <summary>
    /// 截图反馈闭环。
    ///
    /// - Play 时按 F12 截图（2x 超采样）到 &lt;项目&gt;/Screenshots/
    /// - 或代码里直接调 ScreenshotTool.CaptureNow()
    /// - 或菜单 FPSGan/Capture/Now (Play Mode)
    ///
    /// agent 用图像工具读 Screenshots/*.png 判断画面，改光照/材质后重截，循环到满意。
    /// 本工程只启用新 Input System（legacy Input 会抛异常），所以用 Keyboard.current。
    /// </summary>
    public class ScreenshotTool : MonoBehaviour
    {
        static int counter = 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void EnsureExists()
        {
            if (FindFirstObjectByType<ScreenshotTool>() == null)
            {
                var go = new GameObject("[ScreenshotTool]");
                go.AddComponent<ScreenshotTool>();
                DontDestroyOnLoad(go);
            }
        }

        void Update()
        {
            if (Keyboard.current != null && Keyboard.current.f12Key.wasPressedThisFrame)
                CaptureNow();
        }

        /// <summary>立即截图，保存到 &lt;项目&gt;/Screenshots/shot_&lt;时间戳&gt;_&lt;序号&gt;.png</summary>
        public static void CaptureNow()
        {
            var dir = System.IO.Path.Combine(Application.dataPath, "..", "Screenshots");
            System.IO.Directory.CreateDirectory(dir);
            var path = System.IO.Path.Combine(dir,
                $"shot_{System.DateTime.Now:yyyyMMdd_HHmmss}_{counter++}.png");
            ScreenCapture.CaptureScreenshot(path, 2); // 2 = 2x 超采样
            Debug.Log("[ScreenshotTool] saved: " + path);
        }

#if UNITY_EDITOR
        [MenuItem("FPSGan/Capture/Now (Play Mode)")]
        public static void MenuCaptureNow() => CaptureNow();
#endif
    }
}
