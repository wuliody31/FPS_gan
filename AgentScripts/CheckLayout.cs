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
            // 屋顶上不算：采到的点得和这个点写的高度一样（地面上的点 y = 0；高台上的哨位 y = 台面高度）
            if (Mathf.Abs(hit.position.y - pos.y) > 0.6f)
            {
                offMesh.Add($"{name} ({pos.x:F1}, {pos.z:F1}) sampled at y={hit.position.y:F1}");
                continue;
            }
            NavMesh.CalculatePath(start.position, hit.position, NavMesh.AllAreas, path);
            if (path.status != NavMeshPathStatus.PathComplete) unreachable.Add($"{name} ({pos.x:F1}, {pos.z:F1}) {path.status}");
        }

        // 地形（v0.9.4）：每座高台的台面要烘出 NavMesh，而且从出生点走得上去（= 坡道接上了）
        int platforms = 0;
        foreach (var o in cfg.obstacles)
        {
            if (o.kind != LevelConfig.ObstacleKind.Platform) continue;
            platforms++;
            Vector3 top = new Vector3(o.position.x, o.position.y + o.size.y, o.position.z);
            if (!NavMesh.SamplePosition(top, out var hit, 1f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - top.y) > 0.3f)
            {
                offMesh.Add($"platform top {o.label} ({top.x:F1}, {top.z:F1})");
                continue;
            }
            NavMesh.CalculatePath(start.position, hit.position, NavMesh.AllAreas, path);
            if (path.status != NavMeshPathStatus.PathComplete) unreachable.Add($"platform top {o.label} ({top.x:F1}, {top.z:F1}) {path.status}");
        }

        // NavMesh 有没有烘到障碍物顶上：离地 0.6 m 以上的顶点只该出现在高台和坡道上（别的障碍物都标了"不可行走"）
        int onTerrain = 0, onObstacles = 0;
        var strays = new List<string>();
        foreach (var v in NavMesh.CalculateTriangulation().vertices)
        {
            if (v.y <= 0.6f) continue;
            if (OnTerrain(cfg, v)) onTerrain++;
            else
            {
                onObstacles++;
                if (strays.Count < 8) strays.Add($"({v.x:F1}, {v.y:F1}, {v.z:F1})");
            }
        }

        return $"points={points.Count} roofs={roofs} platforms={platforms} obstacles={cfg.obstacles.Length} | offMesh={offMesh.Count} [{string.Join("; ", offMesh)}] | " +
               $"unreachable={unreachable.Count} [{string.Join("; ", unreachable)}] | navMeshVertsOnTerrain={onTerrain} navMeshVertsOnOtherObstacles={onObstacles} [{string.Join(" ", strays)}]";
    }

    /// <summary>这个点是不是在某座高台 / 某条坡道的占地范围里（四周放宽 0.5 m）。</summary>
    static bool OnTerrain(LevelConfig cfg, Vector3 v)
    {
        foreach (var o in cfg.obstacles)
        {
            if (o.kind != LevelConfig.ObstacleKind.Platform && o.kind != LevelConfig.ObstacleKind.Ramp) continue;
            Vector3 local = Quaternion.Euler(0f, -o.yaw, 0f) * (v - o.position);
            if (Mathf.Abs(local.x) <= o.size.x * 0.5f + 0.5f && Mathf.Abs(local.z) <= o.size.z * 0.5f + 0.5f) return true;
        }
        return false;
    }
}
