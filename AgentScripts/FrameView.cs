using UnityEditor;
using UnityEngine;

/// <summary>把 Scene 视图对准地面上的一点，方便截图。用法：--entry FrameView.Run --args '[0, -20, 30]'（x, z, 视距）</summary>
public static class FrameView
{
    public static string Run(float x, float z, float size)
    {
        var sv = SceneView.lastActiveSceneView;
        if (sv == null) return "no scene view";
        sv.LookAt(new Vector3(x, 1f, z), Quaternion.Euler(32f, 0f, 0f), size, false, true);
        sv.Repaint();
        return "ok";
    }
}
