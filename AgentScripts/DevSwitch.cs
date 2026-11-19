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

    /// <summary>静音开关（占位音效）。agent 在不开自检 / bot 的情况下进 Play Mode 检查时先打开，免得电脑突然出声。</summary>
    public static string Mute(bool on)
    {
        EditorPrefs.SetBool("FPSGan.MuteAudio", on);
        return Get();
    }

    /// <summary>bot 切 B、C 的顺序："BC" / "CB"；"" = 哪个近先切哪个。</summary>
    public static string Order(string order)
    {
        EditorPrefs.SetString("FPSGan.AutoPlayBot.Order", order ?? "");
        return Get();
    }

    /// <summary>自检只跑哪几个探针（逗号分隔，例如 "relay,command"）；"" = 全跑。调单个探针时用，用完改回 ""。</summary>
    public static string Only(string probes)
    {
        EditorPrefs.SetString("FPSGan.DevSelfTest.Only", probes ?? "");
        return Get();
    }

    public static string Get()
    {
        string order = EditorPrefs.GetString("FPSGan.AutoPlayBot.Order", "");
        string only = EditorPrefs.GetString("FPSGan.DevSelfTest.Only", "");
        return $"selfTest={EditorPrefs.GetBool("FPSGan.DevSelfTest", false)} autoPlay={EditorPrefs.GetBool("FPSGan.AutoPlayBot.Enabled", false)} " +
               $"mute={EditorPrefs.GetBool("FPSGan.MuteAudio", false)} order={(order == "" ? "nearest" : order)} playing={EditorApplication.isPlaying} " +
               $"only={(only == "" ? "all" : only)}";
    }
}
