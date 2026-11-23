using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

/// <summary>
/// 素材入库（ART.md §6）：把 Assets/Art/Source/PolyHaven/ 下载来的原件变成游戏里能用的 HDRP 材质和模型。原件不改。
///   script run --file AgentScripts/ArtIntake.cs --entry ArtIntake.Run            # 材质 + 模型都过一遍（已有的材质会按规则重写）
///   script run --file AgentScripts/ArtIntake.cs --entry ArtIntake.Describe --args '["concrete_road_barrier_02"]'   # 看一个模型：尺寸、面数、LOD、材质
/// 做的事：
///   材质贴图（目录里没有 fbx）→ Assets/Art/Materials/<id>.mat：HDRP/Lit，颜色 / 法线 / mask（mask 由 fetch_polyhaven.py 从 arm 打好）。
///   模型（目录里有 fbx）→ 每个材质槽建一份 Assets/Art/Materials/PH_<id>[_<材质>].mat，并把 fbx 的材质槽重映射过去；
///     这样 fbx 导入出来的模型直接带着对的材质，包装 prefab（AgentScripts/ArtKit.cs）拿它来拼就行。
/// 贴图的导入设置不在这里：Assets/Scripts/Editor/ArtImportRules.cs 按文件名定。
/// </summary>
public static class ArtIntake
{
    const string Source = "Assets/Art/Source/PolyHaven";
    const string Materials = "Assets/Art/Materials";

    public static string Run()
    {
        if (!AssetDatabase.IsValidFolder(Source)) return $"nothing at {Source}";
        AssetDatabase.Refresh();
        Directory.CreateDirectory(Materials);
        int mats = 0, models = 0, remaps = 0;
        var problems = new List<string>();
        foreach (var dir in AssetDatabase.GetSubFolders(Source))
        {
            string id = Path.GetFileName(dir);
            string fbx = $"{dir}/{id}.fbx";
            if (File.Exists(fbx))
            {
                models++;
                remaps += Model(id, dir, fbx, problems, ref mats);
            }
            else if (Directory.GetFiles(dir, "*_diff_*").Any(f => !f.EndsWith(".meta")))
            {
                if (Make($"{Materials}/{id}.mat", Set(dir, id, ""), problems) != null) mats++;
            }
        }
        AssetDatabase.SaveAssets();
        return $"materials={mats} models={models} remappedSlots={remaps} problems={problems.Count} [{string.Join("; ", problems.Take(12))}]";
    }

    /// <summary>一组贴图：按 "<前缀>_<种类>_<分辨率>.<扩展名>" 找。set 是多材质模型里的材质名（单材质是空串）。</summary>
    static Dictionary<string, Texture2D> Set(string dir, string id, string set)
    {
        string prefix = set.Length > 0 ? $"{id}_{set}" : id;
        var found = new Dictionary<string, Texture2D>();
        foreach (var kind in new[] { "diffa", "diff", "nor_gl", "mask", "emissive" })
        {
            var rx = new Regex("^" + Regex.Escape(prefix) + "_" + kind + @"_\d+k\.(jpg|png)$");
            string file = Directory.GetFiles(dir).Select(f => f.Replace('\\', '/')).FirstOrDefault(f => rx.IsMatch(Path.GetFileName(f)));
            if (file == null) continue;
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(file);
            if (tex != null) found[kind] = tex;
        }
        return found;
    }

