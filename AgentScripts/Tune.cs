using System.Globalization;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using FPSGan.Core;

/// <summary>
/// 读 / 改 CombatConfig.asset 里的单个数值，不动其他字段（所以不会冲掉用户在 Inspector 里的手调）。
///   script run --file AgentScripts/Tune.cs --entry Tune.Get --args '["dog.chaseSpeed"]'
///   script run --file AgentScripts/Tune.cs --entry Tune.Set --args '["dog.chaseSpeed", 8.5]'
///   script run --file AgentScripts/Tune.cs --entry Tune.SetCapBase --args '[4, 6, 8, 10]'  # 散兵预算的基数（已切 0 / 1 / 2 / 3 个 relay）
///   script run --file AgentScripts/Tune.cs --entry Tune.Cards                              # 列出遭遇卡牌组
///   script run --file AgentScripts/Tune.cs --entry Tune.ResetGroup --args '["dog"]'   # 把一整组恢复成代码里的初始值
/// 路径是"组.字段"，组为 player / dog / drone / elite / gunner / mate / relay / alarm / director。改完资产后，把 CombatConfig.cs 里的初始值也改成一样的。
/// Play 途中改也立即生效（运行中的角色每帧读资产）。
/// </summary>
public static class Tune
{
    const string Path = "Assets/Data/CombatConfig.asset";

    static CombatConfig Load() => AssetDatabase.LoadAssetAtPath<CombatConfig>(Path);

    static bool Resolve(CombatConfig cfg, string path, out object group, out FieldInfo field, out string error)
    {
        group = null; field = null; error = null;
        var parts = path.Split('.');
        if (parts.Length != 2) { error = $"FAIL: path must be group.field, got '{path}'"; return false; }
        var groupField = typeof(CombatConfig).GetField(parts[0]);
        if (groupField == null) { error = $"FAIL: no group '{parts[0]}'"; return false; }
        group = groupField.GetValue(cfg);
        field = group.GetType().GetField(parts[1]);
        if (field == null) { error = $"FAIL: no field '{parts[1]}' in {parts[0]}"; return false; }
        return true;
    }

    public static string Get(string path)
    {
        var cfg = Load();
        if (cfg == null) return "FAIL: CombatConfig.asset not found";
        if (!Resolve(cfg, path, out var group, out var field, out var error)) return error;
        var v = field.GetValue(group);
        if (v is int[] arr) return $"{path} = [{string.Join(", ", arr)}]";
        return $"{path} = {System.Convert.ToString(v, CultureInfo.InvariantCulture)}";
    }

    public static string Set(string path, float value)
    {
        var cfg = Load();
        if (cfg == null) return "FAIL: CombatConfig.asset not found";
        if (!Resolve(cfg, path, out var group, out var field, out var error)) return error;

        object before = field.GetValue(group);
        if (field.FieldType == typeof(float)) field.SetValue(group, value);
        else if (field.FieldType == typeof(int)) field.SetValue(group, Mathf.RoundToInt(value));
        else return $"FAIL: {path} is {field.FieldType.Name}, only float / int can be set here";

        EditorUtility.SetDirty(cfg);
        AssetDatabase.SaveAssets();
        return $"{path}: {System.Convert.ToString(before, CultureInfo.InvariantCulture)} -> " +
               $"{System.Convert.ToString(field.GetValue(group), CultureInfo.InvariantCulture)}";
    }

    /// <summary>散兵预算的基数：已切 0 / 1 / 2 / 3 个 relay 时各是多少威胁点。</summary>
    public static string SetCapBase(int cut0, int cut1, int cut2, int cut3)
    {
        var cfg = Load();
        if (cfg == null) return "FAIL: CombatConfig.asset not found";
        string before = string.Join(", ", cfg.director.capBase);
        cfg.director.capBase = new[] { cut0, cut1, cut2, cut3 };
        EditorUtility.SetDirty(cfg);
        AssetDatabase.SaveAssets();
        return $"director.capBase: [{before}] -> [{cut0}, {cut1}, {cut2}, {cut3}]";
    }

    /// <summary>列出牌组：每张卡的 id、内容和威胁点。改牌组在 Inspector 里改 CombatConfig.asset 的 director.cards。</summary>
    public static string Cards()
    {
        var cfg = Load();
        if (cfg == null) return "FAIL: CombatConfig.asset not found";
        var a = cfg.alarm;
        var parts = new System.Collections.Generic.List<string>();
        foreach (var c in cfg.director.cards)
            parts.Add($"{c.id}: {c.dogs} dogs + {c.drones} drones + {c.gunners} gunners = " +
                      $"{c.dogs * a.dogThreat + c.drones * a.droneThreat + c.gunners * a.gunnerThreat} pts{(c.blackoutOnly ? " (blackout only)" : "")}");
        return string.Join(" | ", parts);
    }

    public static string ResetGroup(string group)
    {
        var cfg = Load();
        if (cfg == null) return "FAIL: CombatConfig.asset not found";
        var groupField = typeof(CombatConfig).GetField(group);
        if (groupField == null) return $"FAIL: no group '{group}'";
        groupField.SetValue(cfg, System.Activator.CreateInstance(groupField.FieldType));
        EditorUtility.SetDirty(cfg);
        AssetDatabase.SaveAssets();
        return $"{group}: reset to the defaults in CombatConfig.cs";
    }
}
