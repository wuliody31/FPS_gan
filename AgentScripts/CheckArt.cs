using System;
using System.Collections.Generic;
using System.Linq;
using FPSGan.Core;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 检查美术替换表（ArtSet.asset，只读）：每一项的 prefab 能不能被 SceneBuilder 用上、换上去会不会改玩法。
///   script run --file AgentScripts/CheckArt.cs --entry CheckArt.Run
/// 报 ERROR 的项 SceneBuilder 不会用（或者用了会出事），WARN 是该看一眼的。规矩的出处见 ART.md。
///   - 角色 / 机关（dog / drone / gunner / elite / mate.* / relay / viewmodel）：根上要有 VisualRig、勾了 isArt、
///     ArtSet.Required 列的信号灯每个至少有一个 renderer。
///   - 障碍物（obstacle.种类 / obstacle.种类:标签）：种类和标签要在 LevelConfig 里找得到；Stretch 要填 nominalSize；
///     外形要落在它替换的那个盒子里（原点 = 盒子底面中心，超出 5 cm 以上报出来）。
///   - 所有 prefab：自己不能带碰撞体（命中体和 NavMesh 归逻辑根管）；材质的着色器要是 HDRP 的（否则打包后是粉色）；
///     5000 面以上没有 LODGroup 的报 WARN。
/// </summary>
public static class CheckArt
{
    static readonly string[] CharacterKeys = { "dog", "drone", "gunner", "elite", "mate.assault", "mate.support", "relay", "viewmodel" };
    const float Tolerance = 0.05f;

    public static string Run()
    {
        var art = AssetDatabase.LoadAssetAtPath<ArtSet>(AssetRefs.ArtSetPath);
        if (art == null) return $"no ArtSet at {AssetRefs.ArtSetPath} (BakeNav.Run creates an empty one)";
        var level = AssetDatabase.LoadAssetAtPath<LevelConfig>(AssetRefs.LevelConfigPath);

        var lines = new List<string>();
        var seen = new HashSet<string>();
        int errors = 0, warns = 0, used = 0;
        foreach (var e in art.entries)
        {
            if (e == null) continue;
            var err = new List<string>();
            var warn = new List<string>();
            string key = e.key ?? "";
            if (key.Length == 0) err.Add("empty key");
            seen.Add(key); // 同一个 key 填多行是有意的：几个外观里挑一个

            if (e.prefab == null) { lines.Add($"{key}: no prefab (stays greybox)"); continue; }
            used++;

            bool isObstacle = key.StartsWith("obstacle.");
            if (isObstacle) CheckObstacle(e, level, err, warn);
            else if (Array.IndexOf(CharacterKeys, key) >= 0) CheckCharacter(e, err, warn);
            else if (key.StartsWith("light.")) CheckFixture(e, err);
            else if (key == "ground" || key == "barrel" || key == "supply" || key.StartsWith("dressing.")) { }
            else if (key.Length > 0) err.Add("unknown key (see ArtSet.cs for the list)");

            if (e.prefab.GetComponentsInChildren<Collider>(true).Length > 0)
                err.Add("prefab has colliders (hit boxes and NavMesh belong to the logic root)");

            var renderers = e.prefab.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0 && e.prefab.GetComponentsInChildren<UnityEngine.Rendering.HighDefinition.DecalProjector>(true).Length == 0) err.Add("no renderers");
            foreach (var m in renderers.SelectMany(r => r.sharedMaterials).Distinct())
            {
                if (m == null) { err.Add("empty material slot"); continue; }
                string shader = m.shader != null ? m.shader.name : "";
                if (shader.Length == 0 || shader.Contains("InternalErrorShader")) err.Add($"material {m.name}: broken shader");
                else if (!shader.StartsWith("HDRP/") && !shader.StartsWith("Shader Graphs/")) warn.Add($"material {m.name}: shader '{shader}' is not HDRP");
            }

            int tris = Triangles(e.prefab);
            // LOD：LODGroup，或者 Unity 6 导入时自动生成的 Mesh LOD（mesh.lodCount > 1）
            bool lod = e.prefab.GetComponentInChildren<LODGroup>(true) != null ||
                       e.prefab.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh != null && f.sharedMesh.vertexCount > 2000).All(f => f.sharedMesh.lodCount > 1);
            if (tris > 5000 && !lod) warn.Add($"{tris} tris and no LOD");

