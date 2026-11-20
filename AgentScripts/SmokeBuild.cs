using UnityEditor;

/// <summary>
/// 打 Windows 冒烟包（Build/FPS_gan.exe）。构建会把编辑器卡住很久，所以这里只是"安排到下一帧开始"，马上返回：
///   unity command "script run" --file AgentScripts/SmokeBuild.cs --entry SmokeBuild.Start
/// 然后轮询 Build/build_result.txt：SCHEDULED → RUNNING → "Succeeded errors=0 …" / "Failed …"。
/// SmokeBuild.Scenes 把 Build Settings 里的场景表改成只有游戏场景排第一（模板的 OutdoorsScene 留在表里但不勾选）。
/// </summary>
public static class SmokeBuild
{
    public static string Start() => FPSGan.Editor.BuildScript.BuildWindowsDeferred();

    public static string Scenes()
    {
        const string game = FPSGan.Core.AssetRefs.BootstrapScene;
        var list = new System.Collections.Generic.List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(game, true) };
        foreach (var s in EditorBuildSettings.scenes)
            if (s.path != game) list.Add(new EditorBuildSettingsScene(s.path, false));
        EditorBuildSettings.scenes = list.ToArray();
        var parts = new System.Collections.Generic.List<string>();
        foreach (var s in EditorBuildSettings.scenes) parts.Add($"{(s.enabled ? "[x]" : "[ ]")} {s.path}");
        return string.Join(" | ", parts);
    }
}

public static class SmokeBuildCancel
{
    /// <summary>撤掉 Start 安排的那次构建（它用的是 delayCall；编辑器失焦时不一定会跑，留着的话等你点回编辑器它才突然开始）。</summary>
    public static string Run()
    {
        EditorApplication.delayCall -= FPSGan.Editor.BuildScript.BuildWindows;
        System.IO.File.WriteAllText("Build/build_result.txt", "CANCELLED");
        return "cancelled";
    }
}
