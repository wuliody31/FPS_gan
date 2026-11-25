using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using FPSGan.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

/// <summary>
/// "美术作者脚本"（像 Scaffold.cs 之于布局）：用代码把入库的素材拼成 Assets/Art/Prefabs/ 下的包装 prefab，并登记进 ArtSet.asset。
///   script run --file AgentScripts/ArtKit.cs --entry ArtKit.Build     # 重拼所有 prefab，重写 ArtSet（**会覆盖在 Inspector 里对 ArtSet 的手改**）
/// 之后 BakeNav.Run 重建场景 → CheckArt.Run → ArtShots.Run。
/// 规矩（ART.md）：prefab 原点在盒子底面中心、长边沿 +Z、不带碰撞体；外形不出它要替换的碰撞盒；原件（Assets/Art/Source）不改。
/// 用 Blender 生成的件（Assets/Art/Generated，gen_props.py）进 Unity 之后"前"朝 -Z，所以这里摆的时候都转 180°。
/// 画面上的取舍（颜色、湿度、贴图盖多少米）都在这个文件里，依据是 ART_BIBLE.md。
/// </summary>
public static class ArtKit
{
    const string PH = AssetRefs.ArtSourceDir + "/PolyHaven";
    const string Gen = AssetRefs.ArtGeneratedDir;
    const string Mats = AssetRefs.ArtMaterialsDir;
    const string Prefabs = AssetRefs.ArtPrefabsDir;

    static readonly List<ArtSet.Entry> entries = new List<ArtSet.Entry>();
    static readonly List<string> notes = new List<string>();
    static int prefabCount;

    // 这一轮用到的材质
    static Material concreteWall, concreteFloor, steelDark, steelGalv, wood, asphaltWet, signalGreen, lens, barrier;
    static Material puddleA, puddleB, puddleC, stainA, stainB, leakA, leakB, lineYellow;
    static readonly Dictionary<string, Material> stencils = new Dictionary<string, Material>();
    static readonly Dictionary<string, Material> paints = new Dictionary<string, Material>();

    public static string Build()
    {
        if (EditorApplication.isPlaying) return "REFUSED: editor is in Play Mode";
        AssetDatabase.Refresh();
        Directory.CreateDirectory(Prefabs);
        entries.Clear();
        notes.Clear();
        prefabCount = 0;

        Materials();
        Ground();
        Walls();
        Covers();
        Containers();
        Crates();
        Lights();
        Props();
        Relay();
        Buildings();
        MapStructures();
        DressingA();
        DressingMap();
        DressingBuildings();
        Skyline();
        Characters();

        var art = AssetDatabase.LoadAssetAtPath<ArtSet>(AssetRefs.ArtSetPath);
        if (art == null)
        {
            art = ScriptableObject.CreateInstance<ArtSet>();
            AssetDatabase.CreateAsset(art, AssetRefs.ArtSetPath);
        }
        art.entries = entries.ToArray();
        EditorUtility.SetDirty(art);
        AssetDatabase.SaveAssets();
        return $"prefabs={prefabCount} artEntries={entries.Count} notes={notes.Count} [{string.Join("; ", notes.Take(10))}]";
    }

    // ------------------------------------------------------------------ 材质

    static void Materials()
    {
        // metersPerTile：这张贴图盖多少米（Poly Haven 标的实际尺寸，或者有意放大一点减少重复）。
        // 雨后：所有表面的光滑度下限都抬高了（湿的东西更亮），颜色略压暗（湿了反照率下降）
        // 墙的混凝土：烘过的贴图（一张盖 3 m，下沿是墙根：压顶底下的水痕、墙根的溅水带），法线还用原来那张
        concreteWall = Lit("Concrete_Wall", $"{Gen}/Textures/wall_concrete_diff_2k.jpg", $"{PH}/dirty_concrete/dirty_concrete_nor_gl_2k.jpg",
            $"{Gen}/Textures/wall_concrete_mask_2k.png", 3f, new Color(0.8f, 0.8f, 0.78f), 0.15f, 0.8f);
        // 隔离墩原来的扫描贴图是很浅的新混凝土，比周围的墙亮一大截：压到同一档
        barrier = Kit("Barrier", "PH_concrete_road_barrier_02", 1f, new Color(0.58f, 0.58f, 0.56f), 0.15f, 0.7f);
        steelDark = Kit("Steel_Dark", "metal_plate_02", 2f, new Color(0.75f, 0.75f, 0.75f), 0.25f, 0.85f);
        steelGalv = Kit("Steel_Pole", "rusty_metal_04", 2f, new Color(0.62f, 0.64f, 0.62f), 0.2f, 0.8f);
        wood = Kit("Wood_Pallet", "weathered_planks", 2f, new Color(0.7f, 0.68f, 0.64f), 0.1f, 0.6f);
        asphaltWet = Kit("Asphalt_Wet", "asphalt_02", 3f, new Color(0.5f, 0.51f, 0.53f), 0.5f, 0.95f);

        concreteFloor = Kit("Concrete_Floor", "concrete_floor_worn_001", 3f, new Color(0.62f, 0.62f, 0.6f), 0.4f, 0.92f);

        // 集装箱 / 设备的旧漆：贴图是 bake_textures.py 烘的（一张盖 4 m：底边一圈锈、淌下来的锈水、零星锈斑），几种褪了色的颜色。
        // 发光的红留给敌人；这里的红是不发光的氧化铁红，饱和度压着
        string tex = $"{Gen}/Textures";
        foreach (var c in new[] { "Red", "Blue", "Green", "Ochre", "Grey" })
            for (int k = 0; k < 3; k++)
            {
                // 同一种颜色三份，贴图沿箱子的长边各错开一截：并排的几只箱子锈的位置不一样（竖向不能错：下沿是箱底）
                var m = Lit($"Container_{c}_{k}", $"{tex}/container_{c.ToLowerInvariant()}_diff_2k.jpg", $"{tex}/container_nor_gl_2k.jpg",
                    $"{tex}/container_mask_2k.png", 4f, Color.white, 0.25f, 0.9f);
                m.SetTextureOffset("_BaseColorMap", new Vector2(k * 0.37f, 0f));
                paints[k == 0 ? c : $"{c}_{k}"] = m;
            }

        // 发光的小件：补给箱的绿灯（绿 = 补给，SupplyCrate 打开之后会把它熄掉）、中继器的灯罩（颜色由 RelayObjective 按状态写）
        signalGreen = Emissive("Signal_Green", new Color(0.05f, 0.2f, 0.08f), new Color(0.3f, 1f, 0.4f) * 8f);
        lens = Emissive("Lens", new Color(0.5f, 0.4f, 0.3f), new Color(1f, 0.45f, 0.08f) * 3.5f); // 太亮会被冲成白色：要看得出是橙色

        // 贴花：积水（压暗、抹平、变成镜面）、油渍、墙上的水痕、地面标线、喷漆编号
        puddleA = Decal("Puddle_A", $"{tex}/decal_puddle_A.png", 0.97f, true);
        puddleB = Decal("Puddle_B", $"{tex}/decal_puddle_B.png", 0.97f, true);
        puddleC = Decal("Puddle_C", $"{tex}/decal_puddle_C.png", 0.97f, true);
        stainA = Decal("Stain_A", $"{tex}/decal_stain_A.png", 0.75f, false);
        stainB = Decal("Stain_B", $"{tex}/decal_stain_B.png", 0.75f, false);
        leakA = Decal("Leak_A", $"{tex}/decal_leak_A.png", 0.6f, false);
        leakB = Decal("Leak_B", $"{tex}/decal_leak_B.png", 0.6f, false);
        lineYellow = Decal("Line_Yellow", $"{tex}/decal_line_yellow.png", 0.5f, false);
        foreach (var t in new[] { "A", "A-01", "02" })
            stencils[t] = Decal($"Stencil_{t}", $"{tex}/decal_stencil_{t}.png", 0.3f, false);
    }

