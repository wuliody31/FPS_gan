using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

/// <summary>
/// 美术审查用的证据包（ART_BIBLE.md §7.1）：从固定机位渲染截图，并统计每个机位里有多少东西。
///   script run --file AgentScripts/ArtShots.cs --entry ArtShots.Run --args '["ArtReview/2026-11-23_a_corner", "before"]'
///   → <目录>/<前缀>_<机位>.png（1920 × 1080）和 <目录>/metrics_<前缀>.txt
/// 编辑模式下跑（不进 Play）：看到的是场景里存着的东西——环境、灯、画面基线；运行时才有的（HUD、手电、敌人的状态灯）不在里面。
/// **机位是固定的**：都是玩家会站的位置和眼睛高度（1.6 m，蹲着 1.1 m），60° 视角，和游戏里一样。
/// 不许为了好看临时换角度；要加机位就加在这张表里，旧的不删。
/// metrics 里的面数 / 物体数是"视锥里的上限"（不算遮挡剔除和 LOD），用来对预算，不是实际的绘制调用。
/// </summary>
public static class ArtShots
{
    struct Shot
    {
        public string name; public Vector3 eye, look; public float fov;
        public Shot(string name, Vector3 eye, Vector3 look, float fov = 60f) { this.name = name; this.eye = eye; this.look = look; this.fov = fov; }
    }

    // A 区样板角的机位。relay A 在 (0, -10)，围墙是 x ±10、z -20..0；出生点在 (0, -80)
    static readonly Shot[] Shots =
    {
        new Shot("01_spawn",       new Vector3(0f, 1.6f, -80f),    new Vector3(0f, 1.5f, -40f)),
        new Shot("02_yard",        new Vector3(-2f, 1.6f, -46f),   new Vector3(1f, 1.4f, -20f)),
        new Shot("03_a_south",     new Vector3(1.5f, 1.6f, -27.5f), new Vector3(0f, 1.6f, -10f)),
        new Shot("04_a_inside",    new Vector3(-7.5f, 1.6f, -17.5f), new Vector3(2f, 1.4f, -8f)),
        new Shot("05_a_cover",     new Vector3(6.5f, 1.1f, -3f),   new Vector3(-1f, 1.3f, -11f)),
        new Shot("06_a_west",      new Vector3(-19f, 1.6f, -24f),  new Vector3(-8f, 1.6f, -12f)),
        new Shot("07_a_north",     new Vector3(3f, 1.6f, 10f),     new Vector3(0f, 1.5f, -8f)),
        new Shot("08_a_east_road", new Vector3(21f, 1.6f, -8f),    new Vector3(9f, 1.6f, -11f)),
        new Shot("09_overview",    new Vector3(-24f, 9f, -40f),    new Vector3(0f, 0.5f, -10f), 50f),
        new Shot("10_yard_cont",   new Vector3(-0.5f, 1.6f, -31.5f), new Vector3(7f, 1.3f, -35f)),
        // 全图（美术铺到 A 区以外之后加的）：relay B、relay C、撤离点、仓库、变电站、整张图的俯视
        new Shot("11_b",           new Vector3(46f, 1.6f, -30f),   new Vector3(60f, 1.5f, -20f)),
        new Shot("12_c",           new Vector3(-10f, 1.6f, 44f),   new Vector3(0f, 1.5f, 60f)),
        new Shot("13_exfil",       new Vector3(7f, 1.6f, 76f),     new Vector3(0f, 2f, 95f)),
        new Shot("14_warehouse",   new Vector3(-42f, 1.6f, 16f),   new Vector3(-24f, 1.5f, 30f)),
        new Shot("15_substation",  new Vector3(12f, 1.6f, 36f),    new Vector3(26f, 2f, 45f)),
        new Shot("16_map_high",    new Vector3(-70f, 34f, -95f),   new Vector3(15f, 0f, 20f), 55f),
        // 第三遍布局（2026-11-25）加的东西：加油棚、筒仓和货车、岗楼和水泥管
        new Shot("17_fuel",        new Vector3(13f, 1.6f, -3f),    new Vector3(22.5f, 1.8f, 5.5f)),
        new Shot("18_silos",       new Vector3(-20f, 1.6f, -82f),  new Vector3(-25f, 3f, -60f)),
        new Shot("19_tower",       new Vector3(-52f, 1.6f, 22f),   new Vector3(-41.6f, 3f, 32.5f)),
        // 11_b 和 13_exfil 从一开始对着的就是配电室 / 撤离点院子的外墙（看不见 relay B 和信标）：旧的不删，各补一个看得见的（B 从南门往里看；撤离点从院子里看信标）
        new Shot("20_b_door",      new Vector3(60f, 1.6f, -40f),   new Vector3(60f, 1.5f, -20f)),
        new Shot("21_exfil_inside", new Vector3(13.9f, 1.6f, 82f), new Vector3(0f, 2f, 90f)),
        // 第四遍布局（2026-11-25 晚）加的东西：管廊、水塔和门卫亭、摞着的集装箱
        new Shot("22_rack",        new Vector3(21f, 1.6f, -72f),   new Vector3(29.5f, 2.6f, -61f)),
        new Shot("23_water",       new Vector3(33f, 1.6f, -95f),   new Vector3(42f, 4f, -104f)),
        new Shot("24_stack",       new Vector3(-103f, 1.6f, 37f),  new Vector3(-113f, 2.6f, 45f)),
    };