    static Material Make(string path, Dictionary<string, Texture2D> t, List<string> problems)
    {
        if (!t.ContainsKey("diff") && !t.ContainsKey("diffa")) { problems.Add($"{Path.GetFileNameWithoutExtension(path)}: no diffuse map"); return null; }
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("HDRP/Lit"));
            AssetDatabase.CreateAsset(mat, path);
        }
        bool cutout = t.ContainsKey("diffa");
        mat.SetColor("_BaseColor", Color.white);
        mat.SetTexture("_BaseColorMap", cutout ? t["diffa"] : t["diff"]);
        if (t.TryGetValue("nor_gl", out var nor)) { mat.SetTexture("_NormalMap", nor); mat.SetFloat("_NormalScale", 1f); }
        if (t.TryGetValue("mask", out var mask))
        {
            mat.SetTexture("_MaskMap", mask);
            mat.SetFloat("_MetallicRemapMin", 0f); mat.SetFloat("_MetallicRemapMax", 1f);
            mat.SetFloat("_SmoothnessRemapMin", 0f); mat.SetFloat("_SmoothnessRemapMax", 1f);
            mat.SetFloat("_AORemapMin", 0f); mat.SetFloat("_AORemapMax", 1f);
        }
        else { mat.SetFloat("_Metallic", 0f); mat.SetFloat("_Smoothness", 0.25f); }
        if (t.TryGetValue("emissive", out var em))
        {
            // 灯具的灯头：贴图里亮的地方发光。颜色和强度由用它的 prefab 再定（ArtKit），这里先给一个不亮的底
            mat.SetTexture("_EmissiveColorMap", em);
            mat.SetColor("_EmissiveColor", Color.black);
        }
        mat.SetFloat("_AlphaCutoffEnable", cutout ? 1f : 0f);
        if (cutout) { mat.SetFloat("_AlphaCutoff", 0.35f); mat.SetFloat("_DoubleSidedEnable", 1f); }
        HDMaterial.ValidateMaterial(mat);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static int Model(string id, string dir, string fbx, List<string> problems, ref int mats)
    {
        string texDir = $"{dir}/textures";
        if (!Directory.Exists(texDir)) { problems.Add($"{id}: no textures folder"); return 0; }
        // 这个模型有哪几组贴图：文件名是 <id>_diff_2k.jpg（单材质）或 <id>_<材质>_diff_2k.jpg
        var rx = new Regex("^" + Regex.Escape(id) + @"_(?:(.+)_)?diff_\d+k\.(jpg|png)$");
        var sets = Directory.GetFiles(texDir).Select(f => rx.Match(Path.GetFileName(f))).Where(m => m.Success).Select(m => m.Groups[1].Value).Distinct().ToList();
        if (sets.Count == 0) { problems.Add($"{id}: no *_diff_* texture"); return 0; }

        var made = new Dictionary<string, Material>();
        foreach (var set in sets)
        {
            string name = set.Length > 0 ? $"PH_{id}_{set}" : $"PH_{id}";
            var m = Make($"{Materials}/{name}.mat", Set(texDir, id, set), problems);
            if (m != null) { made[set] = m; mats++; }
        }
        if (made.Count == 0) return 0;

        var importer = (ModelImporter)AssetImporter.GetAtPath(fbx);
        int remapped = 0;
        var existing = importer.GetExternalObjectMap();
        foreach (var slot in AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Material>().Select(m => m.name).Distinct())
        {
            // 材质槽的名字里带着哪一组贴图的名字，就用哪一组；都对不上就用单材质那组（或者第一组）
            string best = made.Keys.Where(k => k.Length > 0 && slot.ToLowerInvariant().Contains(k.ToLowerInvariant())).OrderByDescending(k => k.Length).FirstOrDefault();
            var target = best != null ? made[best] : made.ContainsKey("") ? made[""] : made.Values.First();
            var key = new AssetImporter.SourceAssetIdentifier(typeof(Material), slot);
            if (existing.TryGetValue(key, out var cur) && cur == target) continue;
            importer.AddRemap(key, target);
            remapped++;
        }
        if (remapped > 0) importer.SaveAndReimport();
        return remapped;
    }

    public static string Describe(string id)
    {
        string fbx = id.EndsWith(".fbx") ? id : $"{Source}/{id}/{id}.fbx"; // 也可以直接给一个 fbx 的路径（生成的件）
        var root = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
        if (root == null) return $"no model at {fbx}";
        var parts = new List<string>();
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            var m = mf.sharedMesh;
            if (m == null) continue;
            var b = mf.GetComponent<Renderer>().bounds;
            long tris = 0;
            for (int i = 0; i < m.subMeshCount; i++) tris += m.GetIndexCount(i) / 3;
            string slots = string.Join(",", mf.GetComponent<Renderer>().sharedMaterials.Select(x => x != null ? x.name : "null"));
            parts.Add($"{mf.name}: size=({b.size.x:F2}, {b.size.y:F2}, {b.size.z:F2}) center=({b.center.x:F2}, {b.center.y:F2}, {b.center.z:F2}) tris={tris} lods={m.lodCount} mats=[{slots}]");
        }
        return $"{id}: {parts.Count} meshes | " + string.Join(" | ", parts.Take(60));
    }
}
