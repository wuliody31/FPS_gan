using UnityEditor;
using UnityEngine;

public static class FrameView
{
    public static string Run()
    {
        var sv = SceneView.lastActiveSceneView;
        if (sv == null) return "no scene view";
        sv.LookAt(new Vector3(0f, 1f, -66f), Quaternion.Euler(24f, 0f, 0f), 16f, false, true);
        sv.Repaint();
        return "ok";
    }
}