    public static string Run(string dir, string prefix)
    {
        if (EditorApplication.isPlaying) return "REFUSED: editor is in Play Mode";
        Directory.CreateDirectory(dir);
        const int W = 1920, H = 1080;

        var go = new GameObject("__ArtShots") { hideFlags = HideFlags.HideAndDontSave };
        var cam = go.AddComponent<Camera>();
        var hd = go.AddComponent<HDAdditionalCameraData>();
        hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 1000f;
        var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        cam.targetTexture = rt;

        var scene = EditorSceneManager.GetActiveScene();
        var renderers = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
            .Where(r => r.enabled && r.gameObject.scene == scene).ToArray();
        var lights = Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Where(l => l.enabled).ToArray();

        var sb = new StringBuilder();
        sb.AppendLine($"scene={scene.name} renderers={renderers.Length} lights={lights.Length} " +
                      $"(shadowed={lights.Count(l => l.shadows != LightShadows.None)}) sceneTris={renderers.Sum(Tris)} materials={renderers.SelectMany(r => r.sharedMaterials).Distinct().Count()}");
        sb.AppendLine("shot | objects in frustum | tris in frustum (upper bound, LOD0) | lights within range of the eye");
        try
        {
            foreach (var s in Shots)
            {
                go.transform.position = s.eye;
                go.transform.rotation = Quaternion.LookRotation(s.look - s.eye, Vector3.up);
                cam.fieldOfView = s.fov;
                for (int i = 0; i < 4; i++) cam.Render(); // 多渲几帧：让阴影图集、天空的环境光这些按帧摊开算的东西到位

                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(Path.Combine(dir, $"{prefix}_{s.name}.png"), tex.EncodeToPNG());

                var planes = GeometryUtility.CalculateFrustumPlanes(cam);
                var seen = renderers.Where(r => GeometryUtility.TestPlanesAABB(planes, r.bounds)).ToArray();
                int near = lights.Count(l => l.type != LightType.Directional && Vector3.Distance(l.transform.position, s.eye) <= l.range + 40f);
                sb.AppendLine($"{s.name} | {seen.Length} | {seen.Sum(Tris)} | {near}");
            }
        }
        finally
        {
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(go);
        }
        File.WriteAllText(Path.Combine(dir, $"metrics_{prefix}.txt"), sb.ToString());
        return $"shots={Shots.Length} -> {dir}/{prefix}_*.png | " + sb.ToString().Split('\n')[0];
    }

    static int Tris(Renderer r)
    {
        Mesh m = null;
        if (r is SkinnedMeshRenderer sk) m = sk.sharedMesh;
        else { var mf = r.GetComponent<MeshFilter>(); if (mf != null) m = mf.sharedMesh; }
        if (m == null) return 0;
        long t = 0;
        for (int i = 0; i < m.subMeshCount; i++) t += m.GetIndexCount(i) / 3;
        return (int)t;
    }
}