    /// <summary>照一份入库的材质抄一份"工程里用的"：定贴图盖多少米、染色、把光滑度重映射到 [smoothMin, smoothMax]。</summary>
    static Material Kit(string name, string from, float metersPerTile, Color tint, float smoothMin, float smoothMax, string baseMap = null)
    {
        var src = AssetDatabase.LoadAssetAtPath<Material>($"{Mats}/{from}.mat");
        if (src == null) { notes.Add($"material {from} missing (run ArtIntake.Run)"); return null; }
        string path = $"{Mats}/Kit_{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(src);
            AssetDatabase.CreateAsset(mat, path);
        }
        else mat.CopyPropertiesFromMaterial(src);
        mat.SetColor("_BaseColor", tint);
        if (baseMap != null)
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(baseMap);
            if (tex != null) mat.SetTexture("_BaseColorMap", tex); else notes.Add($"texture {baseMap} missing");
        }
        mat.SetTextureScale("_BaseColorMap", Vector2.one / metersPerTile);
        mat.SetFloat("_SmoothnessRemapMin", smoothMin);
        mat.SetFloat("_SmoothnessRemapMax", smoothMax);
        HDMaterial.ValidateMaterial(mat);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // ------------------------------------------------------------------ 地面

    static void Ground()
    {
        // 一整块 250 × 250 的湿沥青（贴图按米铺）。分区（混凝土地坪、碎石）和积水用贴花叠在上面
        string meshPath = $"{Gen}/ground_plane.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        if (mesh == null)
        {
            mesh = new Mesh { name = "ground_plane" };
            AssetDatabase.CreateAsset(mesh, meshPath);
        }
        const int n = 10;
        const float half = 125f;
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();
        for (int z = 0; z <= n; z++)
            for (int x = 0; x <= n; x++)
            {
                var p = new Vector3(-half + 2f * half * x / n, 0f, -half + 2f * half * z / n);
                verts.Add(p);
                uvs.Add(new Vector2(p.x, p.z));
            }
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                int a = z * (n + 1) + x, b = a + 1, c = a + n + 1, d = c + 1;
                tris.AddRange(new[] { a, c, b, b, c, d });
            }
        mesh.Clear();
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);

        var root = new GameObject("Ground_Yard");
        var plane = new GameObject("Asphalt");
        plane.transform.SetParent(root.transform, false);
        plane.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = plane.AddComponent<MeshRenderer>();
        r.sharedMaterial = asphaltWet;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Add("ground", Save(root, "Ground_Yard"), Vector3.zero, ArtSet.Fit.Exact);
    }

    // ------------------------------------------------------------------ 障碍物

    static void Walls()
    {
        // 预制混凝土防护墙板，2.5 m 一段；SceneBuilder 沿墙排，每段从四个变体里挑一个
        var mats = new Dictionary<string, Material> { { "M_concrete", concreteWall } };
        foreach (var tag in new[] { "A", "B", "C", "D" })
        {
            var root = new GameObject($"Wall_Panel_{tag}");
            Piece(root.transform, $"{Gen}/wall_panel.fbx", $"wall_panel_{tag}", Vector3.zero, 0f, Vector3.one, mats, false);
            Add("obstacle.Wall", Save(root, root.name), new Vector3(0.5f, 3f, 2.5f), ArtSet.Fit.Tile);

            // 墙头带铁丝网的版本：只给露天的院墙用（有屋顶的屋墙不能用，铁丝会戳进屋顶）。现在只有 A 区的院墙
            var wired = new GameObject($"Wall_Panel_{tag}_Wire");
            Piece(wired.transform, $"{Gen}/wall_panel.fbx", $"wall_panel_{tag}", Vector3.zero, 0f, Vector3.one, mats, false);
            Piece(wired.transform, $"{Gen}/wall_wire.fbx", null, new Vector3(0f, 3f, 0f), 0f, Vector3.one,
                new Dictionary<string, Material> { { "M_steel", steelGalv } }, false);
            Add("obstacle.Wall:A_*", Save(wired, wired.name), new Vector3(0.5f, 3f, 2.5f), ArtSet.Fit.Tile);
        }
    }

    static void Covers()
    {
        // 混凝土隔离墩（Poly Haven concrete_road_barrier_02：1.57 × 1.11 × 0.44，长边在 X）。转成长边沿 Z，拉到 1.5 长、0.56 厚
        var root = new GameObject("Cover_Barrier");
        Piece(root.transform, $"{PH}/concrete_road_barrier_02/concrete_road_barrier_02.fbx", "concrete_road_barrier_02_LOD0",
            Vector3.zero, 90f, new Vector3(1.5f / 1.57f, 1.1f / 1.11f, 0.56f / 0.44f),
            new Dictionary<string, Material> { { "PH_concrete_road_barrier_02", barrier } });
        Add("obstacle.LowCover", Save(root, root.name), new Vector3(0.6f, 1.1f, 1.5f), ArtSet.Fit.Tile);
    }

    static void Containers()
    {
        foreach (var size in new[] { (file: "container_40", len: 12f), (file: "container_20", len: 6f) })
            foreach (var paint in paints.Where(kv => !kv.Key.StartsWith("Grey")))
                foreach (float yaw in new[] { paint.Key.EndsWith("_1") ? 0f : 180f }) // 门朝哪一头：三份贴图里有一份掉个头
                {
                    var mats = new Dictionary<string, Material> { { "M_paint", paint.Value }, { "M_steel", steelDark } };
                    var root = new GameObject($"{(size.len > 10f ? "Container40" : "Container20")}_{paint.Key}_{(yaw > 90f ? "F" : "B")}");
                    Piece(root.transform, $"{Gen}/{size.file}.fbx", null, Vector3.zero, yaw, Vector3.one, mats, false);
                    Add("obstacle.Container", Save(root, root.name), new Vector3(2.5f, 2.6f, size.len), ArtSet.Fit.Exact);
                }
    }

    static void Crates()
    {
        // 1.3 m 见方的"箱子"：一货盘的木箱。两种码法，各有转 90° 的版本
        var palletMats = new Dictionary<string, Material> { { "M_wood", wood } };
        string crate = $"{PH}/wooden_crate_02/wooden_crate_02.fbx", mil = $"{PH}/wooden_military_crate/wooden_military_crate.fbx";
        foreach (float yaw in new[] { 0f, 90f })
        {
            var a = new GameObject($"Crate_Stack_A{(yaw > 0f ? "_R" : "")}");
            var spin = new GameObject("Stack").transform;
            spin.SetParent(a.transform, false);
            spin.localRotation = Quaternion.Euler(0f, yaw, 0f);
            Piece(spin, $"{Gen}/pallet.fbx", null, Vector3.zero, 0f, new Vector3(1f, 1f, 1.5f), palletMats);
            Piece(spin, crate, null, new Vector3(0f, 0.144f, -0.29f), 2f);
            Piece(spin, crate, null, new Vector3(0.02f, 0.144f, 0.29f), 181f);
            Piece(spin, crate, null, new Vector3(-0.29f, 0.594f, 0f), 88f);
            Piece(spin, crate, null, new Vector3(0.29f, 0.594f, 0.02f), 271f);
            Piece(spin, $"{PH}/plastic_crate_03/plastic_crate_03.fbx", null, new Vector3(-0.22f, 1.044f, -0.2f), 20f);
            Piece(spin, $"{PH}/metal_jerrycan/metal_jerrycan.fbx", null, new Vector3(0.3f, 1.044f, 0.25f), 70f, Vector3.one * 0.55f);
            Add("obstacle.Crate", Save(a, a.name), new Vector3(1.3f, 1.3f, 1.3f), ArtSet.Fit.Exact);

            var b = new GameObject($"Crate_Stack_B{(yaw > 0f ? "_R" : "")}");
            spin = new GameObject("Stack").transform;
            spin.SetParent(b.transform, false);
            spin.localRotation = Quaternion.Euler(0f, yaw, 0f);
            Piece(spin, $"{Gen}/pallet.fbx", null, Vector3.zero, 0f, new Vector3(1.04f, 1f, 1.5f), palletMats);
            Piece(spin, mil, null, new Vector3(0f, 0.144f, -0.28f), 0f);
            Piece(spin, mil, null, new Vector3(0f, 0.144f, 0.28f), 180f);
            Piece(spin, mil, null, new Vector3(0.01f, 0.564f, -0.27f), 3f);
            Piece(spin, mil, null, new Vector3(-0.01f, 0.564f, 0.27f), 178f);
            Piece(spin, $"{PH}/old_military_crate/old_military_crate.fbx", "old_military_crate_a", new Vector3(0.1f, 0.984f, 0.05f), 12f);
            var stackB = Save(b, b.name);
            Add("obstacle.Crate", stackB, new Vector3(1.3f, 1.3f, 1.3f), ArtSet.Fit.Exact);
            if (yaw == 0f)                        // 尺寸差一点的两只箱子：点名、拉伸着用（CheckArtCoverage 查出来的）
                foreach (var label in new[] { "B_Crate", "WH_Crate1" })
                    Add($"obstacle.Crate:{label}", stackB, new Vector3(1.3f, 1.3f, 1.3f), ArtSet.Fit.Stretch);
        }
    }

    // ------------------------------------------------------------------ 灯具

    static void Lights()
    {
        string head = $"{PH}/security_light/security_light.fbx";
        var poleMats = new Dictionary<string, Material> { { "M_steel", steelGalv }, { "M_concrete", concreteWall } };

        // 灯杆：6 m 钢杆，灯臂伸向 +Z，臂端挂一只工业泛光灯头（朝下）
        var pole = new GameObject("Light_Pole");
        Piece(pole.transform, $"{Gen}/lamp_pole.fbx", null, Vector3.zero, 180f, Vector3.one, poleMats, false);
        var h = Piece(pole.transform, head, null, new Vector3(0f, 5.9f, 1.29f), 0f, Vector3.one, null, false);
        Fixture(pole, h, new Vector3(0f, 5.6f, 1.5f), 80f);
        Add("light.Pole", Save(pole, pole.name), Vector3.zero, ArtSet.Fit.Exact);

        // 壁灯：同一只灯头直接装在墙上
        var wall = new GameObject("Light_Wall");
        h = Piece(wall.transform, head, null, new Vector3(0f, 2.8f, 0f), 0f, Vector3.one, null, false);
        Fixture(wall, h, new Vector3(0f, 2.5f, 0.22f), 62f);
        Add("light.Wall", Save(wall, wall.name), Vector3.zero, ArtSet.Fit.Exact);

        // 警示灯（断电后还亮）：带罩的防爆壁灯，里面一只灯泡（"lamp" 信号）
        string sconce = $"{PH}/industrial_caged_sconce/industrial_caged_sconce.fbx";
        var beacon = new GameObject("Light_Beacon");
        Piece(beacon.transform, sconce, "industrial_caged_sconce_a", new Vector3(0f, 2.3f, 0.105f), 0f);
        var bulb = Piece(beacon.transform, sconce, "industrial_caged_sconce_light", new Vector3(0f, 2.36f, 0.105f), 0f, Vector3.one * 0.75f);
        var rig = beacon.AddComponent<VisualRig>();
        var socket = new GameObject("LampSocket").transform;
        socket.SetParent(beacon.transform, false);
        socket.localPosition = new Vector3(0f, 2.45f, 0.3f);
        socket.localRotation = Quaternion.Euler(40f, 0f, 0f);
        rig.AddSocket(VisualIds.Lamp, socket);
        rig.AddSignal(VisualIds.Lamp, bulb.GetComponentsInChildren<Renderer>(true));
        Add("light.Beacon", Save(beacon, beacon.name), Vector3.zero, ArtSet.Fit.Exact);
    }

    /// <summary>给灯具的根挂 VisualRig：lamp 挂点 = 灯的位置和朝向（pitch 是往下压多少度），lamp 信号 = 灯头里发光的那块（名字带 glass 的）。</summary>
    static void Fixture(GameObject root, Transform head, Vector3 lampPos, float pitch)
    {
        var rig = root.AddComponent<VisualRig>();
        var socket = new GameObject("LampSocket").transform;
        socket.SetParent(root.transform, false);
        socket.localPosition = lampPos;
        socket.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        rig.AddSocket(VisualIds.Lamp, socket);
        var glass = head != null ? head.GetComponentsInChildren<Renderer>(true).Where(r => r.name.ToLowerInvariant().Contains("glass")).ToArray() : new Renderer[0];
        if (glass.Length == 0) notes.Add($"{root.name}: no glass renderer for the lamp signal");
        rig.AddSignal(VisualIds.Lamp, glass);
    }

    // ------------------------------------------------------------------ 道具、中继器、设备

    static void Props()
    {
        // 爆炸油桶：红色、带爆炸品标志的油桶（红 = 危险，和玩法的意思一致）。碰撞是直径 0.7、高 1.2 的胶囊；桶放大到直径 0.7
        var barrel = new GameObject("Prop_Barrel_Explosive");
        Piece(barrel.transform, $"{PH}/Barrel_01/Barrel_01.fbx", null, Vector3.zero, 0f, Vector3.one * 1.25f);
        Add("barrel", Save(barrel, barrel.name), Vector3.zero, ArtSet.Fit.Exact);

        // 补给箱（1.2 × 0.7 × 0.8）：一只军用木箱上面压一只小的，前沿一条绿灯（绿 = 补给；打开之后 SupplyCrate 把它熄掉）
        var supply = new GameObject("Prop_Supply");
        Piece(supply.transform, $"{PH}/wooden_military_crate/wooden_military_crate.fbx", null, Vector3.zero, 0f, new Vector3(0.95f, 1.19f, 1.45f));
        Piece(supply.transform, $"{PH}/old_military_crate/old_military_crate.fbx", "old_military_crate_a", new Vector3(-0.12f, 0.5f, 0.05f), 8f, new Vector3(1f, 0.75f, 1f));
        var lamp = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Object.DestroyImmediate(lamp.GetComponent<Collider>());
        lamp.name = "SupplyLamp";
        lamp.transform.SetParent(supply.transform, false);
        lamp.transform.localPosition = new Vector3(0.3f, 0.3f, -0.385f);
        lamp.transform.localScale = new Vector3(0.4f, 0.035f, 0.03f);
        lamp.GetComponent<MeshRenderer>().sharedMaterial = signalGreen;
        var lamp2 = Object.Instantiate(lamp, supply.transform);   // 另一面也有一条：从哪边走过来都看得见
        lamp2.name = "SupplyLamp2";
        lamp2.transform.localPosition = new Vector3(-0.3f, 0.3f, 0.385f);
        Add("supply", Save(supply, supply.name), Vector3.zero, ArtSet.Fit.Exact);
    }

    static void Relay()
    {
        // 中继器：混凝土墩 + 设备柜 + 天线杆，顶上一只灯罩（"lamp" 信号：能不能切、在不在读条，都看它的颜色）
        var root = new GameObject("Relay_Tower");
        var mats = new Dictionary<string, Material> { { "M_concrete", concreteWall }, { "M_paint", paints["Green"] }, { "M_steel", steelDark }, { "M_lens", lens } };
        Piece(root.transform, $"{Gen}/relay_tower.fbx", "relay_tower", Vector3.zero, 180f, Vector3.one, mats, false);
        var lampPiece = Piece(root.transform, $"{Gen}/relay_tower.fbx", "relay_lamp", Vector3.zero, 180f, Vector3.one, mats, false);
        var rig = root.AddComponent<VisualRig>();
        rig.isArt = true;
        rig.AddSignal(VisualIds.Lamp, lampPiece.GetComponentsInChildren<Renderer>(true));
        Add("relay", Save(root, root.name), Vector3.zero, ArtSet.Fit.Exact);
    }

    static void Buildings()
    {
        // 拼装水箱（方的：碰撞盒是方的）。各处的"罐"尺寸差一点，拉伸着用
        var tankMats = new Dictionary<string, Material> { { "M_paint", paints["Grey"] }, { "M_steel", steelDark } };
        var tank = new GameObject("Building_PanelTank");
        Piece(tank.transform, $"{Gen}/panel_tank.fbx", null, Vector3.zero, 180f, Vector3.one, tankMats, false);
        var tankPrefab = Save(tank, tank.name);
        foreach (var label in new[] { "AC_TankW", "AB_Tank", "PH_Tank", "TF_Tank1", "TF_Tank2", "TF_Tank3", "IFTank*" })
            Add($"obstacle.Building:{label}", tankPrefab, new Vector3(3.2f, 2.6f, 3.2f), ArtSet.Fit.Stretch);

        // 箱式发电机组
        var genMats = new Dictionary<string, Material> { { "M_paint", paints["Ochre"] }, { "M_steel", steelDark } };
        var gen = new GameObject("Building_Genset");
        Piece(gen.transform, $"{Gen}/genset.fbx", null, Vector3.zero, 180f, Vector3.one, genMats, false);
        var genPrefab = Save(gen, gen.name);
        foreach (var label in new[] { "AC_Gen", "IFGen*" })
            Add($"obstacle.Building:{label}", genPrefab, new Vector3(3f, 2.4f, 4f), ArtSet.Fit.Exact);
    }

    // ------------------------------------------------------------------ 装饰（不带碰撞）

    /// <summary>
    /// A 区的装饰：院子里的混凝土地坪、积水、油渍、标线、墙上的水痕和编号、贴墙的管子和杂物。
    /// 坐标是世界坐标（prefab 整块放在原点）。**都不带碰撞**，所以只放三种地方：地面上的平东西（贴花、地坪）、
    /// 贴着墙不到 0.35 m 厚的东西（人的身体半径是 0.35，走不进去）、人上不去的地方（集装箱顶）。
    /// A 的围墙：x ±10、z -20..0；门洞：西 z -11..-5，东 z -15..-9，南 x -4..4，北 x -3..3。
    /// </summary>
    static void DressingA()
    {
        var root = new GameObject("Dressing_A");
        var t = root.transform;

        // 院子里的混凝土地坪：4 × 4 块现浇板，板缝露出下面的沥青
        Slab(t, "Pad_A", new Vector3(0f, 0f, -10f), 19.44f, 19.44f, 4, 0.025f);

        // 积水（低洼处、灯下、门口）
        GroundDecal(t, puddleA, -5.5f, -9f, 4.2f, 3.4f, 20f);
        GroundDecal(t, puddleB, 3.5f, -15.5f, 3.6f, 3f, 110f);
        GroundDecal(t, puddleC, 6f, -4f, 2.6f, 2.2f, 60f);
        GroundDecal(t, puddleB, 0.5f, -23.5f, 5f, 3.6f, 0f);
        GroundDecal(t, puddleA, -7f, -31f, 6f, 4.4f, 75f);
        GroundDecal(t, puddleC, 2f, -38f, 5.4f, 4f, 30f);
        GroundDecal(t, puddleA, 13.5f, -11f, 4.4f, 3.2f, 140f);
        GroundDecal(t, puddleB, -13f, -6f, 4f, 3f, 10f);
        GroundDecal(t, puddleC, 1f, 5f, 4.6f, 3.4f, 95f);
        // 油渍
        GroundDecal(t, stainA, 1.2f, -8.6f, 2.2f, 2.2f, 0f);
        GroundDecal(t, stainB, -2.5f, -27f, 3f, 3f, 45f);
        GroundDecal(t, stainA, 8f, -30f, 2.6f, 2.6f, 200f);
        GroundDecal(t, stainB, -6.5f, -16.5f, 1.8f, 1.8f, 100f);
        // 地面标线：南门外的停止线、堆场的车道线
        GroundDecal(t, lineYellow, 0f, -21.6f, 7.6f, 0.16f, 0f);
        GroundDecal(t, lineYellow, -4.6f, -34f, 16f, 0.16f, 90f);
        GroundDecal(t, lineYellow, 4.2f, -45f, 14f, 0.16f, 90f);

        // 墙上的水痕（每面墙的两侧各几条）和编号
        float[] zs = { -18.5f, -15.5f, -12.6f, -3.8f, -1.2f };
        foreach (float z in zs)
        {
            WallDecal(t, z < -14f ? leakA : leakB, new Vector3(-9.75f, 1.7f, z), 90f, 1.1f, 2.6f);      // 西墙内侧（法线 +X）
            WallDecal(t, z < -14f ? leakB : leakA, new Vector3(-10.25f, 1.7f, z + 0.7f), 270f, 1.1f, 2.6f);
        }
        foreach (float z in new[] { -19f, -16.6f, -7.5f, -5f, -2f })
        {
            WallDecal(t, leakA, new Vector3(9.75f, 1.7f, z), 270f, 1.1f, 2.6f);                         // 东墙内侧（法线 -X）
            WallDecal(t, leakB, new Vector3(10.25f, 1.7f, z - 0.6f), 90f, 1.1f, 2.6f);
        }
        foreach (float x in new[] { -9f, -6.8f, -4.8f, 4.9f, 7.2f, 9.2f })
        {
            WallDecal(t, leakB, new Vector3(x, 1.7f, -20.25f), 180f, 1.1f, 2.6f);                       // 南墙外侧（法线 -Z）
            WallDecal(t, leakA, new Vector3(x + 0.4f, 1.7f, -19.75f), 0f, 1.1f, 2.6f);
            WallDecal(t, leakA, new Vector3(x - 0.3f, 1.7f, 0.25f), 0f, 1.1f, 2.6f);                    // 北墙外侧（法线 +Z）
            WallDecal(t, leakB, new Vector3(x, 1.7f, -0.25f), 180f, 1.1f, 2.6f);
        }
        WallDecal(t, stencils["A-01"], new Vector3(6.8f, 1.75f, -20.26f), 180f, 2.2f, 1.1f);            // 南门东侧的墙上
        WallDecal(t, stencils["A"], new Vector3(-10.26f, 1.8f, -15.5f), 270f, 2.4f, 1.2f);              // 西墙外侧
        WallDecal(t, stencils["02"], new Vector3(6.5f, 1.75f, 0.26f), 0f, 2.2f, 1.1f);                  // 北墙外侧

        // 贴墙的管子（落水管 / 线管）和配电箱：都不到 0.25 m 厚
        string pipes = $"{PH}/modular_industrial_pipes_01/modular_industrial_pipes_01.fbx";
        Against(t, pipes, "modular_industrial_pipes_01_pipe02", new Vector3(-9.75f, 0.2f, -17.2f), 90f);
        Against(t, pipes, "modular_industrial_pipes_01_pipe02", new Vector3(9.75f, 0.2f, -3f), 270f);
        Against(t, pipes, "modular_industrial_pipes_01_pipe03", new Vector3(-6f, 0.3f, -0.25f), 180f);
        Against(t, pipes, "modular_industrial_pipes_01_pipe02", new Vector3(8.6f, 0.2f, -19.75f), 0f);
        Against(t, pipes, "modular_industrial_pipes_01_pipe01", new Vector3(8.6f, 2.1f, -19.75f), 0f);
        string power = $"{PH}/power_box_01/power_box_01.fbx";
        Against(t, power, null, new Vector3(-9.75f, 1.25f, -13.8f), 90f);
        Against(t, power, null, new Vector3(5.6f, 1.25f, -19.75f), 0f);
        Against(t, power, null, new Vector3(9.75f, 1.25f, -6.2f), 270f);

        // 靠在墙根的小东西：轮胎（平贴着墙）、油桶罐、塑料筐
        Against(t, $"{PH}/old_tyre/old_tyre.fbx", null, new Vector3(-9.75f, 0f, -4.3f), 90f);
        Against(t, $"{PH}/old_tyre/old_tyre.fbx", null, new Vector3(-9.75f, 0f, -3.55f), 90f, 12f);
        Against(t, $"{PH}/metal_jerrycan/metal_jerrycan.fbx", null, new Vector3(9.75f, 0f, -17.4f), 270f);
        Against(t, $"{PH}/metal_jerrycan/metal_jerrycan.fbx", null, new Vector3(9.75f, 0f, -17.9f), 270f, -9f);
        Against(t, $"{PH}/plastic_crate_03/plastic_crate_03.fbx", null, new Vector3(4.6f, 0f, -0.25f), 180f);
        Against(t, $"{PH}/plastic_crate_03/plastic_crate_03.fbx", null, new Vector3(4.55f, 0.27f, -0.25f), 180f, 7f);
        Against(t, $"{PH}/propane_tank/propane_tank.fbx", null, new Vector3(-8.2f, 0f, -19.75f), 0f);

        // 靠墙立着的货盘、轮胎（纸箱有 0.39 m 厚，超过"贴墙 0.35 m"的线，不放）
        var palletMats = new Dictionary<string, Material> { { "M_wood", wood } };
        Lean(t, $"{Gen}/pallet.fbx", new Vector3(-9.75f, 0f, -18.6f), 90f, palletMats);
        Lean(t, $"{Gen}/pallet.fbx", new Vector3(-9.75f, 0f, -17.9f), 90f, palletMats, 6f);
        Lean(t, $"{Gen}/pallet.fbx", new Vector3(7.6f, 0f, -0.25f), 180f, palletMats);
        Lean(t, $"{Gen}/pallet.fbx", new Vector3(-7.4f, 0f, -20.25f), 180f, palletMats, -5f);
        Lean(t, $"{Gen}/pallet.fbx", new Vector3(10.25f, 0f, -18.4f), 90f, palletMats, 4f);
        Against(t, $"{PH}/old_tyre/old_tyre.fbx", null, new Vector3(10.25f, 0f, -2.2f), 90f);
        Against(t, $"{PH}/old_tyre/old_tyre.fbx", null, new Vector3(-5.2f, 0f, 0.25f), 0f, -8f);

        Add("dressing.A", Save(root, root.name), Vector3.zero, ArtSet.Fit.Exact);

        // 全图的地面：零散的积水和污渍（位置是固定种子随机出来的，每次重拼都一样）。只是贴花，不挡任何东西
        var ground = new GameObject("Dressing_GroundWear");
        var rng = new System.Random(20261123);
        Material[] puddles = { puddleA, puddleB, puddleC }, stains = { stainA, stainB };
        var level = AssetDatabase.LoadAssetAtPath<LevelConfig>(AssetRefs.LevelConfigPath);
        var footprints = level != null ? Footprints(level) : new List<Rect>();
        int skipped = 0;
        for (int i = 0; i < 300; i++)
        {
            float x = -85f + (float)rng.NextDouble() * 185f, z = -105f + (float)rng.NextDouble() * 215f;
            bool inA = x > -12f && x < 12f && z > -24f && z < 4f;       // A 区院子里的是手摆的
            float size = 2.2f + (float)rng.NextDouble() * 4.5f;
            float yaw = (float)rng.NextDouble() * 360f;
            bool puddle = i % 3 != 0;
            if (inA) continue;
            float aspect = 0.6f + (float)rng.NextDouble() * 0.5f;       // 随机数照原来的顺序取完再判断要不要画：留下来的那些位置和以前一样
            bool testZone = (x > 68f && z > -112f && z < -28f) || (x > -92f && x < -48f && z > -107f && z < -68f);
            if (testZone || footprints.Any(q => q.Contains(new Vector2(x, z)))) { skipped++; continue; }   // 中心压在障碍物底下的 / 测试区里的：不画
            GroundDecal(ground.transform, puddle ? puddles[i % 3] : stains[i % 2], x, z, size, size * aspect, yaw);
        }
        Debug.Log($"[ArtKit] GroundWear: skipped {skipped} decals under obstacles / in the test zones");
        Add("dressing.GroundWear", Save(ground, ground.name), Vector3.zero, ArtSet.Fit.Exact);
    }

    /// <summary>
    /// 把一件东西贴到墙上：pos 是墙面上的点（y = 它的底），normalYaw 是墙面的朝向（0 = +Z，90 = +X）。
    /// 它的"背面"贴墙、往外凸出来的是它的厚度（取它自己最薄的那一边当厚度）。tilt 是绕墙面法线歪几度。
    /// </summary>
    static void Against(Transform parent, string fbx, string child, Vector3 pos, float normalYaw, float tilt = 0f)
    {
        var piece = Piece(parent, fbx, child, Vector3.zero, 0f);
        if (piece == null) return;
        var rs = piece.GetComponentsInChildren<Renderer>(true);
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        // 哪根轴最薄，就让它朝墙外：薄的在 X → 转 90°
        float turn = b.size.x < b.size.z ? 90f : 0f;
        float depth = Mathf.Min(b.size.x, b.size.z);
        var holder = new GameObject(piece.name + "_OnWall").transform;
        holder.SetParent(parent, false);
        holder.localPosition = pos;
        holder.localRotation = Quaternion.Euler(0f, normalYaw, 0f) * Quaternion.Euler(0f, 0f, tilt);
        piece.SetParent(holder, false);
        piece.localRotation = Quaternion.Euler(0f, turn, 0f);
        piece.localPosition = new Vector3(0f, 0f, depth * 0.5f + 0.005f);
        if (depth > 0.35f) notes.Add($"{piece.name} is {depth:F2} m deep: too thick to stand against a wall without collision");
    }

    /// <summary>把一只货盘斜靠在墙上（底边离墙 0.28 m，上沿顶着墙）。pos 是墙根上的点，normalYaw 是墙面的朝向，spin 是沿墙歪几度。</summary>
    static void Lean(Transform parent, string fbx, Vector3 pos, float normalYaw, Dictionary<string, Material> mats, float spin = 0f)
    {
        var holder = new GameObject("Leaning").transform;
        holder.SetParent(parent, false);
        holder.localPosition = pos;
        holder.localRotation = Quaternion.Euler(0f, normalYaw + spin, 0f);
        // 货盘本来平躺（1.2 × 0.144 × 0.8，原点在底面中心）：竖起来、长边贴地，再往墙那边倒 14°
        var piece = Piece(holder, fbx, null, Vector3.zero, 0f, Vector3.one, mats, false);
        if (piece == null) return;
        piece.localRotation = Quaternion.Euler(-76f, 0f, 0f);
        piece.localPosition = new Vector3(0f, 0.39f, 0.2f);
    }

    /// <summary>一片现浇混凝土地坪：n × n 块板，板和板之间留 3 cm 的缝，比地面高 thickness。每块板的贴图位置错开。</summary>
    static void Slab(Transform parent, string name, Vector3 center, float sizeX, float sizeZ, int n, float thickness)
    {
        string meshPath = $"{Gen}/{name}.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        if (mesh == null)
        {
            mesh = new Mesh { name = name };
            AssetDatabase.CreateAsset(mesh, meshPath);
        }
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var normals = new List<Vector3>();
        var tris = new List<int>();
        const float gap = 0.03f, bevel = 0.02f;
        float px = sizeX / n, pz = sizeZ / n;
        var rng = new System.Random(5);
        for (int iz = 0; iz < n; iz++)
            for (int ix = 0; ix < n; ix++)
            {
                float x0 = -sizeX / 2 + ix * px + gap / 2, x1 = x0 + px - gap, z0 = -sizeZ / 2 + iz * pz + gap / 2, z1 = z0 + pz - gap;
                var off = new Vector2((float)rng.NextDouble() * 7f, (float)rng.NextDouble() * 7f);
                // 顶面（四边往里收一点）+ 一圈斜边落到地面
                Vector3[] top = { new Vector3(x0 + bevel, thickness, z0 + bevel), new Vector3(x1 - bevel, thickness, z0 + bevel), new Vector3(x1 - bevel, thickness, z1 - bevel), new Vector3(x0 + bevel, thickness, z1 - bevel) };
                Vector3[] bot = { new Vector3(x0, 0f, z0), new Vector3(x1, 0f, z0), new Vector3(x1, 0f, z1), new Vector3(x0, 0f, z1) };
                int b0 = verts.Count;
                foreach (var v in top) { verts.Add(v); uvs.Add(new Vector2(v.x, v.z) + off); normals.Add(Vector3.up); }
                tris.AddRange(new[] { b0, b0 + 2, b0 + 1, b0, b0 + 3, b0 + 2 });
                for (int k = 0; k < 4; k++)
                {
                    int k2 = (k + 1) % 4, s = verts.Count;
                    Vector3 nrm = Vector3.Cross(top[k2] - top[k], bot[k] - top[k]).normalized;
                    foreach (var v in new[] { top[k], top[k2], bot[k2], bot[k] }) { verts.Add(v); uvs.Add(new Vector2(v.x, v.z) + off); normals.Add((nrm + Vector3.up).normalized); }
                    tris.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });
                }
            }
        mesh.Clear();
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetNormals(normals);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);

        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = center;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = concreteFloor;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    /// <summary>往地面上投一张贴花：中心 (x, z)，宽 w（沿 yaw 转过之后的 X）× 长 l，绕 y 轴转 yaw 度。</summary>
    static void GroundDecal(Transform parent, Material mat, float x, float z, float w, float l, float yaw)
    {
        if (mat == null) return;
        var go = new GameObject("Decal_" + mat.name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(x, 0.2f, z);
        go.transform.localRotation = Quaternion.Euler(90f, yaw, 0f);
        var dp = go.AddComponent<DecalProjector>();
        dp.material = mat;
        dp.size = new Vector3(w, l, 0.45f);          // 从 y = 0.2 往下投 0.45 m：盖得到地面和地坪，够不着半人高的东西
        dp.pivot = new Vector3(0f, 0f, 0.225f);
        dp.drawDistance = 70f;
        dp.fadeScale = 0.85f;
    }

    /// <summary>往墙上投一张贴花：pos 是墙面上贴花的中心，normalYaw 是墙面的朝向（0 = +Z，90 = +X），w × h 是贴花的宽和高。</summary>
    static void WallDecal(Transform parent, Material mat, Vector3 pos, float normalYaw, float w, float h)
    {
        if (mat == null) return;
        var go = new GameObject("Decal_" + mat.name);
        go.transform.SetParent(parent, false);
        Quaternion face = Quaternion.Euler(0f, normalYaw, 0f);
        go.transform.localPosition = pos + face * Vector3.forward * 0.1f;
        go.transform.localRotation = face * Quaternion.Euler(0f, 180f, 0f); // 投影方向 = 朝墙里
        var dp = go.AddComponent<DecalProjector>();
        dp.material = mat;
        dp.size = new Vector3(w, h, 0.3f);
        dp.pivot = new Vector3(0f, 0f, 0.15f);
        dp.drawDistance = 50f;
        dp.fadeScale = 0.85f;
    }

    // ------------------------------------------------------------------ 材质的另外几种做法

    /// <summary>直接用三张贴图建一份 HDRP/Lit（烘出来的贴图用这个）。</summary>
    static Material Lit(string name, string diff, string normal, string mask, float metersPerTile, Color tint, float smoothMin, float smoothMax)
    {
        string path = $"{Mats}/Kit_{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("HDRP/Lit"));
            AssetDatabase.CreateAsset(mat, path);
        }
        var d = AssetDatabase.LoadAssetAtPath<Texture2D>(diff);
        if (d == null) notes.Add($"texture {diff} missing (run bake_textures.py)");
        mat.SetColor("_BaseColor", tint);
        mat.SetTexture("_BaseColorMap", d);
        mat.SetTexture("_NormalMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normal));
        mat.SetFloat("_NormalScale", 1f);
        mat.SetTexture("_MaskMap", AssetDatabase.LoadAssetAtPath<Texture2D>(mask));
        mat.SetTextureScale("_BaseColorMap", Vector2.one / metersPerTile);
        mat.SetFloat("_MetallicRemapMin", 0f); mat.SetFloat("_MetallicRemapMax", 1f);
        mat.SetFloat("_AORemapMin", 0f); mat.SetFloat("_AORemapMax", 1f);
        mat.SetFloat("_SmoothnessRemapMin", smoothMin);
        mat.SetFloat("_SmoothnessRemapMax", smoothMax);
        HDMaterial.ValidateMaterial(mat);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    /// <summary>一份会发光的纯色 HDRP/Lit（信号灯用；玩法代码运行时会改它的 _EmissiveColor）。emissive 是 HDR 颜色（nit）。</summary>
    static Material Emissive(string name, Color baseColor, Color emissive)
    {
        string path = $"{Mats}/Kit_{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("HDRP/Lit"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.SetColor("_BaseColor", baseColor);
        mat.SetFloat("_Smoothness", 0.7f);
        mat.SetFloat("_UseEmissiveIntensity", 0f);
        mat.SetColor("_EmissiveColor", emissive);
        HDMaterial.ValidateMaterial(mat);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    /// <summary>不发光的纯色材质（生物的皮、牙、木头）：颜色 + 光滑度。</summary>
    static Material Soft(string name, Color baseColor, float smoothness)
    {
        var mat = Emissive(name, baseColor, Color.black);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    /// <summary>不发光的布料：一张平铺的颜色贴图（模型的 UV 是按米算的盒式投影）+ 固定的光滑度。</summary>
    static Material Cloth(string name, string diff, float metersPerTile, Color tint, float smoothness)
    {
        var mat = Soft(name, tint, smoothness);
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(diff);
        if (tex == null) notes.Add($"texture {diff} missing (run gen_props.py camo)");
        mat.SetTexture("_BaseColorMap", tex);
        mat.SetTextureScale("_BaseColorMap", Vector2.one / metersPerTile);
        HDMaterial.ValidateMaterial(mat);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    /// <summary>贴花材质（HDRP/Decal）：贴图的 alpha 是范围。flatten = 把底下的法线抹平（积水是平的）；smoothness 是贴花盖住的地方变得多光滑。</summary>
    static Material Decal(string name, string texture, float smoothness, bool flatten)
    {
        string path = $"{Mats}/Decal_{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("HDRP/Decal"));
            AssetDatabase.CreateAsset(mat, path);
        }
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texture);
        if (tex == null) notes.Add($"texture {texture} missing (run bake_textures.py)");
        mat.SetTexture("_BaseColorMap", tex);
        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_AffectAlbedo", 1f);
        mat.SetFloat("_AffectNormal", flatten ? 1f : 0f);
        mat.SetFloat("_AffectSmoothness", 1f);
        mat.SetFloat("_AffectMetal", 0f);
        mat.SetFloat("_AffectAO", 0f);
        mat.SetFloat("_NormalBlendSrc", 0f);
        mat.SetFloat("_MaskBlendSrc", 0f);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_DecalBlend", 1f);
        HDMaterial.ValidateMaterial(mat);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // ------------------------------------------------------------------ 全图：其余的建筑、地形、边界、远景

    /// <summary>
    /// A 区以外原来还是灰盒的东西：烟囱、电塔、龙门吊、机器、变压器、板房、屋顶、高台、坡道、岩石、边界墙。
    /// 各处同一类东西的尺寸差一点，所以都按"照盒子的尺寸拉伸"来配（拉伸幅度不大；高台 / 坡道 / 边界墙用按世界坐标铺贴图的材质，拉伸了贴图也不变形）。
    /// </summary>
    static void MapStructures()
    {
        var brick = Kit("Brick", "factory_brick", 1.5f, new Color(0.72f, 0.7f, 0.68f), 0.15f, 0.65f);
        var glass = Emissive("Glass_Dark", new Color(0.02f, 0.025f, 0.03f), Color.black);
        var concreteTri = Triplanar("Concrete_Triplanar", concreteWall, 3f);
        var floorTri = Triplanar("Concrete_Floor_Triplanar", concreteFloor, 3f);

        GameObject One(string name, string file, Dictionary<string, Material> mats)
        {
            var root = new GameObject(name);
            Piece(root.transform, $"{Gen}/{file}.fbx", null, Vector3.zero, 180f, Vector3.one, mats, false);
            return Save(root, name);
        }
        void Labels(GameObject prefab, Vector3 nominal, string kind, params string[] labels)
        {
            foreach (var l in labels) Add($"obstacle.{kind}:{l}", prefab, nominal, ArtSet.Fit.Stretch);
        }
        // 外圈加密的建筑群（infill_layout.py）：标签是 IF 开头的，按前缀配

        var chimney = One("Building_Chimney", "chimney", new Dictionary<string, Material> { { "M_brick", brick }, { "M_concrete", concreteWall }, { "M_steel", steelDark } });
        Labels(chimney, new Vector3(1.5f, 13f, 1.5f), "Building", "WH_Chimney", "PH_Chimney", "WS_Chimney", "FH_Stack", "IFChim*");

        var pylon = One("Building_Pylon", "pylon", new Dictionary<string, Material> { { "M_steel", steelGalv }, { "M_concrete", concreteWall } });
        Labels(pylon, new Vector3(1.2f, 13f, 1.2f), "Building", "ABR_Pylon", "SUB_Pylon", "IFPylon*");
        Labels(pylon, new Vector3(1.2f, 13f, 1.2f), "Wall", "C_Mast");   // relay C 的通信塔：布局里它是一根 1 × 12 × 1 的"墙"，原来一直是灰盒（审查第 2 轮指出来的）

        // 龙门吊：腿和大梁是一个 fbx 里的两件
        var gantryMats = new Dictionary<string, Material> { { "M_paint", paints["Ochre"] }, { "M_steel", steelDark }, { "M_concrete", concreteWall } };
        var leg = new GameObject("Building_GantryLeg");
        Piece(leg.transform, $"{Gen}/gantry.fbx", "gantry_leg", Vector3.zero, 180f, Vector3.one, gantryMats, false);
        Labels(Save(leg, leg.name), new Vector3(1.2f, 14f, 1.2f), "Building", "DockW_Leg1", "DockW_Leg2", "DockE_Leg1", "DockE_Leg2");
        var beam = new GameObject("Roof_GantryBeam");
        Piece(beam.transform, $"{Gen}/gantry.fbx", "gantry_beam", Vector3.zero, 180f, Vector3.one, gantryMats, false);
        Labels(Save(beam, beam.name), new Vector3(1.6f, 1.2f, 16f), "Roof", "DockW_Beam", "DockE_Beam");

        var machine = One("Building_Machine", "machine_block", new Dictionary<string, Material> { { "M_paint", paints["Green"] }, { "M_steel", steelDark } });
        Labels(machine, new Vector3(2.5f, 2f, 2.5f), "Building", "PH_Machine", "WS_Machine", "FH_Press", "IFMach*");
        var transformer = One("Building_Transformer", "transformer", new Dictionary<string, Material> { { "M_paint", paints["Grey"] }, { "M_steel", steelDark }, { "M_concrete", concreteWall } });
        Labels(transformer, new Vector3(2.5f, 2.2f, 2.5f), "Building", "SUB_Block1", "SUB_Block2", "IFXfmr*");

        var shedMats = new Dictionary<string, Material> { { "M_paint", paints["Blue"] }, { "M_steel", steelDark }, { "M_glass", glass } };
        Labels(One("Building_Shed", "shed", shedMats), new Vector3(4f, 3f, 5f), "Building", "SP_ShedW", "SP_ShedE", "IFShed*");

        // 第三批场景件（gen_props.py 的 truck / forklift / tower / silo / pipes / fuel）：infill_layout.py 第三遍摆的，标签都是 IF 开头。
        // 都按"拉伸到盒子"配：名义尺寸就是碰撞盒，所以外形和碰撞一样大
        var tire = Soft("Tire", new Color(0.035f, 0.035f, 0.035f), 0.25f);
        var bore = Soft("Dark", new Color(0.01f, 0.01f, 0.012f), 0.1f);
        GameObject OneOf(string name, string file, string child, Dictionary<string, Material> mats)
        {
            var root = new GameObject(name);
            Piece(root.transform, $"{Gen}/{file}.fbx", child, Vector3.zero, 180f, Vector3.one, mats, false);
            return Save(root, name);
        }
        Dictionary<string, Material> Truck(string cab, string cargo) => new Dictionary<string, Material> {
            { "M_cab", paints[cab] }, { "M_paint", paints[cargo] }, { "M_steel", steelDark }, { "M_tire", tire }, { "M_glass", glass } };
        var truckSize = new Vector3(2.6f, 3f, 7.4f);
        Labels(OneOf("Vehicle_Truck_A", "truck", "truck_box", Truck("Blue", "Grey")), truckSize, "Building", "IFTruck*");
        Labels(OneOf("Vehicle_Truck_B", "truck", "truck_box", Truck("Ochre", "Green_1")), truckSize, "Building", "IFTruck*");   // 同一个标签两份 = 两种配色轮着用
        Labels(OneOf("Vehicle_Tanker", "truck", "truck_tank", Truck("Red", "Grey_1")), truckSize, "Building", "IFTanker*");
        Labels(One("Vehicle_Forklift", "forklift", new Dictionary<string, Material> { { "M_paint", paints["Ochre_1"] }, { "M_steel", steelDark }, { "M_tire", tire } }),
            new Vector3(1.4f, 2.2f, 3.3f), "Building", "IFFork*");
        Labels(One("Building_GuardTower", "guard_tower", new Dictionary<string, Material> { { "M_concrete", concreteWall }, { "M_paint", paints["Green"] },
            { "M_steel", steelDark }, { "M_glass", glass } }), new Vector3(2.6f, 6f, 2.6f), "Building", "IFTower*");
        Labels(One("Building_Silo", "silo", new Dictionary<string, Material> { { "M_paint", paints["Grey_2"] }, { "M_steel", steelDark }, { "M_concrete", concreteWall } }),
            new Vector3(2.6f, 7f, 3f), "Building", "IFSilo*");
        Labels(One("Prop_PipeStack", "pipe_stack", new Dictionary<string, Material> { { "M_concrete", concreteWall }, { "M_dark", bore }, { "M_wood", wood } }),
            new Vector3(2.3f, 2.2f, 3.2f), "Building", "IFPipe*");
        var stationMats = new Dictionary<string, Material> { { "M_paint", paints["Ochre"] }, { "M_steel", steelDark }, { "M_concrete", concreteWall }, { "M_glass", glass } };
        Labels(OneOf("Building_CanopyPost", "fuel_station", "canopy_post", stationMats), new Vector3(0.4f, 3.6f, 0.4f), "Building", "IFPost*");
        Labels(OneOf("Prop_FuelPump", "fuel_station", "fuel_pump", stationMats), new Vector3(1f, 1.7f, 0.5f), "Building", "IFPump*");

        // 第四批（gen_props.py 的 water / kiosk / rack / dumpster / reel）：infill_layout.py 第四遍摆的
        Labels(One("Building_WaterTower", "water_tower", new Dictionary<string, Material> { { "M_concrete", concreteWall }, { "M_paint", paints["Grey_1"] }, { "M_steel", steelDark } }),
            new Vector3(3.2f, 9f, 3.2f), "Building", "IFWater*");
        Labels(One("Building_Kiosk", "kiosk", new Dictionary<string, Material> { { "M_paint", paints["Blue_1"] }, { "M_steel", steelDark }, { "M_glass", glass }, { "M_concrete", concreteWall } }),
            new Vector3(2.4f, 2.7f, 2.4f), "Building", "IFKiosk*");
        Labels(One("Prop_Dumpster", "dumpster", new Dictionary<string, Material> { { "M_paint", paints["Green"] }, { "M_steel", steelDark }, { "M_dark", bore } }),
            new Vector3(1.1f, 1.35f, 1.9f), "Building", "IFDump*");
        Labels(One("Prop_CableReel", "cable_reel", new Dictionary<string, Material> { { "M_wood", wood }, { "M_dark", bore }, { "M_steel", steelDark } }),
            new Vector3(1.1f, 1.8f, 1.8f), "Building", "IFReel*");
        // 管廊的一跨是"屋顶"种类（人从底下过）：点了名的标签排在通用的屋顶板前面
        Labels(One("Roof_PipeRack", "pipe_rack", new Dictionary<string, Material> { { "M_steel", steelDark }, { "M_paint", paints["Ochre_2"] } }),
            new Vector3(1.4f, 0.6f, 6f), "Roof", "IFRack*");
        // 两层摞着的 40 尺集装箱：下面一只、上面一只（错开 4 cm、掉个头），两种配色轮着用
        foreach (var (lower, upper) in new[] { ("Red_1", "Blue"), ("Green", "Ochre_1") })
        {
            var stack = new GameObject($"Building_Stack_{lower}_{upper}");
            Piece(stack.transform, $"{Gen}/container_40.fbx", null, Vector3.zero, 180f, Vector3.one,
                new Dictionary<string, Material> { { "M_paint", paints[lower] }, { "M_steel", steelDark } }, false);
            Piece(stack.transform, $"{Gen}/container_40.fbx", null, new Vector3(0.04f, 2.6f, -0.06f), 0f, Vector3.one,
                new Dictionary<string, Material> { { "M_paint", paints[upper] }, { "M_steel", steelDark } }, false);
            Labels(Save(stack, stack.name), new Vector3(2.5f, 5.2f, 12f), "Building", "IFStack*");
        }

        // 屋顶板：所有 Roof 种类（龙门吊的大梁上面单独点了名）
        var roof = One("Roof_Panel", "roof_panel", new Dictionary<string, Material> { { "M_roof", paints["Grey"] }, { "M_steel", steelDark } });
        Add("obstacle.Roof", roof, new Vector3(10f, 0.3f, 10f), ArtSet.Fit.Stretch);

        // 高台和坡道：一块混凝土（顶面就是走的面，外形和碰撞盒完全一样）
        var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        foreach (var (kind, mat) in new[] { ("Platform", concreteTri), ("Ramp", floorTri) })
        {
            var root = new GameObject($"Terrain_{kind}");
            var block = new GameObject("Block");
            block.transform.SetParent(root.transform, false);
            block.transform.localPosition = new Vector3(0f, 0.5f, 0f);
            block.AddComponent<MeshFilter>().sharedMesh = cube;
            block.AddComponent<MeshRenderer>().sharedMaterial = mat;
            Add($"obstacle.{kind}", Save(root, root.name), Vector3.one, ArtSet.Fit.Stretch);
        }

        // 岩石：两块扫描的石头，拉伸到各自的盒子里
        foreach (var id in new[] { "rock_07", "rock_09" })
        {
            var root = new GameObject($"Rock_{id}");
            var piece = Piece(root.transform, $"{PH}/{id}/{id}.fbx", null, Vector3.zero, 0f);
            if (piece == null) { Object.DestroyImmediate(root); continue; }
            var rs = root.GetComponentsInChildren<Renderer>();
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            Add("obstacle.Rock", Save(root, root.name), b.size, ArtSet.Fit.Stretch);
        }

        // 边界墙：4 m 高的预制板，5 m 一段
        var boundary = One("Wall_Boundary", "boundary_panel", new Dictionary<string, Material> { { "M_concrete", concreteTri } });
        Add("obstacle.Wall:Boundary_*", boundary, new Vector3(1f, 4f, 5f), ArtSet.Fit.Tile);
    }

    /// <summary>布局里每个障碍物（屋顶除外）在地面上占的矩形（按朝向取外接的正矩形）。</summary>
    static List<Rect> Footprints(LevelConfig level)
    {
        var rects = new List<Rect>();
        foreach (var o in level.obstacles)
        {
            if (o.kind == LevelConfig.ObstacleKind.Roof) continue;
            float a = o.yaw * Mathf.Deg2Rad, c = Mathf.Abs(Mathf.Cos(a)), s = Mathf.Abs(Mathf.Sin(a));
            float hx = (o.size.x * c + o.size.z * s) * 0.5f, hz = (o.size.x * s + o.size.z * c) * 0.5f;
            rects.Add(new Rect(o.position.x - hx, o.position.z - hz, hx * 2f, hz * 2f));
        }
        return rects;
    }

    /// <summary>
    /// 现有建筑的墙和屋顶上挂的东西：卷帘门、落水管、配电箱、通风口、空调外机、壁灯、牌子、电缆桥架、屋顶机组。
    /// 几何体是 `gen_props.py dressing` 照 LevelConfig 生成的**一个**网格（世界坐标），所以整张图只多一个渲染器；不带碰撞，都不超过 0.3 m 厚。
    /// **改了布局之后先重跑 `gen_props.py … dressing` 再跑这里**，不然挂件还留在原来的墙的位置上。
    /// </summary>
    static void DressingBuildings()
    {
        var mats = new Dictionary<string, Material> { { "M_steel", steelDark }, { "M_paint", paints["Grey_2"] },
            { "M_dark", Soft("Dark", new Color(0.01f, 0.01f, 0.012f), 0.1f) }, { "M_shutter", paints["Green_2"] }, { "M_sign", paints["Ochre_2"] } };
        var root = new GameObject("Dressing_Buildings");
        if (Piece(root.transform, $"{Gen}/dressing_buildings.fbx", null, Vector3.zero, 180f, Vector3.one, mats, false) == null) { Object.DestroyImmediate(root); return; }
        Add("dressing.Buildings", Save(root, root.name), Vector3.zero, ArtSet.Fit.Exact);
    }

    /// <summary>
    /// 几条路的黄色中线："出生点 → A → B / C → 撤离点"，一段 3.2 m、隔 4.8 m 一段的虚线（全图零散的积水和油渍在 DressingA 末尾的 GroundWear 里）。
    /// 都是贴花，不带碰撞。位置是照 LevelConfig 现算的：压在障碍物上的那一段不画——所以**改了布局之后要重跑 ArtKit.Build**。
    /// </summary>
    static void DressingMap()
    {
        var level = AssetDatabase.LoadAssetAtPath<LevelConfig>(AssetRefs.LevelConfigPath);
        if (level == null) { notes.Add("DressingMap: LevelConfig missing"); return; }
        var root = new GameObject("Dressing_Map");
        var t = root.transform;

        var rects = Footprints(level);
        bool Blocked(float x, float z, float r) => rects.Any(q => x > q.xMin - r && x < q.xMax + r && z > q.yMin - r && z < q.yMax + r);

        Vector3 Relay(int k) => k < level.relays.Length ? level.relays[k].position : level.playerSpawn;
        var roads = new[] { (level.playerSpawn, Relay(0)), (Relay(0), Relay(1)), (Relay(0), Relay(2)), (Relay(1), Relay(2)), (Relay(2), level.exfilBeacon) };
        int dashes = 0;
        foreach (var (from, to) in roads)
        {
            Vector3 d = to - from;
            d.y = 0f;
            float len = d.magnitude;
            if (len < 1f) continue;
            d /= len;
            float yaw = Mathf.Atan2(-d.z, d.x) * Mathf.Rad2Deg;
            for (float at = 14f; at < len - 14f; at += 8f)          // 两头各留 14 m：relay 和出生点跟前不画
            {
                Vector3 p = from + d * at;
                bool inYardA = Mathf.Abs(p.x) < 10.5f && p.z > -20.5f && p.z < 0.5f;   // A 的院子里是地坪，不画路中线
                if (inYardA || Blocked(p.x, p.z, 0.4f)) continue;
                GroundDecal(t, lineYellow, p.x, p.z, 3.2f, 0.16f, yaw);
                dashes++;
            }
        }
        Debug.Log($"[ArtKit] DressingMap: {dashes} road dashes");
        Add("dressing.Map", Save(root, root.name), Vector3.zero, ArtSet.Fit.Exact);
    }

    /// <summary>围墙外面的远景：厂房、烟囱、储罐、塔吊的剪影（在雾里只看得见轮廓）。离地图边界 15 m 以上，人到不了。</summary>
    static void Skyline()
    {
        var far = Emissive("Far", new Color(0.045f, 0.05f, 0.055f), Color.black);
        far.SetFloat("_Smoothness", 0.15f);
        var mats = new Dictionary<string, Material> { { "M_far", far } };
        var root = new GameObject("Dressing_Skyline");
        var t = root.transform;
        string fbx = $"{Gen}/skyline.fbx";
        void Put(string piece, float x, float z, float yaw, float scale = 1f) => Piece(t, fbx, piece, new Vector3(x, 0f, z), yaw, Vector3.one * scale, mats, false);
        Put("sky_hall", -172f, 60f, 90f); Put("sky_hall", 176f, -40f, 90f, 1.2f); Put("sky_hall", 40f, 186f, 0f);
        Put("sky_hall", -60f, -188f, 0f, 1.1f); Put("sky_hall", 168f, 150f, 45f); Put("sky_hall", -185f, -120f, 30f, 0.9f);
        Put("sky_stack", -152f, 20f, 0f); Put("sky_stack", 152f, 72f, 0f, 1.15f); Put("sky_stack", 10f, 172f, 0f, 0.9f);
        Put("sky_stack", -92f, 178f, 0f, 1.1f); Put("sky_stack", 122f, -172f, 0f); Put("sky_stack", -168f, -62f, 0f, 0.85f);
        Put("sky_tank", 166f, 10f, 0f); Put("sky_tank", -162f, 122f, 0f, 1.1f); Put("sky_tank", 82f, -178f, 0f); Put("sky_tank", -22f, -172f, 0f, 0.8f);
        Put("sky_cooling", -205f, 150f, 0f); Put("sky_cooling", -238f, 118f, 0f, 0.9f); Put("sky_cooling", 198f, 104f, 0f); Put("sky_cooling", 150f, -205f, 0f, 1.1f);
        Put("sky_cooling", -128f, -212f, 0f, 0.85f);
        Put("sky_crane", -146f, -30f, 40f); Put("sky_crane", 142f, -112f, 200f, 1.1f); Put("sky_crane", 62f, 162f, 120f);
        Add("dressing.Skyline", Save(root, root.name), Vector3.zero, ArtSet.Fit.Exact);
    }

    /// <summary>照一份材质抄一份"按世界坐标铺贴图"的（三向投影）：物体被拉伸了，贴图的疏密也不变。</summary>
    static Material Triplanar(string name, Material from, float metersPerTile)
    {
        string path = $"{Mats}/Kit_{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(from);
            AssetDatabase.CreateAsset(mat, path);
        }
        else mat.CopyPropertiesFromMaterial(from);
        mat.SetFloat("_UVBase", 5f);                       // 5 = Triplanar
        mat.SetFloat("_TexWorldScale", 1f / metersPerTile);
        mat.SetTextureScale("_BaseColorMap", Vector2.one);
        HDMaterial.ValidateMaterial(mat);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // ------------------------------------------------------------------ 角色和武器（第一批：第一人称步枪、无人机）

    static void Characters()
    {
        var gunMetal = Kit("Gun_Metal", "metal_plate_02", 0.5f, new Color(0.2f, 0.2f, 0.22f), 0.35f, 0.82f);
        var polymer = Emissive("Gun_Polymer", new Color(0.03f, 0.03f, 0.035f), Color.black);
        polymer.SetFloat("_Smoothness", 0.38f);
        var droneShell = Emissive("Drone_Shell", new Color(0.07f, 0.08f, 0.1f), Color.black);
        droneShell.SetFloat("_Smoothness", 0.5f);
        var droneEye = Emissive("Drone_Eye", new Color(0.02f, 0.03f, 0.04f), new Color(0.2f, 0.7f, 1f) * 1.5f); // 运行时由 DroneAI 按状态改

        // 第一人称的枪：无托式脉冲卡宾枪。枪口在 (0, 0.01, 0.38)，瞄具框的中心在 (0, 0.066, -0.06)——都和灰盒枪一样（弹道、开镜对位不变）。
        // "body" 信号 = 枪身和枪管（拿着强力武器时发微光）；"barrel" 挂点 = 枪管（强力武器时被放粗）。
        // 两侧的发光条和弹药屏不进信号，所以一直是青色（青 = 己方，ART_BIBLE 的保留色）
        var gunShell = Kit("Gun_Shell", "metal_plate_02", 0.5f, new Color(0.4f, 0.47f, 0.5f), 0.25f, 0.55f);   // 深的枪灰：浅色的外壳在手电底下是一大块亮斑，开镜时就在准星下面
        var gunGlow = Emissive("Gun_Glow", new Color(0.02f, 0.05f, 0.06f), new Color(0.15f, 0.85f, 1f) * 0.5f);
                var gunScreen = Emissive("Gun_Screen", new Color(0.003f, 0.005f, 0.006f), new Color(0.15f, 0.85f, 1f) * 0.6f);   // 顶面上的弹药屏
        gunScreen.SetFloat("_Smoothness", 0.1f);
        var mats = new Dictionary<string, Material> { { "M_gun_shell", gunShell }, { "M_gun_metal", gunMetal }, { "M_gun_polymer", polymer }, { "M_glow", gunGlow }, { "M_screen", gunScreen } };
        var view = new GameObject("View_Pulse");
        Piece(view.transform, $"{Gen}/pulse_rifle.fbx", "pulse_body", Vector3.zero, 180f, Vector3.one, mats, false);
        var barrel = Piece(view.transform, $"{Gen}/pulse_rifle.fbx", "pulse_barrel", Vector3.zero, 180f, Vector3.one, mats, false);
        var rig = view.AddComponent<VisualRig>();
        rig.isArt = true;
        rig.AddSignal(VisualIds.Body, view.GetComponentsInChildren<Renderer>(true));
        rig.AddSocket(VisualIds.Barrel, barrel);
        Piece(view.transform, $"{Gen}/pulse_rifle.fbx", "pulse_glow", Vector3.zero, 180f, Vector3.one, mats, false);
        // 主角的手：手套 + 作战服的袖子（和突击位队友同一身衣服，材质同名，后面队友那一段用的是同一份）。也不进"整把枪发光"的信号
        var handMats = new Dictionary<string, Material> {
            { "M_sleeve", Cloth("Mate_Uniform_Assault", $"{Gen}/Textures/camo_olive_diff.png", 0.6f, new Color(0.85f, 0.85f, 0.85f), 0.22f) },
            { "M_glove", Soft("Mate_Glove", new Color(0.06f, 0.06f, 0.055f), 0.35f) } };
        Piece(view.transform, $"{Gen}/pulse_rifle.fbx", "pulse_hands", Vector3.zero, 180f, Vector3.one, handMats, false);
        Add("viewmodel", Save(view, view.name), Vector3.zero, ArtSet.Fit.Exact);

        // 狗：照用户给的图做的"盾刀柴犬"。"head" 信号 = 眼睛和嘴里（平时暗红，起跳前变橙，弹反窗口闪白）；"body" = 身子（打中闪白）
        var furTan = Soft("Creature_Fur_Tan", new Color(0.74f, 0.42f, 0.2f), 0.25f);
        var furCream = Soft("Creature_Fur_Cream", new Color(0.88f, 0.78f, 0.6f), 0.25f);
        var dark = Soft("Creature_Dark", new Color(0.02f, 0.018f, 0.016f), 0.75f);
        var tooth = Soft("Creature_Tooth", new Color(0.85f, 0.82f, 0.72f), 0.6f);
        var shieldWood = Soft("Creature_Shield", new Color(0.15f, 0.095f, 0.055f), 0.35f);
        var blade = Soft("Creature_Blade", new Color(0.62f, 0.63f, 0.65f), 0.72f);
        blade.SetFloat("_Metallic", 1f);
        var dogEye = Emissive("Creature_Eye_Dog", new Color(0.02f, 0.01f, 0.01f), new Color(0.9f, 0.25f, 0.2f) * 0.6f);   // 运行时由 DogAI 按状态改
        var cmats = new Dictionary<string, Material> { { "M_fur_tan", furTan }, { "M_fur_cream", furCream }, { "M_dark", dark }, { "M_tooth", tooth },
            { "M_blade", blade }, { "M_shield", shieldWood }, { "M_eye", dogEye } };
        var dog = new GameObject("Enemy_Dog");
        var dogBody = Piece(dog.transform, $"{Gen}/creature_dog.fbx", "dogc_body", Vector3.zero, 180f, Vector3.one, cmats, false);
        var dogGlow = Piece(dog.transform, $"{Gen}/creature_dog.fbx", "dogc_glow", Vector3.zero, 180f, Vector3.one, cmats, false);
        rig = dog.AddComponent<VisualRig>();
        rig.isArt = true;
        rig.AddSignal(VisualIds.Head, dogGlow.GetComponentsInChildren<Renderer>(true));
        rig.AddSignal(VisualIds.Body, dogBody.GetComponentsInChildren<Renderer>(true));
        Add("dog", Save(dog, dog.name), Vector3.zero, ArtSet.Fit.Exact);

        // 枪兵：照用户给的图做的黄色梨形怪。"head" 信号 = 两只鼓出来的眼睛（没发现人是绿的，发现了变红，被瘫痪是青的）。
        // 双手端着一把鼓式冲锋枪（和身子在同一个 fbx 里，姿势是照着它摆的）：枪口在右 0.2、高 1.3、前 0.7 = GunnerAI.Muzzle
        var skin = Soft("Creature_Skin_Yellow", new Color(0.95f, 0.74f, 0.1f), 0.5f);
        var hand = Soft("Creature_Hand", new Color(0.36f, 0.34f, 0.31f), 0.4f);
        var gunEye = Emissive("Creature_Eye_Gunner", new Color(0.05f, 0.3f, 0.08f), new Color(0.2f, 1f, 0.25f) * 0.6f);   // 运行时由 GunnerAI 按状态改
        var gmats = new Dictionary<string, Material> { { "M_skin_yellow", skin }, { "M_fur_cream", furCream }, { "M_hand", hand }, { "M_dark", dark },
            { "M_eye", gunEye }, { "M_gun_shell", gunMetal }, { "M_gun_metal", polymer }, { "M_gun_polymer", polymer } };
        var gunner = new GameObject("Enemy_Gunner");
        Piece(gunner.transform, $"{Gen}/creature_gunner.fbx", "gunc_body", Vector3.zero, 180f, Vector3.one, gmats, false);
        var gunEyes = Piece(gunner.transform, $"{Gen}/creature_gunner.fbx", "gunc_eyes", Vector3.zero, 180f, Vector3.one, gmats, false);
        Piece(gunner.transform, $"{Gen}/creature_gunner.fbx", "gunc_gun", Vector3.zero, 180f, Vector3.one, gmats, false);
        rig = gunner.AddComponent<VisualRig>();
        rig.isArt = true;
        rig.AddSignal(VisualIds.Head, gunEyes.GetComponentsInChildren<Renderer>(true));
        Add("gunner", Save(gunner, gunner.name), Vector3.zero, ArtSet.Fit.Exact);

        // 队友：端着卡宾枪的人类士兵。突击位是橄榄绿迷彩 + 小背包；支援位是沙色迷彩 + 大背包和背上的白十字——隔着十几米看剪影和颜色就分得开。
        // "body" 信号 = 衣服、装具和枪（打中闪白）。识别灯（头盔后、两肩、胸口、背包）不进信号，一直是青色（青 = 己方）
        var mateGlow = Emissive("Mate_Glow", new Color(0.02f, 0.05f, 0.06f), new Color(0.15f, 0.85f, 1f) * 4f);
        var mateGlove = Soft("Mate_Glove", new Color(0.06f, 0.06f, 0.055f), 0.35f);
        var mateBoot = Soft("Mate_Boot", new Color(0.075f, 0.06f, 0.045f), 0.4f);
        var mateMask = Soft("Mate_Mask", new Color(0.07f, 0.07f, 0.075f), 0.2f);
        var mateLens = Soft("Mate_Lens", new Color(0.02f, 0.045f, 0.055f), 0.92f);
        var mateMark = Soft("Mate_Mark", new Color(0.85f, 0.85f, 0.82f), 0.3f);
        foreach (var (role, fbx, pre, camo, vest, helmet) in new[]
        {
            ("assault", "soldier_assault", "matea", "olive", new Color(0.2f, 0.215f, 0.15f), new Color(0.16f, 0.18f, 0.125f)),
            ("support", "soldier_support", "mates", "tan", new Color(0.37f, 0.32f, 0.225f), new Color(0.33f, 0.29f, 0.2f)),
        })
        {
            string tag = char.ToUpperInvariant(role[0]) + role.Substring(1);
            var uniform = Cloth($"Mate_Uniform_{tag}", $"{Gen}/Textures/camo_{camo}_diff.png", 0.6f, new Color(0.85f, 0.85f, 0.85f), 0.22f);
            var mmats = new Dictionary<string, Material> { { "M_uniform", uniform }, { "M_glove", mateGlove }, { "M_boot", mateBoot }, { "M_mask", mateMask },
                { "M_vest", Soft($"Mate_Vest_{tag}", vest, 0.25f) }, { "M_helmet", Soft($"Mate_Helmet_{tag}", helmet, 0.35f) }, { "M_pad", polymer },
                { "M_lens", mateLens }, { "M_mark", mateMark }, { "M_gun_metal", gunMetal }, { "M_gun_polymer", polymer }, { "M_glow", mateGlow } };
            var mate = new GameObject($"Mate_{tag}");
            var mateBody = Piece(mate.transform, $"{Gen}/{fbx}.fbx", $"{pre}_body", Vector3.zero, 180f, Vector3.one, mmats, false);
            Piece(mate.transform, $"{Gen}/{fbx}.fbx", $"{pre}_glow", Vector3.zero, 180f, Vector3.one, mmats, false);
            rig = mate.AddComponent<VisualRig>();
            rig.isArt = true;
            if (mateBody != null) rig.AddSignal(VisualIds.Body, mateBody.GetComponentsInChildren<Renderer>(true));
            Add($"mate.{role}", Save(mate, mate.name), Vector3.zero, ArtSet.Fit.Exact);
        }

        // 精英「破城者」：两条腿的重型攻城机甲（gen_props.py elite）。"eye" 信号 = 观察窗里的镜头（休眠暗橙 / 启动红 / 瘫痪青 / 冲撞前白）；
        // "vent" 信号 = 背后百叶后面的散热芯（暴露时发橙光 = "打这里"，位置和命中体一样）。平时两样都由 EliteAI 写，这里给的是休眠时的样子。
        // 装甲用集装箱那套旧漆贴图（一张盖 4 m，竖向是高度：锈在脚底一圈、锈水往下淌），压成深的军灰绿
        var eliteArmor = Lit("Elite_Armor", $"{Gen}/Textures/container_grey_diff_2k.jpg", $"{Gen}/Textures/container_nor_gl_2k.jpg",
            $"{Gen}/Textures/container_mask_2k.png", 4f, new Color(0.5f, 0.56f, 0.5f), 0.25f, 0.8f);
        var eliteFrame = Kit("Elite_Frame", "metal_plate_02", 1f, new Color(0.3f, 0.3f, 0.32f), 0.3f, 0.75f);
        var eliteEye = Emissive("Elite_Eye", new Color(0.02f, 0.01f, 0.01f), new Color(0.9f, 0.3f, 0.1f) * 0.4f);
        var eliteVent = Emissive("Elite_Vent", new Color(0.05f, 0.03f, 0.02f), Color.black);
        eliteVent.SetFloat("_Smoothness", 0.3f);
        var emats = new Dictionary<string, Material> { { "M_armor", eliteArmor }, { "M_frame", eliteFrame }, { "M_joint", gunMetal }, { "M_hazard", paints["Ochre"] },
            { "M_dark", polymer }, { "M_eye", eliteEye }, { "M_vent", eliteVent } };
        var elite = new GameObject("Enemy_Elite");
        Piece(elite.transform, $"{Gen}/elite.fbx", "elite_body", Vector3.zero, 180f, Vector3.one, emats, false);
        var eliteEyes = Piece(elite.transform, $"{Gen}/elite.fbx", "elite_eye", Vector3.zero, 180f, Vector3.one, emats, false);
        var eliteCore = Piece(elite.transform, $"{Gen}/elite.fbx", "elite_vent", Vector3.zero, 180f, Vector3.one, emats, false);
        rig = elite.AddComponent<VisualRig>();
        rig.isArt = true;
        if (eliteEyes != null) rig.AddSignal(VisualIds.Eye, eliteEyes.GetComponentsInChildren<Renderer>(true));
        if (eliteCore != null) rig.AddSignal(VisualIds.Vent, eliteCore.GetComponentsInChildren<Renderer>(true));
        Add("elite", Save(elite, elite.name), Vector3.zero, ArtSet.Fit.Exact);

        // 无人机：四旋翼。"eye" 信号 = 机腹的传感器球（俯冲前变红快闪）；"body" = 机身（打中闪白）
        var dmats = new Dictionary<string, Material> { { "M_gun_polymer", droneShell }, { "M_gun_metal", gunMetal }, { "M_lens", droneEye } };
        var drone = new GameObject("Enemy_Drone");
        var shell = Piece(drone.transform, $"{Gen}/drone.fbx", "drone_body", Vector3.zero, 180f, Vector3.one, dmats, false);
        var eye = Piece(drone.transform, $"{Gen}/drone.fbx", "drone_eye", Vector3.zero, 180f, Vector3.one, dmats, false);
        rig = drone.AddComponent<VisualRig>();
        rig.isArt = true;
        rig.AddSignal(VisualIds.Eye, eye.GetComponentsInChildren<Renderer>(true));
        rig.AddSignal(VisualIds.Body, shell.GetComponentsInChildren<Renderer>(true));
        Add("drone", Save(drone, drone.name), Vector3.zero, ArtSet.Fit.Exact);
    }

    // ------------------------------------------------------------------ 工具

    /// <summary>
    /// 从一个 fbx 里拿一块（child 为 null = 整个模型）放到 parent 下面。
    /// recenter = 把它挪到"底面中心在原点"（下载来的模型原点不一定在哪）；生成的件原点本来就对，传 false。
    /// 只留 LOD0（Poly Haven 有的模型自带 _LOD1.._LODn，Unity 这边用自动的 Mesh LOD）。mats = 按材质槽的名字换材质。
    /// </summary>
    static Transform Piece(Transform parent, string fbx, string child, Vector3 pos, float yaw, Vector3? scale = null,
        Dictionary<string, Material> mats = null, bool recenter = true)
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
        if (src == null) { notes.Add($"model missing: {fbx}"); return null; }
        Transform t = child == null ? src.transform : src.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == child);
        if (t == null) { notes.Add($"{Path.GetFileName(fbx)}: no child '{child}'"); return null; }

        var holder = new GameObject(child ?? src.name).transform;
        var copy = Object.Instantiate(t.gameObject);
        copy.name = t.name;
        copy.transform.SetParent(holder, false);
        if (child != null) copy.transform.localPosition = Vector3.zero; // 模型表里的各个件是摊开摆的：拿出来就归到原点
        var lod = new Regex(@"_LOD[1-9]\d*$");
        foreach (var x in copy.GetComponentsInChildren<Transform>(true).Where(x => x != null && x != copy.transform).ToArray())
        {
            if (x == null) continue;
            var mf = x.GetComponent<MeshFilter>();
            bool empty = mf != null && (mf.sharedMesh == null || mf.sharedMesh.vertexCount == 0);
            if (lod.IsMatch(x.name) || empty) Object.DestroyImmediate(x.gameObject);
        }
        foreach (var c in copy.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);

        if (recenter)
        {
            var rs = copy.GetComponentsInChildren<Renderer>(true);
            if (rs.Length > 0)
            {
                var b = rs[0].bounds;
                foreach (var r in rs) b.Encapsulate(r.bounds);
                copy.transform.position -= new Vector3(b.center.x, b.min.y, b.center.z);
            }
        }
        if (mats != null)
            foreach (var r in copy.GetComponentsInChildren<Renderer>(true))
            {
                var shared = r.sharedMaterials;
                for (int i = 0; i < shared.Length; i++)
                    if (shared[i] != null && mats.TryGetValue(shared[i].name, out var m) && m != null) shared[i] = m;
                r.sharedMaterials = shared;
            }

        holder.SetParent(parent, false);
        holder.localPosition = pos;
        holder.localRotation = Quaternion.Euler(0f, yaw, 0f);
        holder.localScale = scale ?? Vector3.one;
        return holder;
    }

    static GameObject Save(GameObject root, string name)
    {
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{Prefabs}/{name}.prefab");
        Object.DestroyImmediate(root);
        prefabCount++;
        return prefab;
    }

    static void Add(string key, GameObject prefab, Vector3 nominal, ArtSet.Fit fit)
    {
        if (prefab == null) { notes.Add($"{key}: prefab not saved"); return; }
        entries.Add(new ArtSet.Entry { key = key, prefab = prefab, nominalSize = nominal, fit = fit });
    }
}
