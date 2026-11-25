using System.Collections.Generic;
using System.Linq;
#if UNITY_EDITOR
using Unity.AI.Navigation;
using UnityEditor;
#endif
using UnityEngine;
using FPSGan.Gameplay;

namespace FPSGan.Core
{
    /// <summary>
    /// 读 LevelConfig（布局）和 CombatConfig（数值），生成功能性场景（铁律 1：布局数据化）。
    ///
    /// 生成顺序很重要：先造静态几何（地面、掩体、relay、补给箱）→ 烘焙 NavMesh → 再放会动的东西
    /// （油桶、玩家、队友、狗）。这样 NavMesh 上不会留下角色形状的洞，角色也能直接落在烘好的 NavMesh 上。
    ///
    /// 美术构图由用户在编辑器里手摆，不归这里管。生成物统一挂在 "Generated" 根下，重建时先删整棵子树。
    /// </summary>
    [RequireComponent(typeof(GameState))]
    public class SceneBuilder : MonoBehaviour
    {
        [SerializeField] LevelConfig config;
        [SerializeField] CombatConfig combat;
        [Tooltip("画面基线（AssetRefs.LookProfilePath）。为空时不生成 Volume，画面用 HDRP 工程默认值")]
        [SerializeField] UnityEngine.Rendering.VolumeProfile look;

        const string RootName = "Generated";

        public LevelConfig Config => config;
        public CombatConfig Combat => combat;

        /// <summary>代码里注入配置（脚手架生成 / 重建时用，别反射改序列化字段）。</summary>
        public void SetConfig(LevelConfig value) => config = value;
        public void SetCombatConfig(CombatConfig value) => combat = value;
        public void SetLook(UnityEngine.Rendering.VolumeProfile value) => look = value;
        public void SetArt(ArtSet value) => art = value;

        [Tooltip("美术替换表（AssetRefs.ArtSetPath）。为空、或者表里没配的东西，就是灰盒")]
        [SerializeField] ArtSet art;

#if UNITY_EDITOR
        static readonly Color RelayColor = new Color(1f, 0.55f, 0.1f);

        Light moonlight;

        [ContextMenu("Rebuild Level")]
        public void RebuildLevel() => Build(createNavMesh: true);

        public void Build(bool createNavMesh)
        {
            if (config == null)
            {
                Debug.LogError("[SceneBuilder] 没有指定 LevelConfig。");
                return;
            }
            if (combat == null)
                Debug.LogWarning("[SceneBuilder] 没有指定 CombatConfig，角色会用代码里的默认数值。");

            var old = transform.Find(RootName);
            if (old != null) DestroyImmediate(old.gameObject);
            var root = new GameObject(RootName).transform;
            root.SetParent(transform, false);

            // 1. 静态几何
            BuildGround(root);
            BuildObstacles(root);
            BuildRelays(root);
            BuildSupplyCrates(root);
            BuildPickups(root);
            BuildMoonlight(root);
            BuildLights(root);
            BuildLook(root);
            BuildMarkers(root);

            if (GetComponent<GameState>() == null) gameObject.AddComponent<GameState>();

            // 2. NavMesh：只看物理碰撞体（占位标记没有碰撞体，不会在 NavMesh 上挖洞）
            if (createNavMesh)
            {
                var surface = root.gameObject.AddComponent<NavMeshSurface>();
                surface.collectObjects = CollectObjects.Children;
                surface.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders;
                Physics.SyncTransforms();
                surface.BuildNavMesh();
                SaveNavMeshAsset(surface);
            }
            BuildDressing(root); // 烘完 NavMesh 再放：装饰不带碰撞，本来也不影响，但顺序上让它明摆着和导航无关

            // 3. 会动的东西
            BuildBarrels(root);
            BuildPlayer(root);
            BuildSquad(root);
            BuildExfil(root);
            BuildDogs(root);
            BuildDrones(root);
            BuildGunners(root);
            BuildDirector(root);

            Debug.Log($"[SceneBuilder] built: relays={config.relays.Length} obstacles={config.obstacles.Length} " +
                      $"patrols={config.patrolRoutes.Length} dronePatrols={config.dronePatrols.Length} gunnerPatrols={config.gunnerPatrols.Length} elites={config.elitePosts.Length} spawnPoints={config.enemySpawnPoints.Length} lights={config.lights.Length}");
        }

        /// <summary>
        /// 把刚烘好的 NavMeshData 存成单独的资产（AssetRefs.NavMeshDataPath）。不存的话它会嵌进场景文件，
        /// 而 NavMeshData 只能按二进制序列化——整个场景文件跟着变成二进制。Play Mode 里不存（那时烘的是临时数据）。
        /// </summary>
        static void SaveNavMeshAsset(NavMeshSurface surface)
        {
            var data = surface.navMeshData;
            if (data == null || Application.isPlaying) return;
            string path = AssetRefs.NavMeshDataPath;
            int slash = path.LastIndexOf('/');
            string dir = path.Substring(0, slash);              // Assets/Scenes/Bootstrap
            if (!AssetDatabase.IsValidFolder(dir))
            {
                int parentSlash = dir.LastIndexOf('/');
                AssetDatabase.CreateFolder(dir.Substring(0, parentSlash), dir.Substring(parentSlash + 1));
            }
            data.name = System.IO.Path.GetFileNameWithoutExtension(path);
            AssetDatabase.CreateAsset(data, path); // 已经有的话整个覆盖
            EditorUtility.SetDirty(surface);
        }

        // ---------- 静态几何 ----------

        void BuildGround(Transform root)
        {
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.SetParent(root, false);
            ground.transform.localScale = new Vector3(config.groundSize.x / 10f, 1f, config.groundSize.y / 10f);
            ground.isStatic = true;
            ground.GetComponent<MeshRenderer>().sharedMaterial = Mat(new Color(0.2f, 0.21f, 0.23f), 0f, 0.1f);

            // 地面的美术（ArtSet 的 "ground"）：整张地面的外观，原点在地图中心。灰盒的平板只留下碰撞
            var groundArt = art != null ? art.Find("ground") : null;
            if (groundArt != null)
            {
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(groundArt.prefab, root);
                inst.name = "GroundArt";
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
                if (!groundArt.keepGreybox) ground.GetComponent<MeshRenderer>().enabled = false;
            }

            // 边界墙：防止走出地面掉下去
            Vector2 half = config.groundSize * 0.5f;
            var bounds = new GameObject("Bounds").transform;
            bounds.SetParent(root, false);
            var wallColor = new Color(0.16f, 0.17f, 0.19f);
            // 边界墙也能换外观：ArtSet 里的 obstacle.Wall:Boundary_*（一段一段沿边排）
            var sides = new (string name, Vector3 center, Vector3 size)[]
            {
                ("North", new Vector3(0f, 2f, half.y), new Vector3(config.groundSize.x, 4f, 1f)),
                ("South", new Vector3(0f, 2f, -half.y), new Vector3(config.groundSize.x, 4f, 1f)),
                ("East", new Vector3(half.x, 2f, 0f), new Vector3(1f, 4f, config.groundSize.y)),
                ("West", new Vector3(-half.x, 2f, 0f), new Vector3(1f, 4f, config.groundSize.y)),
            };
            for (int i = 0; i < sides.Length; i++)
            {
                var wall = Box(bounds, sides[i].name, sides[i].center, sides[i].size, 0f, wallColor);
                ApplyObstacleArt(wall, new LevelConfig.ObstacleDef { kind = LevelConfig.ObstacleKind.Wall, label = "Boundary_" + sides[i].name, size = sides[i].size }, i);
            }
        }

