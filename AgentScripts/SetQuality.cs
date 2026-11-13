using UnityEditor;
using UnityEngine;

/// <summary>
/// 切换画质档（按名字：Performant / Balanced / High Fidelity），同时把 Standalone 平台的默认档设成同一个。
/// 用法：script run --file AgentScripts/SetQuality.cs --entry SetQuality.Set --args '["Performant"]'
/// </summary>
public static class SetQuality
{
    public static string Set(string levelName)
    {
        if (EditorApplication.isPlaying) return "REFUSED: editor is in Play Mode";

        var names = QualitySettings.names;
        int index = System.Array.IndexOf(names, levelName);
        if (index < 0) return $"FAIL: no quality level named '{levelName}' (have: {string.Join(", ", names)})";

        QualitySettings.SetQualityLevel(index, true);

        var asset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0];
        var so = new SerializedObject(asset);
        so.FindProperty("m_CurrentQuality").intValue = index;
        var map = so.FindProperty("m_PerPlatformDefaultQuality");
        bool standaloneSet = false;
        for (int i = 0; i < map.arraySize; i++)
        {
            var pair = map.GetArrayElementAtIndex(i);
            if (pair.FindPropertyRelative("first").stringValue != "Standalone") continue;
            pair.FindPropertyRelative("second").intValue = index;
            standaloneSet = true;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssets();
        return Get() + $" standaloneDefaultSet={standaloneSet}";
    }

    public static string Get()
    {
        var rp = QualitySettings.renderPipeline;
        return $"level={QualitySettings.names[QualitySettings.GetQualityLevel()]} pipeline={(rp != null ? rp.name : "null")}";
    }
}
