using System.Globalization;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using FPSGan.Core;

/// <summary>
/// 读 / 改 CombatConfig.asset 里的单个数值，不动其他字段（所以不会冲掉用户在 Inspector 里的手调）。
///   script run --file AgentScripts/Tune.cs --entry Tune.Get --args '["dog.chaseSpeed"]'
///   script run --file AgentScripts/Tune.cs --entry Tune.Set --args '["dog.chaseSpeed", 8.5]'
///   script run --file AgentScripts/Tune.cs --entry Tune.SetWaves --args '[4, 5, 6]'        # 每波几只狗
///   script run --file AgentScripts/Tune.cs --entry Tune.SetDroneWaves --args '[0, 2, 2]'   # 每波几架无人机
///   script run --file AgentScripts/Tune.cs --entry Tune.SetGunnerWaves --args '[1, 2, 3]'  # 每波几名枪兵
///   script run --file AgentScripts/Tune.cs --entry Tune.ResetGroup --args '["dog"]'   # 把一整组恢复成代码里的初始值
/// 路径是"组.字段"，组为 player / dog / drone / elite / gunner / mate / relay / alarm。改完资产后，把 CombatConfig.cs 里的初始值也改成一样的。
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

    public static string SetWaves(int first, int second, int third)
    {
        var cfg = Load();
        if (cfg == null) return "FAIL: CombatConfig.asset not found";
        string before = string.Join(", ", cfg.alarm.dogsByRelaysCut);
        cfg.alarm.dogsByRelaysCut = new[] { first, second, third };
        EditorUtility.SetDirty(cfg);
        AssetDatabase.SaveAssets();
        return $"alarm.dogsByRelaysCut: [{before}] -> [{first}, {second}, {third}]";
    }

    public static string SetDroneWaves(int first, int second, int third)
    {
        var cfg = Load();
        if (cfg == null) return "FAIL: CombatConfig.asset not found";
        string before = string.Join(", ", cfg.alarm.dronesByRelaysCut);
        cfg.alarm.dronesByRelaysCut = new[] { first, second, third };
        EditorUtility.SetDirty(cfg);
        AssetDatabase.SaveAssets();
        return $"alarm.dronesByRelaysCut: [{before}] -> [{first}, {second}, {third}]";
    }

    public static string SetGunnerWaves(int first, int second, int third)
    {
        var cfg = Load();
        if (cfg == null) return "FAIL: CombatConfig.asset not found";
        string before = string.Join(", ", cfg.alarm.gunnersByRelaysCut);
        cfg.alarm.gunnersByRelaysCut = new[] { first, second, third };
        EditorUtility.SetDirty(cfg);
        AssetDatabase.SaveAssets();
        return $"alarm.gunnersByRelaysCut: [{before}] -> [{first}, {second}, {third}]";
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