        void BuildObstacles(Transform root)
        {
            var obstaclesRoot = new GameObject("Obstacles").transform;
            obstaclesRoot.SetParent(root, false);

            Color[] containerColors =
            {
                new Color(0.42f, 0.2f, 0.15f), new Color(0.18f, 0.28f, 0.38f), new Color(0.22f, 0.33f, 0.24f),
            };

            for (int i = 0; i < config.obstacles.Length; i++)
            {
                var o = config.obstacles[i];
                Color c;
                switch (o.kind)
                {
                    case LevelConfig.ObstacleKind.Container: c = containerColors[i % containerColors.Length]; break;
                    case LevelConfig.ObstacleKind.Wall: c = new Color(0.36f, 0.36f, 0.38f); break;
                    case LevelConfig.ObstacleKind.LowCover: c = new Color(0.5f, 0.5f, 0.47f); break;
                    case LevelConfig.ObstacleKind.Building: c = new Color(0.27f, 0.31f, 0.35f); break; // 设备 / 小屋：偏蓝的深灰，和墙分得开
                    case LevelConfig.ObstacleKind.Roof: c = new Color(0.3f, 0.2f, 0.16f); break;       // 屋顶：锈红
                    case LevelConfig.ObstacleKind.Platform:
                    case LevelConfig.ObstacleKind.Ramp: c = new Color(0.33f, 0.3f, 0.25f); break;      // 高台 / 坡道：夯土色，和地面、墙都分得开
                    case LevelConfig.ObstacleKind.Rock: c = new Color(0.25f, 0.24f, 0.22f); break;     // 岩石：深灰褐
                    default: c = new Color(0.45f, 0.34f, 0.2f); break;
                }

                string label = string.IsNullOrEmpty(o.label) ? i.ToString() : o.label;
                string name = $"{o.kind}_{label}";

                // 地形（v0.9.4）：高台和坡道的顶面能走，所以不标"不可行走"——它们是全图唯一会烘出离地 NavMesh 的东西
                if (o.kind == LevelConfig.ObstacleKind.Platform)
                {
                    ApplyObstacleArt(Box(obstaclesRoot, name, o.position + Vector3.up * (o.size.y * 0.5f), o.size, o.yaw, c), o, i);
                    continue;
                }
                if (o.kind == LevelConfig.ObstacleKind.Ramp)
                {
                    // 坡道是一块斜放的厚板：外观按这块板自己的尺寸（宽 × 厚 × 斜长）来配
                    var ramp = BuildRamp(obstaclesRoot, name, o, c);
                    ApplyObstacleArt(ramp, new LevelConfig.ObstacleDef { kind = o.kind, label = o.label, size = ramp.GetComponent<BoxCollider>().size }, i);
                    continue;
                }

                var go = Box(obstaclesRoot, name, o.position + Vector3.up * (o.size.y * 0.5f), o.size, o.yaw, c);
                if (o.kind == LevelConfig.ObstacleKind.Rock) TiltRock(go, o, i);
                ApplyObstacleArt(go, o, i);

                // 整个盒子标成"不可行走"：否则集装箱顶上会烘出一块孤立的 NavMesh
                var mod = go.AddComponent<NavMeshModifier>();
                mod.overrideArea = true;
                mod.area = 1;
            }
        }

        /// <summary>
        /// 坡道：一块斜放的厚板，顶面从低端的地面升到高端的 size.y。size = (宽, 升高, 水平长度)；yaw 0 时朝 +z 往上走。
        /// 板子厚到底面全在地面以下，所以从侧面看是一个实心的楔子；高端多出来的那一截埋在紧挨着的高台里。
        /// </summary>
        static GameObject BuildRamp(Transform parent, string name, LevelConfig.ObstacleDef o, Color color)
        {
            float rise = Mathf.Max(0.1f, o.size.y), run = Mathf.Max(0.5f, o.size.z);
            float theta = Mathf.Atan2(rise, run);
            float thickness = rise / Mathf.Cos(theta) + 0.2f;
            var yaw = Quaternion.Euler(0f, o.yaw, 0f);
            // 顶面的中点在（占地中心，升高的一半）；盒子的中心从那里沿顶面的法线往下退半个厚度
            Vector3 local = new Vector3(0f, rise * 0.5f - Mathf.Cos(theta) * thickness * 0.5f, Mathf.Sin(theta) * thickness * 0.5f);
            return Solid(parent, name, new Vector3(o.position.x, o.position.y, o.position.z) + yaw * local,
                yaw * Quaternion.Euler(-theta * Mathf.Rad2Deg, 0f, 0f),
                new Vector3(o.size.x, thickness, Mathf.Sqrt(rise * rise + run * run)), color);
        }

        /// <summary>
        /// 岩石：把盒子歪一点、往地里沉一点，看着不像人造的。歪多少由序号定（重建场景不会变样）。
        /// 最多歪 9°，而且沉下去之后最矮的那条顶边仍然高于玩家跳得上去的高度——数据里岩石的高度别低于 1.8 m。
        /// </summary>
        static void TiltRock(GameObject go, LevelConfig.ObstacleDef o, int index)
        {
            float tx = ((index * 37) % 19 - 9), tz = ((index * 53) % 19 - 9);
            float sink = 0.5f * Mathf.Max(o.size.x, o.size.z) * Mathf.Sin(9f * Mathf.Deg2Rad);
            go.transform.position += Vector3.down * sink;
            go.transform.rotation = Quaternion.Euler(tx, o.yaw, tz);
        }

        void BuildRelays(Transform root)
        {
            var relaysRoot = new GameObject("Relays").transform;
            relaysRoot.SetParent(root, false);

            foreach (var r in config.relays)
            {
                var go = new GameObject("Relay_" + r.id);
                go.transform.SetParent(relaysRoot, false);
                go.transform.position = r.position + Vector3.up * 0.5f;

                // 视觉：底座 + 塔身 + 顶部灯（灯的亮度和颜色由 RelayObjective 按状态驱动）
                var baseCyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                baseCyl.name = "Base";
                baseCyl.transform.SetParent(go.transform, false);
                baseCyl.transform.localPosition = new Vector3(0f, -0.5f, 0f);
                baseCyl.transform.localScale = new Vector3(1.2f, 0.25f, 1.2f);
                baseCyl.GetComponent<MeshRenderer>().sharedMaterial = Mat(new Color(0.25f, 0.25f, 0.28f), 0f);

                var tower = GameObject.CreatePrimitive(PrimitiveType.Cube);
                tower.name = "Tower";
                tower.transform.SetParent(go.transform, false);
                tower.transform.localPosition = new Vector3(0f, 1.2f, 0f);
                tower.transform.localScale = new Vector3(0.55f, 2.2f, 0.55f);
                tower.GetComponent<MeshRenderer>().sharedMaterial = Mat(new Color(0.45f, 0.45f, 0.5f), 0f);

                var lamp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                lamp.name = "Lamp";
                lamp.transform.SetParent(go.transform, false);
                lamp.transform.localPosition = new Vector3(0f, 2.45f, 0f);
                lamp.transform.localScale = Vector3.one * 0.4f;
                DestroyImmediate(lamp.GetComponent<Collider>());
                lamp.GetComponent<MeshRenderer>().sharedMaterial = Mat(RelayColor, 1.2f);

                // 光柱：能切的 relay 上方一道细光，隔着半张图就认得出来。锁着（A 没切时的 B、C）和切断之后不亮——由 RelayObjective 开关
                var beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                beam.name = "Beam";
                beam.transform.SetParent(go.transform, false);
                beam.transform.localPosition = new Vector3(0f, 2.7f + 13f, 0f);
                beam.transform.localScale = new Vector3(0.14f, 13f, 0.14f);
                DestroyImmediate(beam.GetComponent<Collider>());
                var beamRenderer = beam.GetComponent<MeshRenderer>();
                beamRenderer.sharedMaterial = Mat(RelayColor, 0.24f); // 原来是 0.5：太亮，被冲成了白色，看不出是橙色
                beamRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                // 外观接口：顶灯和光柱是信号灯。底座和塔身带碰撞（挡人、在 NavMesh 上挖洞），所以留在根下面；美术挂在 Visual 下，原点在地面
                var rig = go.AddComponent<VisualRig>();
                rig.AddSignal(VisualIds.Lamp, lamp.GetComponent<Renderer>());
                rig.AddSignal(VisualIds.Beam, beamRenderer);
                rig.CreateArtRoot(new Vector3(0f, -0.5f, 0f));
                // 光柱不算灰盒：它是玩法的路标，换了美术也照样由这根圆柱来显示（美术只需要提供顶灯）
                rig.greybox = new Renderer[] { baseCyl.GetComponent<Renderer>(), tower.GetComponent<Renderer>(), lamp.GetComponent<Renderer>() };
                ApplyArt(rig, "relay");

                var relay = go.AddComponent<Objectives.RelayObjective>();
                relay.config = combat;
                relay.relayId = r.id;
                relay.fixedFirst = r.fixedFirst;
            }
        }

        /// <summary>补给箱（SPEC §5.6）：箱体 + 发绿光的盖子灯。</summary>
        void BuildSupplyCrates(Transform root)
        {
            var cratesRoot = new GameObject("Supplies").transform;
            cratesRoot.SetParent(root, false);

            foreach (var p in config.supplyPoints)
            {
                var go = Box(cratesRoot, "Supply_" + p.label, p.position + Vector3.up * 0.35f,
                    new Vector3(1.2f, 0.7f, 0.8f), 0f, new Color(0.16f, 0.3f, 0.18f));
                go.isStatic = false;
                // 和障碍物一样标成"不可行走"：不然箱顶会烘出一小块孤立的 NavMesh，"离这个箱子最近的 NavMesh 点"就成了箱顶
                // （v0.9.4 的 CheckLayout 把离地的 NavMesh 查严了才发现；这块孤岛从 M1 起就在）
                var mod = go.AddComponent<NavMeshModifier>();
                mod.overrideArea = true;
                mod.area = 1;

                var lid = GameObject.CreatePrimitive(PrimitiveType.Cube);
                lid.name = "Lid";
                lid.transform.SetParent(go.transform, false);
                // 根不缩放了（v0.9.5），所以这里直接是米：原来是在被缩放成 (1.2, 0.7, 0.8) 的箱子里写的 (0, 0.55, 0) / (0.8, 0.1, 0.7)
                lid.transform.localPosition = new Vector3(0f, 0.385f, 0f);
                lid.transform.localScale = new Vector3(0.96f, 0.07f, 0.56f);
                DestroyImmediate(lid.GetComponent<Collider>());
                lid.GetComponent<MeshRenderer>().sharedMaterial = Mat(new Color(0.3f, 1f, 0.4f), 0.8f);
                var greyBox = go.transform.Find(GreyboxName);
                ApplyPropArt(go, "supply", 0.35f, greyBox != null ? greyBox.GetComponent<Renderer>() : null, lid.GetComponent<Renderer>());

                go.AddComponent<SupplyCrate>();
            }
        }

