using System.Collections.Generic;
using System.Linq;
using FPSGan.Core;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 布局里哪些障碍物还没有美术（ArtSet 里一项都对不上 → 运行时看到的是灰盒方块）。CheckArt 查的是"表里的每一项对不对"，这个查的是反过来的方向。
///   script run --file AgentScripts/CheckArtCoverage.cs --entry CheckArtCoverage.Run
/// 加了新的障碍物标签（比如 infill_layout.py 里新的 IFxxx 前缀）之后跑：greybox 要是 0。
/// </summary>
public static class CheckArtCoverage
{
    public static string Run()
    {
        var art = AssetDatabase.LoadAssetAtPath<ArtSet>(AssetRefs.ArtSetPath);
        var level = AssetDatabase.LoadAssetAtPath<LevelConfig>(AssetRefs.LevelConfigPath);
        if (art == null || level == null) return "ArtSet or LevelConfig missing";
        var missing = new List<string>();
        var byPrefab = new Dictionary<string, int>();
        for (int i = 0; i < level.obstacles.Length; i++)
        {
            var o = level.obstacles[i];
            var e = art.FindObstacle(o.kind.ToString(), o.label, o.size, i, out _);
            if (e == null) missing.Add($"{o.kind}:{o.label} {o.size.x:G3}x{o.size.y:G3}x{o.size.z:G3} @({o.position.x:F0},{o.position.z:F0})");
            else { byPrefab.TryGetValue(e.prefab.name, out int n); byPrefab[e.prefab.name] = n + 1; }
        }
        string top = string.Join(", ", byPrefab.OrderByDescending(p => p.Value).Take(14).Select(p => $"{p.Key} x{p.Value}"));
        return $"obstacles={level.obstacles.Length} greybox={missing.Count} [{string.Join("; ", missing.Take(40))}] | {top}";
    }
}
