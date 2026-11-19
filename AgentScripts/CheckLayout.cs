using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using FPSGan.Core;

/// <summary>
/// 改完布局、重建场景（BakeNav.Run）之后跑：核对 LevelConfig 里所有"人要站 / 要走到"的功能点还在 NavMesh 上，
/// 而且从玩家出生点走得到。新加的障碍物压住了刷怪点、把路堵死了、屋顶下面没烘出 NavMesh，都会在这里报出来。
///   script run --file AgentScripts/CheckLayout.cs --entry CheckLayout.Run
/// 只读，不改任何东西。要在编辑模式、Bootstrap 场景开着的时候跑。
/// </summary>
public static class CheckLayout
{
    const string Path = "Assets/Data/LevelConfig.asset";

    public static string Run()
    {
        var cfg = AssetDatabase.LoadAssetAtPath<LevelConfig>(Path);
        if (cfg == null) return "FAIL: LevelConfig.asset not found";
        if (NavMesh.CalculateTriangulation().vertices.Length == 0) return "FAIL: no NavMesh loaded (open Bootstrap and run BakeNav.Run)";

        // (名字, 位置, 允许离 NavMesh 多远)。站人的点 1 m；点上本身摆着东西的（relay、补给箱、油桶）放宽到 3 m
        var points = new List<(string name, Vector3 pos, float tolerance)>();
        void Add(string name, Vector3 p, float tolerance) => points.Add((name, p, tolerance));

        Add("playerSpawn", cfg.playerSpawn, 1f);
        Add("exfilBeacon", cfg.exfilBeacon, 1f);
        Add("landingPad", cfg.landingPad, 1f);
        foreach (var r in cfg.relays) Add("relay " + r.id, r.position, 3f);
        foreach (var p in cfg.defenseEntrances) Add("entrance " + p.label, p.position, 1f);
        for (int i = 0; i < cfg.defenseSpawns.Length; i++) Add($"defenseSpawn {cfg.defenseSpawns[i].label}{i}", cfg.defenseSpawns[i].position, 1f);
        foreach (var p in cfg.enemySpawnPoints) Add("spawn " + p.label, p.position, 1f);
        foreach (var p in cfg.coverPoints) Add("cover " + p.label, p.position, 1f);
        foreach (var p in cfg.elitePosts) Add("elite " + p.label, p.position, 1f);
        foreach (var p in cfg.supplyPoints) Add("supply " + p.label, p.position, 3f);
        foreach (var p in cfg.barrelPoints) Add("barrel " + p.label, p.position, 3f);
        foreach (var p in cfg.empPickups) Add("pickup " + p.label, p.position, 1f);
        foreach (var route in cfg.patrolRoutes)
            for (int i = 0; i < route.waypoints.Length; i++) Add($"dog {route.label}[{i}]", route.waypoints[i], 1f);
        foreach (var route in cfg.gunnerPatrols)
            for (int i = 0; i < route.waypoints.Length; i++) Add($"gunner {route.label}[{i}]", route.waypoints[i], 1f);

        // 屋顶下面：屋顶中心正下方的地面要有 NavMesh（屋里走得进去）
        int roofs = 0;
        foreach (var o in cfg.obstacles)
        {
            if (o.kind != LevelConfig.ObstacleKind.Roof) continue;
            roofs++;
            Add("under roof " + o.label, new Vector3(o.position.x, 0f, o.position.z), 1.5f);
        }

        if (!NavMesh.SamplePosition(cfg.playerSpawn, out var start, 2f, NavMesh.AllAreas)) return "FAIL: player spawn is not on the NavMesh";

        var offMesh = new List<string>();
        var unreachable = new List<string>();
        var path = new NavMeshPath();
        foreach (var (name, pos, tolerance) in points)
        {
            if (!NavMesh.SamplePosition(pos, out var hit, tolerance, NavMesh.AllAreas))
            {
                offMesh.Add($"{name} ({pos.x:F1}, {pos.z:F1})");
                continue;
            }
            // 屋顶上不算：采到的点得在地面高度
            if (hit.position.y > 1f)
            {
                offMesh.Add($"{name} ({pos.x:F1}, {pos.z:F1}) sampled at y={hit.position.y:F1}");
                continue;
            }
            NavMesh.CalculatePath(start.position, hit.position, NavMesh.AllAreas, path);
            if (path.status != NavMeshPathStatus.PathComplete) unreachable.Add($"{name} ({pos.x:F1}, {pos.z:F1}) {path.status}");
        }

        // NavMesh 有没有烘到障碍物顶上（所有障碍物都标了"不可行走"，顶上不该有）
        int high = 0;
        foreach (var v in NavMesh.CalculateTriangulation().vertices)
            if (v.y > 1f) high++;

        return $"points={points.Count} roofs={roofs} obstacles={cfg.obstacles.Length} | offMesh={offMesh.Count} [{string.Join("; ", offMesh)}] | " +
               $"unreachable={unreachable.Count} [{string.Join("; ", unreachable)}] | navMeshVertsAbove1m={high}";
    }
}