        /// <summary>EMP 拾取点：一个发蓝光的小台子，走过去自动拾取。没有碰撞体，不挡路。</summary>
        void BuildPickups(Transform root)
        {
            var pickupsRoot = new GameObject("Pickups").transform;
            pickupsRoot.SetParent(root, false);

            foreach (var p in config.empPickups)
            {
                var go = new GameObject("EmpPickup_" + p.label);
                go.transform.SetParent(pickupsRoot, false);
                go.transform.position = p.position;

                var stand = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                stand.name = "Stand";
                stand.transform.SetParent(go.transform, false);
                stand.transform.localPosition = new Vector3(0f, 0.4f, 0f);
                stand.transform.localScale = new Vector3(0.5f, 0.4f, 0.5f);
                DestroyImmediate(stand.GetComponent<Collider>());
                stand.GetComponent<MeshRenderer>().sharedMaterial = Mat(new Color(0.2f, 0.22f, 0.26f), 0f);

                var orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                orb.name = "Orb";
                orb.transform.SetParent(go.transform, false);
                orb.transform.localPosition = new Vector3(0f, 1.05f, 0f);
                orb.transform.localScale = Vector3.one * 0.35f;
                DestroyImmediate(orb.GetComponent<Collider>());
                orb.GetComponent<MeshRenderer>().sharedMaterial = Mat(new Color(0.2f, 0.7f, 1f), 1.5f);

                go.AddComponent<EmpPickup>();
            }
        }

        /// <summary>
        /// 画面基线：一个全局 Volume，引用 LookProfile.asset（固定曝光、ACES、Bloom、暗角、调色、距离雾、阴影距离）。
        /// 数值在那份资产里，由 AgentScripts/Look.cs 生成，可以在 Inspector 里手调；这里只负责把它挂进场景。
        /// </summary>
        void BuildLook(Transform root)
        {
            if (look == null)
            {
                Debug.LogWarning("[SceneBuilder] 没有 LookProfile：不生成 Volume，画面用 HDRP 工程默认值。先跑 AgentScripts/Look.cs 的 Look.Apply。");
                return;
            }
            var go = new GameObject("Look");
            go.transform.SetParent(root, false);
            var volume = go.AddComponent<UnityEngine.Rendering.Volume>();
            volume.isGlobal = true;
            volume.priority = 10f;
            volume.sharedProfile = look;
        }

        /// <summary>
        /// 代码基线：冷色月光方向光。最终光照由用户手调。
        /// 强度配的是 LookProfile 里的固定曝光（倍率 ≈ 1，见 AgentScripts/Look.cs）：在这个曝光下，反照率 0.2 的地面被 1 lux 照到，
        /// 画面亮度只有约 0.065——v0.10 的月光 8 lux + 补光 3.2 lux 等于把整个夜景抬到了白天的亮度（用户说的"灯光太亮了"）。
        /// 现在月光 0.9 lux、没有补光：暗部靠天空的环境光（LookProfile 里的 HDRI 天空）和雾托着，亮的地方交给一盏一盏的灯。
        /// </summary>
        void BuildMoonlight(Transform root)
        {
            var sunGo = new GameObject("Moonlight_Baseline");
            sunGo.transform.SetParent(root, false);
            sunGo.transform.rotation = Quaternion.Euler(42f, -30f, 0f);
            // 只有月光和点了名的几盏灯投影（阴影距离和级数在 LookProfile 里）。颜色偏青、低饱和——不是宝蓝
            moonlight = HdLight.Add(sunGo, LightType.Directional, MoonLux, new Color(0.72f, 0.82f, 0.92f), shadows: LightShadows.Soft);
        }

        const float MoonLux = 0.9f;
        /// <summary>灯头的自发光亮度（nit，乘在灯的颜色上）：亮到会泛光、看得出是光源，又不至于糊成一团。</summary>
        const float LampNits = 14f;

        /// <summary>
        /// 场景里的灯（LevelConfig.lights）。fixture = None 的是老做法：一盏悬空的点光。
        /// 有灯具的：在 position 放灯具（ArtSet 的 light.种类；没配就用灰盒灯杆——光要有来处），灯挂在灯具的 "lamp" 挂点上，是一盏聚光灯；
        /// 灯头的 renderer（"lamp" 信号）换成按这盏灯的颜色发光的材质，断电时和灯一起灭。
        /// 玩法不看这些灯：敌人"看不看得见"只认手电和撤离信标的光圈（SquadLight）。
        /// </summary>
        void BuildLights(Transform root)
        {
            var lightsRoot = new GameObject("Lights").transform;
            lightsRoot.SetParent(root, false);
            var powered = new List<Light>();
            var heads = new List<Renderer>();

            foreach (var def in config.lights)
            {
                var go = new GameObject("Light_" + def.label);
                go.transform.SetParent(lightsRoot, false);

                if (def.fixture == LevelConfig.LightFixture.None)
                {
                    // 室外的灯挂在 4 m 高的"灯杆"上；height > 0 的是屋里的灯，挂在屋顶下面
                    go.transform.position = def.position + Vector3.up * (def.height > 0f ? def.height : 4f);
                    var bare = HdLight.Add(go, LightType.Point, def.intensity, def.color, def.range); // 核显：点光不投影
                    if (def.blackoutable) powered.Add(bare);
                    continue;
                }

                go.transform.position = new Vector3(def.position.x, 0f, def.position.z);
                go.transform.rotation = Quaternion.Euler(0f, def.yaw, 0f);
                var rig = BuildFixture(go.transform, def);

                var lampGo = new GameObject("Lamp");
                var socket = rig.Find(VisualIds.Lamp);
                lampGo.transform.SetParent(go.transform, false);
                lampGo.transform.SetPositionAndRotation(socket.position, socket.rotation);
                bool beacon = def.fixture == LevelConfig.LightFixture.Beacon;
                var light = HdLight.Add(lampGo, beacon ? LightType.Point : LightType.Spot, def.intensity, def.color, def.range,
                    def.shadows ? LightShadows.Soft : LightShadows.None);
                if (!beacon)
                {
                    light.spotAngle = FixtureAngle(def.fixture);
                    light.innerSpotAngle = light.spotAngle * 0.55f;
                }
                if (def.shadows)
                {
                    // 缓存阴影：静态物体的影子只在灯亮起来的时候算一次；会动的东西（敌人、队友）每帧另外画进去
                    var hd = lampGo.GetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
                    hd.shadowUpdateMode = UnityEngine.Rendering.HighDefinition.ShadowUpdateMode.OnEnable;
                    hd.alwaysDrawDynamicShadows = true;
                    hd.SetShadowResolution(def.fixture == LevelConfig.LightFixture.Pole ? 1024 : 512);
                }
                if (def.blackoutable) powered.Add(light);

                int lamp = rig.Index(VisualIds.Lamp);
                foreach (var r in rig.signals[lamp].renderers)
                {
                    if (r == null) continue;
                    r.sharedMaterial = LampMaterial(r.sharedMaterial, def.color);
                    if (def.blackoutable) heads.Add(r);
                }
            }

            var blackout = lightsRoot.gameObject.AddComponent<BlackoutController>();
            blackout.blackoutLights = powered.ToArray();
            blackout.lampHeads = heads.ToArray();
            blackout.moonlight = moonlight;
        }

        static float FixtureHeight(LevelConfig.LightDef def)
        {
            if (def.height > 0f) return def.height;
            switch (def.fixture)
            {
                case LevelConfig.LightFixture.Pole: return 6f;
                case LevelConfig.LightFixture.Wall: return 2.8f;
                case LevelConfig.LightFixture.Ceiling: return 3f;
                case LevelConfig.LightFixture.Flood: return 1.7f;
                default: return 2.6f;
            }
        }

        /// <summary>聚光灯的张角（度）。灯杆和吊灯要照出一大圈；壁灯和泛光灯窄一些。</summary>
        static float FixtureAngle(LevelConfig.LightFixture f)
        {
            switch (f)
            {
                case LevelConfig.LightFixture.Pole: return 125f;
                case LevelConfig.LightFixture.Ceiling: return 135f;
                case LevelConfig.LightFixture.Flood: return 95f;
                default: return 115f;
            }
        }

