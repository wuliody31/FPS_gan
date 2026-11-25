using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 绘制统计（性能预算用，编辑模式下跑）：先 `unity command "capture game_view" --output-path Temp/gameview.png` 让 Game 视图渲一帧，再跑这个。
///   script run --file AgentScripts/DrawStats.cs --entry DrawStats.Run
/// 前半是 Game 视图那一帧的批次 / 绘制调用 / 三角面（出生点的玩家相机，所有渲染通道合计）；后半是整个场景的合计和面数最多的网格。
/// </summary>
public static class DrawStats
{
    public static string Run()
    {
        var by = new Dictionary<string, (int count, long tris, int lods)>();
        long total = 0;
        int renderers = 0;
        foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            var r = mf.GetComponent<MeshRenderer>();
            if (r == null || !r.enabled || mf.sharedMesh == null) continue;
            long t = 0;
            for (int i = 0; i < mf.sharedMesh.subMeshCount; i++) t += mf.sharedMesh.GetIndexCount(i) / 3;
            by.TryGetValue(mf.sharedMesh.name, out var v);
            by[mf.sharedMesh.name] = (v.count + 1, v.tris + t, mf.sharedMesh.lodCount);
            total += t;
            renderers++;
        }
        int decals = Object.FindObjectsByType<UnityEngine.Rendering.HighDefinition.DecalProjector>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length;
        int lights = Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Count(l => l.enabled);
        string top = string.Join(" | ", by.OrderByDescending(p => p.Value.tris).Take(12).Select(p => $"{p.Key} x{p.Value.count} = {p.Value.tris / 1000}k (lod {p.Value.lods})"));
        return $"frame: batches={UnityStats.batches} drawCalls={UnityStats.drawCalls} setPass={UnityStats.setPassCalls} tris={UnityStats.triangles} shadowCasters={UnityStats.shadowCasters} screen={UnityStats.screenRes} " +
               $"|| scene: renderers={renderers} tris={total / 1000}k meshes={by.Count} decals={decals} lightsOn={lights} || {top}";
    }
}
