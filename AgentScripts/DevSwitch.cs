using UnityEditor;

/// <summary>开关自检 / bot（EditorPrefs）。用法：script run --file AgentScripts/DevSwitch.cs --entry DevSwitch.Set --args '[true, false]'</summary>
public static class DevSwitch
{
    public static string Set(bool selfTest, bool autoPlay)
    {
        EditorPrefs.SetBool("FPSGan.DevSelfTest", selfTest);
        EditorPrefs.SetBool("FPSGan.AutoPlayBot.Enabled", autoPlay);
        return Get();
    }

    public static string Get() =>
        $"selfTest={EditorPrefs.GetBool("FPSGan.DevSelfTest", false)} autoPlay={EditorPrefs.GetBool("FPSGan.AutoPlayBot.Enabled", false)} playing={EditorApplication.isPlaying}";
}