        /// <summary>
        /// 灯具：ArtSet 里配了 light.种类 就用它（prefab 根上要有 VisualRig：一个 "lamp" 挂点 = 灯的位置和朝向，一个 "lamp" 信号 = 灯头的 renderer），
        /// 没配、或者配的缺这两样，就搭一个灰盒的。返回的 rig 一定有 lamp 挂点和 lamp 信号。
        /// </summary>
        VisualRig BuildFixture(Transform parent, LevelConfig.LightDef def)
        {
            var entry = art != null ? art.Find("light." + def.fixture) : null;
            if (entry != null)
            {
                var artRig = entry.prefab.GetComponent<VisualRig>();
                if (artRig != null && artRig.Find(VisualIds.Lamp) != null && artRig.Index(VisualIds.Lamp) >= 0)
                {
                    var inst = (GameObject)PrefabUtility.InstantiatePrefab(entry.prefab, parent);
                    inst.transform.localPosition = Vector3.zero;
                    inst.transform.localRotation = Quaternion.identity;
                    return inst.GetComponent<VisualRig>();
                }
                Debug.LogWarning($"[SceneBuilder] ArtSet 'light.{def.fixture}': {entry.prefab.name} 的根上要有 VisualRig，带 lamp 挂点和 lamp 信号；这盏灯先用灰盒灯具");
            }

            // 灰盒灯具：杆子（或者墙上的支架）+ 一块发光的灯头。+Z = 照过去的方向
            float h = FixtureHeight(def);
            var fixture = new GameObject("Fixture");
            fixture.transform.SetParent(parent, false);
            var rig = fixture.AddComponent<VisualRig>();
            var metal = Mat(new Color(0.12f, 0.12f, 0.13f), 0f, 0.4f);
            Vector3 headPos;
            float pitch;
            switch (def.fixture)
            {
                case LevelConfig.LightFixture.Pole:
                    BodyPart(fixture.transform, PrimitiveType.Cylinder, "Pole", new Vector3(0f, h * 0.5f, 0f), new Vector3(0.14f, h * 0.5f, 0.14f), metal, false);
                    BodyPart(fixture.transform, PrimitiveType.Cube, "Arm", new Vector3(0f, h - 0.05f, 0.6f), new Vector3(0.08f, 0.08f, 1.2f), metal, false);
                    headPos = new Vector3(0f, h - 0.15f, 1.2f); pitch = 78f;
                    break;
                case LevelConfig.LightFixture.Ceiling:
                    BodyPart(fixture.transform, PrimitiveType.Cube, "Rod", new Vector3(0f, h + 0.25f, 0f), new Vector3(0.04f, 0.5f, 0.04f), metal, false);
                    headPos = new Vector3(0f, h, 0f); pitch = 90f;
                    break;
                case LevelConfig.LightFixture.Flood:
                    BodyPart(fixture.transform, PrimitiveType.Cylinder, "Stand", new Vector3(0f, h * 0.5f, 0f), new Vector3(0.06f, h * 0.5f, 0.06f), metal, false);
                    headPos = new Vector3(0f, h, 0.1f); pitch = 12f;
                    break;
                default: // 壁灯 / 警示灯：从墙面伸出来一小截
                    BodyPart(fixture.transform, PrimitiveType.Cube, "Bracket", new Vector3(0f, h, 0.12f), new Vector3(0.08f, 0.08f, 0.24f), metal, false);
                    headPos = new Vector3(0f, h - 0.05f, 0.28f); pitch = 55f;
                    break;
            }
            var head = BodyPart(fixture.transform, PrimitiveType.Cube, "Head", headPos, new Vector3(0.34f, 0.12f, 0.24f), Mat(Color.white, 0f, 0.3f), false);
            var socket = new GameObject("LampSocket").transform;
            socket.SetParent(fixture.transform, false);
            socket.localPosition = headPos + Vector3.down * 0.1f;
            socket.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            rig.AddSocket(VisualIds.Lamp, socket);
            rig.AddSignal(VisualIds.Lamp, head.GetComponent<Renderer>());
            return rig;
        }

        readonly Dictionary<string, Material> lampMaterials = new Dictionary<string, Material>();

        /// <summary>灯头的材质：照着灯具原来的材质抄一份，按这盏灯的颜色发光。同一种灯具、同一个颜色共用一份。</summary>
        Material LampMaterial(Material source, Color color)
        {
            string key = $"{(source != null ? source.GetInstanceID() : 0)}|{color}";
            if (lampMaterials.TryGetValue(key, out var mat) && mat != null) return mat;
            mat = source != null ? new Material(source) : new Material(Shader.Find("HDRP/Lit"));
            mat.name = "Lamp_" + ColorUtility.ToHtmlStringRGB(color);
            mat.SetColor("_EmissiveColor", color * LampNits);
            mat.SetFloat("_UseEmissiveIntensity", 0f);
            UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(mat);
            lampMaterials[key] = mat;
            return mat;
        }

        /// <summary>还没有实装玩法的任务点先放占位方块；刷怪点、巡逻路线只画 Gizmo，不在游戏里显示。</summary>
        void BuildMarkers(Transform root)
        {
            var markers = new GameObject("Markers").transform;
            markers.SetParent(root, false);
            var beacon = Marker(markers, "ExfilBeacon", config.exfilBeacon, Color.white, 1f);
            // 信标的光圈：断电后站在圈里的人，敌人照常看得见（SPEC §7.4）
            beacon.AddComponent<LightZone>().radius = config.beaconLightRadius;
            Marker(markers, "LandingPad", config.landingPad, Color.white, 1f);
            foreach (var p in config.defenseEntrances)
                Marker(markers, "Entrance_" + p.label, p.position, new Color(0.3f, 0.6f, 1f), 0.6f);
        }

        // ---------- 会动的东西 ----------

        /// <summary>爆炸油桶（SPEC §8）。挂 NavMeshObstacle，寻路会绕开，炸掉后自动让出。</summary>
        void BuildBarrels(Transform root)
        {
            var barrelsRoot = new GameObject("Barrels").transform;
            barrelsRoot.SetParent(root, false);

            foreach (var p in config.barrelPoints)
            {
                // 逻辑根不缩放（v0.9.6，和角色、障碍物一样）：碰撞体在根上，直径 0.7 m、高 1.2 m——
                // 就是原来那个缩放成 (0.7, 0.6, 0.7) 的圆柱自带的胶囊碰撞体的实际大小
                var go = new GameObject("Barrel_" + p.label);
                go.transform.SetParent(barrelsRoot, false);
                go.transform.position = p.position + Vector3.up * 0.6f;
                var col = go.AddComponent<CapsuleCollider>();
                col.radius = 0.35f;
                col.height = 1.2f;
                var grey = BodyPart(go.transform, PrimitiveType.Cylinder, GreyboxName, Vector3.zero, new Vector3(0.7f, 0.6f, 0.7f),
                    Mat(new Color(0.8f, 0.22f, 0.08f), 0.15f), false);
                ApplyPropArt(go, "barrel", 0.6f, grey.GetComponent<Renderer>());

                var hp = go.AddComponent<Health>();
                hp.maxHP = 20f; // 步枪一发引爆
                go.AddComponent<ExplosiveBarrel>();

                var obstacle = go.AddComponent<UnityEngine.AI.NavMeshObstacle>();
                obstacle.shape = UnityEngine.AI.NavMeshObstacleShape.Capsule;
                obstacle.radius = 0.35f; // 原来写的是 0.5 / 2，被根的缩放乘过之后就是这两个数
                obstacle.height = 1.2f;
                obstacle.carving = true;
            }
        }