            errors += err.Count > 0 ? 1 : 0;
            warns += warn.Count > 0 ? 1 : 0;
            string verdict = err.Count > 0 ? "ERROR " + string.Join("; ", err) : "ok";
            if (warn.Count > 0) verdict += " | WARN " + string.Join("; ", warn);
            lines.Add($"{key} -> {e.prefab.name} tris={tris} lod={lod}: {verdict}");
        }

        var bad = lines.Where(l => l.Contains("ERROR") || l.Contains("WARN")).ToList();
        string detail = bad.Count > 0 ? string.Join(" || ", bad.Take(30)) : "nothing to report";
        return $"entries={art.entries.Length} withPrefab={used} errors={errors} warns={warns} | {detail}";
    }

    static void CheckCharacter(ArtSet.Entry e, List<string> err, List<string> warn)
    {
        var rig = e.prefab.GetComponent<VisualRig>();
        if (rig == null) { err.Add("no VisualRig on the prefab root"); return; }
        if (!rig.isArt) err.Add("VisualRig.isArt is off");
        foreach (var id in ArtSet.Required(e.key))
        {
            var s = rig.signals.FirstOrDefault(x => x.id == id);
            if (s == null) err.Add($"missing signal '{id}'");
            else if (s.renderers == null || s.renderers.All(r => r == null)) err.Add($"signal '{id}' has no renderer");
        }
        if ((e.prefab.transform.localScale - Vector3.one).sqrMagnitude > 1e-6f) warn.Add("prefab root is scaled");
    }

    static void CheckObstacle(ArtSet.Entry e, LevelConfig level, List<string> err, List<string> warn)
    {
        string rest = e.key.Substring("obstacle.".Length);
        int colon = rest.IndexOf(':');
        string kindName = colon >= 0 ? rest.Substring(0, colon) : rest;
        string label = colon >= 0 ? rest.Substring(colon + 1) : null;
        if (!Enum.TryParse(kindName, out LevelConfig.ObstacleKind kind)) { err.Add($"'{kindName}' is not an ObstacleKind"); return; }
        if (e.fit == ArtSet.Fit.Stretch && (e.nominalSize.x <= 0f || e.nominalSize.y <= 0f || e.nominalSize.z <= 0f))
            err.Add("Stretch needs nominalSize");
        if (level == null) return;

        bool prefix = label != null && label.EndsWith("*");
        var targets = level.obstacles.Where(o => o.kind == kind && ArtSet.Fits(e, o.size, out _) &&
            (label == null || (prefix ? (o.label ?? "").StartsWith(label.TrimEnd('*')) : o.label == label))).ToList();
        if (targets.Count == 0) { warn.Add(label != null ? $"no {kindName} labelled '{label}' in LevelConfig" : "matches no obstacle (check nominalSize)"); return; }
        if (e.fit != ArtSet.Fit.Exact) return; // 拉伸 / 分段排：外形是照盒子的尺寸缩放的，一定对得上

        Bounds b = LocalBounds(e.prefab);
        foreach (var o in targets)
        {
            Vector3 half = o.size * 0.5f;
            float over = Mathf.Max(
                Mathf.Max(b.max.x - half.x, -half.x - b.min.x),
                Mathf.Max(b.max.z - half.z, -half.z - b.min.z),
                Mathf.Max(b.max.y - o.size.y, -b.min.y));
            if (over > Tolerance)
            {
                warn.Add($"sticks {over:F2} m out of the {o.size.x:G3} x {o.size.y:G3} x {o.size.z:G3} box of '{o.label}' (art bounds {b.size.x:F2} x {b.size.y:F2} x {b.size.z:F2})");
                break;
            }
        }
    }

    static void CheckFixture(ArtSet.Entry e, List<string> err)
    {
        var rig = e.prefab.GetComponent<VisualRig>();
        if (rig == null) { err.Add("light fixture needs a VisualRig on the root"); return; }
        if (rig.sockets.All(x => x.id != VisualIds.Lamp || x.transform == null)) err.Add("no 'lamp' socket (where the light sits)");
        var s = rig.signals.FirstOrDefault(x => x.id == VisualIds.Lamp);
        if (s == null || s.renderers == null || s.renderers.All(r => r == null)) err.Add("no 'lamp' signal (the glowing part)");
    }

    static bool Fits(ArtSet.Entry e, Vector3 size)
    {
        if (e.nominalSize == Vector3.zero || e.fit == ArtSet.Fit.Stretch) return true;
        return Mathf.Abs(e.nominalSize.x - size.x) <= Tolerance && Mathf.Abs(e.nominalSize.y - size.y) <= Tolerance &&
               Mathf.Abs(e.nominalSize.z - size.z) <= Tolerance;
    }

    /// <summary>prefab 所有网格合起来的包围盒，在 prefab 根的局部坐标里（LOD 只算第 0 级）。</summary>
    static Bounds LocalBounds(GameObject prefab)
    {
        var root = prefab.transform.worldToLocalMatrix;
        bool any = false;
        var b = new Bounds();
        foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;
            var m = root * mf.transform.localToWorldMatrix;
            var mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 p = m.MultiplyPoint3x4(corner);
                if (!any) { b = new Bounds(p, Vector3.zero); any = true; }
                else b.Encapsulate(p);
            }
        }
        return b;
    }

    /// <summary>最精细的那一级有多少三角面（有 LODGroup 的只数 LOD0）。</summary>
    static int Triangles(GameObject prefab)
    {
        var skip = new HashSet<Renderer>();
        foreach (var g in prefab.GetComponentsInChildren<LODGroup>(true))
        {
            var lods = g.GetLODs();
            for (int i = 1; i < lods.Length; i++)
                foreach (var r in lods[i].renderers) if (r != null) skip.Add(r);
        }
        long tris = 0;
        foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>(true))
        {
            var r = mf.GetComponent<Renderer>();
            if (mf.sharedMesh == null || (r != null && skip.Contains(r))) continue;
            for (int s = 0; s < mf.sharedMesh.subMeshCount; s++) tris += mf.sharedMesh.GetIndexCount(s) / 3;
        }
        foreach (var sk in prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (sk.sharedMesh == null || skip.Contains(sk)) continue;
            for (int s = 0; s < sk.sharedMesh.subMeshCount; s++) tris += sk.sharedMesh.GetIndexCount(s) / 3;
        }
        return (int)tris;
    }
}
