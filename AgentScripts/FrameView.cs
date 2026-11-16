using UnityEditor;
using UnityEngine;

/// <summary>
/// 把 Scene 视图对准地面上的一点，方便截图。
///   --entry FrameView.Run --args '[0, -20, 30]'      斜俯视（x, z, 视距）
///   --entry FrameView.Top --args '[0, -20, 60]'      接近正俯视，检查布局用
/// </summary>
public static class FrameView
{
    public static string Run(float x, float z, float size) => Look(x, z, size, 32f);
    public static string Top(float x, float z, float size) => Look(x, z, size, 80f);

    static string Look(float x, float z, float size, float pitch)
    {
        var sv = SceneView.lastActiveSceneView;
        if (sv == null) return "no scene view";
        sv.LookAt(new Vector3(x, 1f, z), Quaternion.Euler(pitch, 0f, 0f), size, false, true);
        sv.Repaint();
        return "ok";
    }
}