        /// <summary>第一人称玩家：CharacterController + 相机 + 枪模 + 步枪 / 猛击 / 治疗针。</summary>
        void BuildPlayer(Transform root)
        {
            var playerRoot = new GameObject("Player");
            playerRoot.transform.SetParent(root, false);
            playerRoot.transform.position = config.playerSpawn + Vector3.up * 0.1f;
            playerRoot.tag = "Player";

            var cc = playerRoot.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.35f;
            cc.center = new Vector3(0f, 0.9f, 0f);

            playerRoot.AddComponent<Health>();

            // 眼位（1.6 m）
            var eye = new GameObject("Eye").transform;
            eye.SetParent(playerRoot.transform, false);
            eye.localPosition = new Vector3(0f, 1.6f, 0f);

            var camGo = new GameObject("PlayerCamera");
            camGo.transform.SetParent(eye, false);
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f;
            cam.fieldOfView = 60f;
            camGo.AddComponent<AudioListener>();

            var motor = playerRoot.AddComponent<PlayerMotor>();
            motor.config = combat;
            motor.cameraPivot = eye;

            // 枪模占位：几个盒子。Weapon 在开镜 / 开火 / 换弹时移动它。
            // 所有零件离相机都要 ≥ 0.2 m：太近的话透视会把它放大到占掉半个屏幕
            var view = new GameObject("ViewModel").transform;
            view.SetParent(camGo.transform, false);
            view.localPosition = new Vector3(0.17f, -0.17f, 0.55f);
            var gunMetal = Mat(new Color(0.2f, 0.2f, 0.22f), 0f, 0.45f);
            ViewPart(view, "Body", new Vector3(0f, 0f, 0f), new Vector3(0.05f, 0.075f, 0.36f), gunMetal);
            ViewPart(view, "Barrel", new Vector3(0f, 0.01f, 0.27f), new Vector3(0.024f, 0.024f, 0.2f), gunMetal);
            // 准镜：一个方框。开镜时 Weapon 把枪模移到 viewAdsPosition，框的中心正好落在屏幕中心，
            // 透过框看到的就是瞄准点（红点由 HUD 画）
            const float sightY = 0.066f, sightZ = -0.06f;
            var sightMetal = Mat(new Color(0.3f, 0.3f, 0.33f), 0f, 0.3f);
            ViewPart(view, "SightMount", new Vector3(0f, 0.042f, sightZ), new Vector3(0.03f, 0.009f, 0.05f), sightMetal);
            ViewPart(view, "SightBottom", new Vector3(0f, sightY - 0.0205f, sightZ), new Vector3(0.049f, 0.003f, 0.01f), sightMetal);
            ViewPart(view, "SightTop", new Vector3(0f, sightY + 0.0205f, sightZ), new Vector3(0.049f, 0.003f, 0.01f), sightMetal);
            ViewPart(view, "SightLeft", new Vector3(-0.023f, sightY, sightZ), new Vector3(0.003f, 0.044f, 0.01f), sightMetal);
            ViewPart(view, "SightRight", new Vector3(0.023f, sightY, sightZ), new Vector3(0.003f, 0.044f, 0.01f), sightMetal);
            ViewPart(view, "Magazine", new Vector3(0f, -0.08f, 0.04f), new Vector3(0.036f, 0.11f, 0.06f), gunMetal);
            ViewPart(view, "Stock", new Vector3(0f, -0.015f, -0.23f), new Vector3(0.04f, 0.085f, 0.1f), gunMetal);

            var muzzle = new GameObject("Muzzle").transform;
            muzzle.SetParent(view, false);
            muzzle.localPosition = new Vector3(0f, 0.01f, 0.38f);

            // 外观接口：整把枪是一个信号灯（手里是强力武器时发微光），枪管和枪口是挂点。
            // 美术的枪 / 手挂在 ViewModel 下面的 Visual 里：原点 = 枪模的原点（开镜时 Weapon 移动的是 ViewModel 这一层）
            var viewRig = view.gameObject.AddComponent<VisualRig>();
            var viewParts = view.GetComponentsInChildren<Renderer>();
            viewRig.CreateArtRoot(Vector3.zero);
            viewRig.AddSignal(VisualIds.Body, viewParts);
            viewRig.AddSocket(VisualIds.Barrel, view.Find("Barrel"));
            viewRig.AddSocket(VisualIds.Muzzle, muzzle);
            viewRig.greybox = viewParts;
            ApplyArt(viewRig, "viewmodel");

            var weapon = playerRoot.AddComponent<Weapon>();
            weapon.config = combat;
            weapon.cam = cam;
            weapon.viewModel = view;
            // 开镜时枪模离相机 0.56 m（灰盒时是 0.42，v0.9.6 是 0.52）：换上美术的枪之后枪尾在 -0.30，0.42 时它离镜头只有 12 cm，
            // 透视把枪托放大到盖住下半个屏幕（试玩反馈"开镜视野完全被遮挡"）。和腰射一样守"零件离相机 ≥ 0.2 m"
            weapon.viewAdsPosition = new Vector3(0f, -sightY, 0.56f);
            weapon.muzzle = muzzle;

            playerRoot.AddComponent<MeleeSlam>().config = combat;
            playerRoot.AddComponent<StimPack>().config = combat;
            playerRoot.AddComponent<GrenadeThrower>().config = combat;
            playerRoot.AddComponent<BlinkThrower>().config = combat;
            playerRoot.AddComponent<Squad.CommandWheel>().config = combat;
            playerRoot.AddComponent<Downable>().config = combat;
            playerRoot.AddComponent<MateAid>().config = combat;
            // 手电挂在相机的左前方，和枪（在右边）隔开：枪模离相机只有 0.4–0.9 m，灯在它后面的话整把枪被照成一片纯白
            // （v0.9.1 之前灯在 (0.15, -0.12, 0.2)，正好在枪托后面）。现在腰射和开镜时枪都在光锥外面。
            // 往前 0.3、往左 0.25 都小于角色的碰撞半径 0.35：贴着墙时灯不会穿到墙里去
            var flashlight = playerRoot.AddComponent<Flashlight>();
            flashlight.config = combat;
            flashlight.beam = Torch(camGo.transform, new Vector3(-0.25f, -0.12f, 0.3f));

            // 身体胶囊占位（从外面截图时能看见玩家在哪；自己的相机在胶囊里面，看不到它）
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "BodyPlaceholder";
            body.transform.SetParent(playerRoot.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            body.transform.localScale = new Vector3(0.6f, 0.9f, 0.6f);
            DestroyImmediate(body.GetComponent<Collider>());
            body.GetComponent<MeshRenderer>().sharedMaterial = Mat(new Color(0.25f, 0.45f, 0.85f), 0f);
        }

        static void ViewPart(Transform parent, string name, Vector3 localPos, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = size;
            DestroyImmediate(go.GetComponent<Collider>());
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>撤离防守与登船的控制器（SPEC §4.2）：信标、着陆台、三个入口和各自外面的刷怪点都来自 LevelConfig。</summary>
        void BuildExfil(Transform root)
        {
            var go = new GameObject("Exfil");
            go.transform.SetParent(root, false);
            go.transform.position = config.exfilBeacon;
            var exfil = go.AddComponent<Objectives.ExfilController>();
            exfil.config = combat;
            exfil.beacon = config.exfilBeacon;
            exfil.landingPad = config.landingPad;
            exfil.entrances = config.defenseEntrances.Select(e => new Objectives.ExfilController.Entrance
            {
                label = e.label,
                position = e.position,
                spawnPoints = config.defenseSpawns.Where(s => s.label == e.label).Select(s => s.position).ToArray(),
            }).ToArray();
        }

        /// <summary>两名队友（突击位 + 支援位）和掩护位表。队友 = NavMeshAgent + 胶囊占位 + SquadMate。</summary>
        void BuildSquad(Transform root)
        {
            var squadRoot = new GameObject("Squad").transform;
            squadRoot.SetParent(root, false);
            squadRoot.gameObject.AddComponent<Squad.CoverPoints>().points = config.coverPoints.Select(p => p.position).ToArray();

            // 一左一右站在玩家身后：开局不挡视线，也不压在左下角的血条上
            BuildMate(squadRoot, "SquadMate_Assault", Squad.SquadMate.MateRole.Assault, new Vector3(-2.5f, 0f, -2f), new Color(0.35f, 0.7f, 0.45f));
            BuildMate(squadRoot, "SquadMate_Support", Squad.SquadMate.MateRole.Support, new Vector3(2.5f, 0f, -2.5f), new Color(0.85f, 0.72f, 0.3f));
        }

        void BuildMate(Transform squadRoot, string name, Squad.SquadMate.MateRole role, Vector3 offsetFromSpawn, Color color)
        {
            // 逻辑根不缩放：胶囊碰撞体（半径 0.325、高 1.8）在根上，根在腰的高度（离地 SquadMate.CenterHeight）；看得见的东西在 Visual 下面
            var go = new GameObject(name);
            go.transform.SetParent(squadRoot, false);
            Vector3 pos = OnNavMesh(config.playerSpawn + offsetFromSpawn);
            go.transform.position = pos + Vector3.up * Squad.SquadMate.CenterHeight;
            var col = go.AddComponent<CapsuleCollider>();
            col.radius = 0.325f;
            col.height = 1.8f;

            var rig = go.AddComponent<VisualRig>();
            var visual = rig.CreateArtRoot(new Vector3(0f, -Squad.SquadMate.CenterHeight, 0f));
            var body = BodyPart(visual, PrimitiveType.Capsule, "Body", new Vector3(0f, Squad.SquadMate.CenterHeight, 0f), new Vector3(0.65f, 0.9f, 0.65f), Mat(color, 0.1f), false);
            rig.AddSignal(VisualIds.Body, body.GetComponent<Renderer>()); // 打中闪白
            rig.MarkGreybox();
            ApplyArt(rig, role == Squad.SquadMate.MateRole.Support ? "mate.support" : "mate.assault");

            go.AddComponent<UnityEngine.AI.NavMeshAgent>();
            go.AddComponent<Health>();
            var mate = go.AddComponent<Squad.SquadMate>();
            mate.config = combat;
            mate.role = role;
            go.AddComponent<Downable>().config = combat;
            // 枪口前面一点（士兵模型的枪口在右 0.10、离地 1.37、前 0.85；根在离地 CenterHeight 的地方）。
            // 原来在胸口前 0.39：换上士兵模型之后那里是左小臂和护木，灯贴着它们会把枪照成一片纯白（和玩家的手电避开枪模是一个道理）
            mate.beam = Torch(go.transform, new Vector3(0.06f, 0.556f, 0.88f));
        }

        /// <summary>
        /// 手电：一盏聚光灯，默认关着。角度只是代码基线，最终效果由用户手调。
        /// 亮度在 CombatConfig.player.flashlightIntensity（坎德拉），Flashlight / SquadMate 运行时每帧写进灯里，这里写的只是初始值。核显：不投影。
        /// </summary>
        Light Torch(Transform parent, Vector3 localPos)
        {
            var go = new GameObject("Flashlight");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            float intensity = combat != null ? combat.player.flashlightIntensity : PlayerTuning.Default.flashlightIntensity;
            var light = HdLight.Add(go, LightType.Spot, intensity, new Color(1f, 0.96f, 0.88f), 32f);
            // 56° / 30°（原来是 62° / 38°）：边缘收得软一点；开镜时枪移到屏幕中间，光锥再宽就会扫到枪管
            light.spotAngle = 56f;
            light.innerSpotAngle = 30f;
            light.enabled = false;
            return light;
        }

        /// <summary>巡逻狗：一条巡逻路线一只，出生在路线的第一个点、面朝第二个点。</summary>
        void BuildDogs(Transform root)
        {
            var dogsRoot = new GameObject("Dogs").transform;
            dogsRoot.SetParent(root, false);

            var routes = config.patrolRoutes;
            for (int i = 0; i < routes.Length; i++)
            {
                var waypoints = routes[i].waypoints;
                if (waypoints == null || waypoints.Length == 0) continue;

                var dog = CreateDog(dogsRoot, OnNavMesh(waypoints[0]), $"Dog_{i}");
                var ai = dog.GetComponent<AI.DogAI>();
                ai.groupSize = routes.Length;
                ai.groupIndex = i;
                ai.patrolWaypoints = waypoints;

                if (waypoints.Length > 1)
                {
                    Vector3 facing = waypoints[1] - waypoints[0];
                    facing.y = 0f;
                    if (facing.sqrMagnitude > 0.001f) dog.transform.rotation = Quaternion.LookRotation(facing);
                }
            }
        }

        /// <summary>悬停巡逻的无人机：一条路线一架，出生在路线第一个点的上空、面朝第二个点。</summary>
        void BuildDrones(Transform root)
        {
            var dronesRoot = new GameObject("Drones").transform;
            dronesRoot.SetParent(root, false);
            float height = combat != null ? combat.drone.patrolHeight : DroneTuning.Default.patrolHeight;

            var routes = config.dronePatrols;
            for (int i = 0; i < routes.Length; i++)
            {
                var waypoints = routes[i].waypoints;
                if (waypoints == null || waypoints.Length == 0) continue;

                var drone = CreateDrone(dronesRoot, new Vector3(waypoints[0].x, height, waypoints[0].z), $"Drone_{i}");
                drone.GetComponent<AI.DroneAI>().patrolWaypoints = waypoints;

                if (waypoints.Length > 1)
                {
                    Vector3 facing = waypoints[1] - waypoints[0];
                    facing.y = 0f;
                    if (facing.sqrMagnitude > 0.001f) drone.transform.rotation = Quaternion.LookRotation(facing);
                }
            }
        }

        /// <summary>警报波次的调度者，带未激活的狗 / 无人机模板（刷怪时克隆它们）。</summary>
        void BuildDirector(Transform root)
        {
            var go = new GameObject("Director");
            go.transform.SetParent(root, false);
            var alarm = go.AddComponent<Director.AIDirector>();
            alarm.config = combat;
            alarm.spawnPoints = config.enemySpawnPoints.Select(p => p.position).ToArray();

            var template = CreateDog(go.transform, Vector3.zero, "DogTemplate");
            template.SetActive(false);
            alarm.dogTemplate = template;

            var droneTemplate = CreateDrone(go.transform, Vector3.up * 8f, "DroneTemplate");
            droneTemplate.SetActive(false);
            alarm.droneTemplate = droneTemplate;

            var eliteTemplate = CreateElite(go.transform, Vector3.zero, "EliteTemplate", template);
            eliteTemplate.SetActive(false);
            alarm.eliteTemplate = eliteTemplate;

            var gunnerTemplate = CreateGunner(go.transform, Vector3.zero, "GunnerTemplate");
            gunnerTemplate.SetActive(false);
            alarm.gunnerTemplate = gunnerTemplate;

            BuildElites(root, template);
        }

        /// <summary>巡逻的枪兵：一条路线一名，出生在路线的第一个点、面朝第二个点。</summary>
        void BuildGunners(Transform root)
        {
            var gunnersRoot = new GameObject("Gunners").transform;
            gunnersRoot.SetParent(root, false);

            var routes = config.gunnerPatrols;
            for (int i = 0; i < routes.Length; i++)
            {
                var waypoints = routes[i].waypoints;
                if (waypoints == null || waypoints.Length == 0) continue;

                var gunner = CreateGunner(gunnersRoot, OnNavMesh(waypoints[0]), $"Gunner_{i}");
                gunner.GetComponent<AI.GunnerAI>().patrolWaypoints = waypoints;

                if (waypoints.Length > 1)
                {
                    Vector3 facing = waypoints[1] - waypoints[0];
                    facing.y = 0f;
                    if (facing.sqrMagnitude > 0.001f) gunner.transform.rotation = Quaternion.LookRotation(facing);
                }
            }
        }

        /// <summary>
        /// 枪兵占位：空的根物体（胶囊碰撞体 / NavMeshAgent / Health / GunnerAI）+ 身体胶囊 + 头（面罩灯，亮度和颜色由 GunnerAI 按状态驱动）+ 一根当枪的盒子。
        /// 一眼能和狗（趴着的胶囊）、队友（绿色）分开：站着的、暗橄榄色、端着枪。
        /// </summary>
        GameObject CreateGunner(Transform parent, Vector3 groundPos, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = groundPos;

            var col = go.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 0.9f, 0f);
            col.radius = 0.35f;
            col.height = 1.8f;

            var rig = go.AddComponent<VisualRig>();
            var visual = rig.CreateArtRoot(Vector3.zero); // 根就在脚下
            BodyPart(visual, PrimitiveType.Capsule, "Body", new Vector3(0f, 0.9f, 0f), new Vector3(0.6f, 0.9f, 0.6f),
                Mat(new Color(0.15f, 0.17f, 0.11f), 0.01f, 0.3f), false); // v0.10 试玩反馈"颜色稍微深一些"：原来是 (0.3, 0.33, 0.2)
            var head = BodyPart(visual, PrimitiveType.Sphere, "Head", new Vector3(0f, 1.62f, 0.1f), Vector3.one * 0.34f,
                Mat(new Color(0.4f, 0.22f, 0.06f), 0.15f), false);
            BodyPart(visual, PrimitiveType.Cube, "Rifle", new Vector3(0.22f, 1.25f, 0.42f), new Vector3(0.08f, 0.1f, 0.8f),
                Mat(new Color(0.1f, 0.1f, 0.12f), 0f, 0.4f), false);
            rig.AddSignal(VisualIds.Head, head.GetComponent<Renderer>());
            rig.MarkGreybox();
            ApplyArt(rig, "gunner");

            go.AddComponent<UnityEngine.AI.NavMeshAgent>();
            go.AddComponent<Health>();
            go.AddComponent<AI.GunnerAI>().config = combat;
            return go;
        }

        /// <summary>精英：一个岗位一只，休眠在岗位上，面朝它守卫的 relay（离岗位最近的那个）。</summary>
        void BuildElites(Transform root, GameObject dogTemplate)
        {
            var elitesRoot = new GameObject("Elites").transform;
            elitesRoot.SetParent(root, false);

            for (int i = 0; i < config.elitePosts.Length; i++)
            {
                Vector3 pos = OnNavMesh(config.elitePosts[i].position);
                Vector3 guard = pos;
                float best = float.MaxValue;
                foreach (var r in config.relays)
                {
                    float d = Vector3.Distance(r.position, pos);
                    if (d < best) { best = d; guard = r.position; }
                }

                var elite = CreateElite(elitesRoot, pos, $"Elite_{i}", dogTemplate);
                elite.GetComponent<AI.EliteAI>().guardPoint = guard;
                Vector3 facing = guard - pos;
                facing.y = 0f;
                if (facing.sqrMagnitude > 0.001f) elite.transform.rotation = Quaternion.LookRotation(facing);
            }
        }

        /// <summary>
        /// 精英占位：空的根物体（NavMeshAgent / Health / EliteAI）+ 机身方块（带碰撞）+ 背上的散热口（单独的碰撞体，挂 EliteVent）
        /// + 头灯 + 肩上的炮管。散热口从背面凸出来一截：从背后朝它的中心开枪，先打到的是散热口。
        /// </summary>
        GameObject CreateElite(Transform parent, Vector3 groundPos, string name, GameObject dogTemplate)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = groundPos;

            // 命中体留在逻辑根下面，不跟着外观走：机身的盒子在根上；散热口是单独的子物体 "Vent"（挂 EliteVent；bot 也按这个名字找它）。
            // 看得见的方块都在 Visual 下面，位置和命中体一一对上
            var bodyCol = go.AddComponent<BoxCollider>();
            bodyCol.center = new Vector3(0f, 1.3f, 0f);
            bodyCol.size = new Vector3(1.8f, 2.6f, 1.4f);
            var vent = new GameObject("Vent");
            vent.transform.SetParent(go.transform, false);
            vent.transform.localPosition = new Vector3(0f, 1.5f, -0.8f);
            vent.AddComponent<BoxCollider>().size = new Vector3(1.1f, 1f, 0.3f);
            vent.AddComponent<AI.EliteVent>();

            var rig = go.AddComponent<VisualRig>();
            var visual = rig.CreateArtRoot(Vector3.zero); // 根就在脚下
            var armor = Mat(new Color(0.2f, 0.21f, 0.25f), 0f, 0.55f);
            BodyPart(visual, PrimitiveType.Cube, "Body", new Vector3(0f, 1.3f, 0f), new Vector3(1.8f, 2.6f, 1.4f), armor, false);
            BodyPart(visual, PrimitiveType.Cube, "Cannon", new Vector3(0.55f, 2.85f, 0.3f), new Vector3(0.45f, 0.45f, 1.7f),
                Mat(new Color(0.12f, 0.12f, 0.14f), 0f, 0.4f), false);
            var eye = BodyPart(visual, PrimitiveType.Sphere, "Eye", new Vector3(0f, 2.1f, 0.7f), Vector3.one * 0.45f,
                Mat(new Color(0.9f, 0.3f, 0.1f), 0.3f), false);
            var ventPlate = BodyPart(visual, PrimitiveType.Cube, "VentPlate", new Vector3(0f, 1.5f, -0.8f), new Vector3(1.1f, 1f, 0.3f),
                Mat(new Color(0.35f, 0.2f, 0.08f), 0f, 0.3f), false);
            rig.AddSignal(VisualIds.Eye, eye.GetComponent<Renderer>());
            rig.AddSignal(VisualIds.Vent, ventPlate.GetComponent<Renderer>());
            rig.MarkGreybox();
            ApplyArt(rig, "elite");

            go.AddComponent<UnityEngine.AI.NavMeshAgent>();
            go.AddComponent<Health>();
            var ai = go.AddComponent<AI.EliteAI>();
            ai.config = combat;
            ai.guardPoint = groundPos;
            ai.dogTemplate = dogTemplate;
            return go;
        }

        static GameObject BodyPart(Transform parent, PrimitiveType type, string name, Vector3 localPos, Vector3 size, Material mat, bool keepCollider)
        {
            var part = GameObject.CreatePrimitive(type);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPos;
            part.transform.localScale = size;
            if (!keepCollider) DestroyImmediate(part.GetComponent<Collider>());
            part.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return part;
        }

        /// <summary>
        /// 无人机占位：空的根物体（球形碰撞体，半径 0.55 m）+ 压扁的球（机身）+ 十字机臂 + 机腹的眼灯（亮度和颜色由 DroneAI 按状态驱动）。
        /// 飞行单位的 Visual 原点在机身中心。
        /// </summary>
        GameObject CreateDrone(Transform parent, Vector3 position, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            // v0.9.4 里根是缩放成 (1.1, 0.35, 1.1) 的球，球形碰撞体按最大轴取：半径 0.5 × 1.1
            go.AddComponent<SphereCollider>().radius = 0.55f;

            var rig = go.AddComponent<VisualRig>();
            var visual = rig.CreateArtRoot(Vector3.zero);
            var body = BodyPart(visual, PrimitiveType.Sphere, "Body", Vector3.zero, new Vector3(1.1f, 0.35f, 1.1f),
                Mat(new Color(0.22f, 0.27f, 0.36f), 0.05f, 0.5f), false);
            var armMat = Mat(new Color(0.12f, 0.13f, 0.16f), 0f, 0.4f);
            NoShadow(BodyPart(visual, PrimitiveType.Cube, "ArmX", Vector3.zero, new Vector3(1.9f, 0.07f, 0.14f), armMat, false));
            NoShadow(BodyPart(visual, PrimitiveType.Cube, "ArmZ", Vector3.zero, new Vector3(0.14f, 0.07f, 1.9f), armMat, false));
            var eye = NoShadow(BodyPart(visual, PrimitiveType.Sphere, "Eye", new Vector3(0f, -0.16f, 0.38f), Vector3.one * 0.3f,
                Mat(new Color(0.2f, 0.7f, 1f), 0.3f), false));
            rig.AddSignal(VisualIds.Eye, eye.GetComponent<Renderer>());
            rig.AddSignal(VisualIds.Body, body.GetComponent<Renderer>()); // 打中闪白
            rig.MarkGreybox();
            ApplyArt(rig, "drone");

            go.AddComponent<Health>();
            go.AddComponent<AI.DroneAI>().config = combat;
            return go;
        }

        static GameObject NoShadow(GameObject part)
        {
            part.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return part;
        }

        /// <summary>
        /// 狗占位：空的根物体（碰撞体 / NavMeshAgent / Health / DogAI）+ 趴着的胶囊（身体）+ 头（状态灯，亮度和颜色由 DogAI 按状态驱动）。
        /// 根在碰撞体的中心，离地 DogAI.CenterHeight；Visual 的原点在脚下。
        /// </summary>
        GameObject CreateDog(Transform parent, Vector3 groundPos, string name)
        {
            float h = AI.DogAI.CenterHeight;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = groundPos + Vector3.up * h;
            // v0.9.4 里根是缩放成 (0.6, 0.5, 1.1) 的胶囊：胶囊碰撞体的半径按 x / z 里大的那个取（0.5 × 1.1），高 2 × 0.5 比直径还小，
            // 实际就是一个半径 0.55 m 的球（自检 bodies 那一行：包围盒 1.10 的立方体）。这里照实际的形状写
            var col = go.AddComponent<CapsuleCollider>();
            col.radius = 0.55f;
            col.height = 1.1f;

            var rig = go.AddComponent<VisualRig>();
            var visual = rig.CreateArtRoot(new Vector3(0f, -h, 0f));
            // v0.10 试玩反馈"颜色稍微深一些"：身体 (0.5, 0.28, 0.28) → 深铁锈色；头的底色也压暗（亮不亮由 DogAI 的状态灯决定）
            var body = BodyPart(visual, PrimitiveType.Capsule, "Body", new Vector3(0f, h, 0f), new Vector3(0.6f, 0.5f, 1.1f),
                Mat(new Color(0.26f, 0.13f, 0.13f), 0.02f), false);
            // 头：朝向指示 + 状态灯。位置和尺寸是原来在缩放过的胶囊里写的 (0, 0.1, 0.55) / 0.45 换算成米的结果
            var head = BodyPart(visual, PrimitiveType.Sphere, "Head", new Vector3(0f, h + 0.05f, 0.605f), new Vector3(0.27f, 0.225f, 0.495f),
                Mat(new Color(0.5f, 0.12f, 0.1f), 0.4f), false);
            rig.AddSignal(VisualIds.Head, head.GetComponent<Renderer>());
            rig.AddSignal(VisualIds.Body, body.GetComponent<Renderer>()); // 打中闪白
            rig.MarkGreybox();
            ApplyArt(rig, "dog");

            go.AddComponent<UnityEngine.AI.NavMeshAgent>();
            go.AddComponent<Health>();
            go.AddComponent<AI.DogAI>().config = combat;
            return go;
        }

        // ---------- 工具 ----------

        static Vector3 OnNavMesh(Vector3 p)
        {
            return UnityEngine.AI.NavMesh.SamplePosition(p, out var hit, 10f, UnityEngine.AI.NavMesh.AllAreas) ? hit.position : p;
        }

        /// <summary>一个带碰撞的静态盒子。center 是盒子中心。</summary>
        static GameObject Box(Transform parent, string name, Vector3 center, Vector3 size, float yaw, Color color) =>
            Solid(parent, name, center, Quaternion.Euler(0f, yaw, 0f), size, color);

        /// <summary>
        /// 一块实心的灰盒：根物体不缩放，上面只有碰撞体（BoxCollider，尺寸 = size）；看得见的方块是子物体 "Greybox"。
        /// 这样美术模型可以直接挂在根下面而不被压扁，藏掉 Greybox 也不影响碰撞和 NavMesh（v0.9.5 之前根本身就是一个被缩放的方块）。
        /// </summary>
        static GameObject Solid(Transform parent, string name, Vector3 center, Quaternion rotation, Vector3 size, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.transform.rotation = rotation;
            go.isStatic = true;
            go.AddComponent<BoxCollider>().size = size;

            var mesh = GameObject.CreatePrimitive(PrimitiveType.Cube);
            mesh.name = GreyboxName;
            mesh.transform.SetParent(go.transform, false);
            mesh.transform.localScale = size;
            DestroyImmediate(mesh.GetComponent<Collider>());
            mesh.isStatic = true;
            mesh.GetComponent<MeshRenderer>().sharedMaterial = Mat(color, 0f);
            return go;
        }

        const string GreyboxName = "Greybox";

        /// <summary>
        /// 障碍物的美术（ArtSet 里的 obstacle.种类 / obstacle.种类:标签）：实例化到灰盒的根下面，原点放在盒子的底面中心，然后把灰盒方块藏起来。
        /// 碰撞体还是那个 BoxCollider。美术 prefab 自己不要带碰撞体：它在 Generated 下面，带了就会被烘进 NavMesh、挡子弹，
        /// 布局数据（LevelConfig）和实际的碰撞就对不上了。CheckArt.Run 会查。
        /// </summary>
        void ApplyObstacleArt(GameObject go, LevelConfig.ObstacleDef o, int index)
        {
            if (art == null) return;
            var variants = new List<ArtSet.Entry>();
            var entry = art.FindObstacle(o.kind.ToString(), o.label, o.size, index, out bool swapped, variants);
            if (entry == null) return;

            // holder 的原点在盒子底面中心，+Z 沿盒子的长边：prefab 都是按"长边在 Z 上"做的，盒子的长边在 X 上时转 90°
            var holder = new GameObject("Visual").transform;
            holder.SetParent(go.transform, false);
            holder.localPosition = new Vector3(0f, -o.size.y * 0.5f, 0f);
            holder.localRotation = swapped ? Quaternion.Euler(0f, 90f, 0f) : Quaternion.identity;
            Vector3 size = swapped ? new Vector3(o.size.z, o.size.y, o.size.x) : o.size; // holder 自己坐标里的盒子尺寸
            Vector3 n = entry.nominalSize;
            bool sized = n.x > 0f && n.y > 0f && n.z > 0f;

            if (entry.fit == ArtSet.Fit.Tile && sized)
            {
                // 沿长边排 N 段，每段拉伸到正好拼满；厚和高拉伸到盒子的尺寸
                int count = Mathf.Max(1, Mathf.RoundToInt(size.z / n.z));
                float seg = size.z / count;
                // 同一档里尺寸一样的模块都算这面墙的变体：每段各挑一个，一面墙上不会全是同一块板
                var tiles = variants.Where(v => v.fit == ArtSet.Fit.Tile && v.nominalSize == n).ToList();
                for (int k = 0; k < count; k++)
                {
                    var tile = tiles[(int)((uint)(index * 7 + k * 13 + k * k) % (uint)tiles.Count)];
                    var piece = (GameObject)PrefabUtility.InstantiatePrefab(tile.prefab, holder);
                    piece.transform.localPosition = new Vector3(0f, 0f, -size.z * 0.5f + seg * (k + 0.5f));
                    // 隔一段转 180°：同一块板的花纹不会一路重复过去
                    piece.transform.localRotation = Quaternion.Euler(0f, ((k + index) & 1) == 0 ? 0f : 180f, 0f);
                    piece.transform.localScale = new Vector3(size.x / n.x, size.y / n.y, seg / n.z);
                }
            }
            else
            {
                if (entry.fit == ArtSet.Fit.Stretch && sized)
                    holder.localScale = new Vector3(size.x / n.x, size.y / n.y, size.z / n.z);
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(entry.prefab, holder);
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
            }

            var grey = go.transform.Find(GreyboxName);
            if (grey != null && !entry.keepGreybox) grey.GetComponent<Renderer>().enabled = false;
        }

        /// <summary>
        /// 小道具的美术（ArtSet 的 barrel / supply）：实例化到 go 下面的 "Visual" 里（原点在脚下，所以往下挪 groundOffset），
        /// 然后把点到的灰盒 renderer 关掉。碰撞体、Health、玩法脚本都在 go 上，不动。
        /// </summary>
        void ApplyPropArt(GameObject go, string key, float groundOffset, params Renderer[] greybox)
        {
            var entry = art != null ? art.Find(key) : null;
            if (entry == null) return;
            var holder = new GameObject("Visual").transform;
            holder.SetParent(go.transform, false);
            holder.localPosition = new Vector3(0f, -groundOffset, 0f);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(entry.prefab, holder);
            inst.transform.localPosition = Vector3.zero;
            // 每个都转一个不同的角度：一排一模一样朝向的桶一眼就看得出是复制的
            inst.transform.localRotation = Quaternion.Euler(0f, key == "barrel" ? (go.transform.position.x * 37f + go.transform.position.z * 91f) % 360f : 0f, 0f);
            if (entry.keepGreybox) return;
            foreach (var r in greybox)
                if (r != null) r.enabled = false;
        }

        /// <summary>装饰（ArtSet 的 dressing.*）：不带碰撞的管线、杂物、贴花。整块实例化在世界原点，位置由 prefab 自己带。</summary>
        void BuildDressing(Transform root)
        {
            if (art == null) return;
            Transform dressing = null;
            foreach (var e in art.FindAll("dressing."))
            {
                if (dressing == null)
                {
                    dressing = new GameObject("Dressing").transform;
                    dressing.SetParent(root, false);
                }
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(e.prefab, dressing);
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
            }
        }

        /// <summary>
        /// 角色 / 机关的美术（ArtSet 里的 dog / drone / …）：实例化到 rig.artRoot 下面。
        /// prefab 的根上要有 VisualRig（isArt）并且填齐 ArtSet.Required(key) 列的信号灯，否则不用它——读招的信号不能丢。
        /// 灰盒不删：运行时 VisualRig 发现下面有美术就把灰盒藏起来（keepGreybox 时不藏）。
        /// </summary>
        void ApplyArt(VisualRig rig, string key)
        {
            if (art == null || rig == null || rig.artRoot == null) return;
            var entry = art.Find(key);
            if (entry == null) return;

            var artRig = entry.prefab.GetComponent<VisualRig>();
            string missing = artRig == null ? "VisualRig" : !artRig.isArt ? "VisualRig.isArt" : null;
            if (missing == null)
                foreach (var id in ArtSet.Required(key))
                    if (artRig.Index(id) < 0) { missing = $"signal '{id}'"; break; }
            if (missing != null)
            {
                Debug.LogWarning($"[SceneBuilder] ArtSet '{key}': {entry.prefab.name} 缺 {missing}，这一项没有换上，仍然用灰盒（跑 AgentScripts/CheckArt.cs 看完整的清单）");
                return;
            }

            var inst = (GameObject)PrefabUtility.InstantiatePrefab(entry.prefab, rig.artRoot);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            if (entry.keepGreybox) { rig.greybox = new Renderer[0]; return; }
            // 灰盒现在就藏起来（运行时 VisualRig.Awake 也会藏一遍）：不然编辑模式下、截图里灰盒和模型是叠在一起的
            foreach (var g in rig.greybox)
                if (g != null) g.enabled = false;
        }

        static GameObject Marker(Transform root, string name, Vector3 pos, Color color, float scale)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(root, false);
            go.transform.position = pos + Vector3.up * (scale * 0.5f);
            go.transform.localScale = Vector3.one * scale;
            DestroyImmediate(go.GetComponent<Collider>()); // 占位标记不参与物理与 NavMesh
            go.GetComponent<MeshRenderer>().sharedMaterial = Mat(color, 0.08f); // 微微发亮就够了：0.35 时信标的方块在灯下是一块纯白
            return go;
        }

        static readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();

        /// <summary>
        /// HDRP 材质，同参数的共用一份。颜色要写 _BaseColor / _EmissiveColor，
        /// 直接 material.color 写不到（属性名不同）。
        /// </summary>
        static Material Mat(Color color, float emission, float smoothness = 0.2f)
        {
            string key = $"{color}|{emission}|{smoothness}";
            if (Materials.TryGetValue(key, out var mat) && mat != null) return mat;

            mat = new Material(Shader.Find("HDRP/Lit"));
            mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_EmissiveColor")) mat.SetColor("_EmissiveColor", color * emission * 10f);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            Materials[key] = mat;
            return mat;
        }

        void OnDrawGizmos()
        {
            if (config == null) return;
            Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.8f);
            foreach (var p in config.enemySpawnPoints)
                Gizmos.DrawWireSphere(p.position + Vector3.up * 0.5f, 0.8f);
            foreach (var p in config.defenseSpawns)
                Gizmos.DrawWireCube(p.position + Vector3.up * 0.5f, Vector3.one * 1.2f);

            Gizmos.color = new Color(0.3f, 0.9f, 1f, 0.9f);
            foreach (var p in config.coverPoints)
                Gizmos.DrawWireCube(p.position + Vector3.up * 0.5f, new Vector3(0.6f, 1f, 0.6f));

            Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.8f);
            foreach (var route in config.patrolRoutes)
            {
                if (route.waypoints == null) continue;
                for (int i = 0; i < route.waypoints.Length; i++)
                {
                    Vector3 a = route.waypoints[i] + Vector3.up * 0.3f;
                    Vector3 b = route.waypoints[(i + 1) % route.waypoints.Length] + Vector3.up * 0.3f;
                    Gizmos.DrawSphere(a, 0.3f);
                    Gizmos.DrawLine(a, b);
                }
            }
        }
#endif
    }
}
