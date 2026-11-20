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

            // 边界墙：防止走出地面掉下去
            Vector2 half = config.groundSize * 0.5f;
            var bounds = new GameObject("Bounds").transform;
            bounds.SetParent(root, false);
            var wallColor = new Color(0.16f, 0.17f, 0.19f);
            Box(bounds, "North", new Vector3(0f, 2f, half.y), new Vector3(config.groundSize.x, 4f, 1f), 0f, wallColor);
            Box(bounds, "South", new Vector3(0f, 2f, -half.y), new Vector3(config.groundSize.x, 4f, 1f), 0f, wallColor);
            Box(bounds, "East", new Vector3(half.x, 2f, 0f), new Vector3(1f, 4f, config.groundSize.y), 0f, wallColor);
            Box(bounds, "West", new Vector3(-half.x, 2f, 0f), new Vector3(1f, 4f, config.groundSize.y), 0f, wallColor);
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
                    Box(obstaclesRoot, name, o.position + Vector3.up * (o.size.y * 0.5f), o.size, o.yaw, c);
                    continue;
                }
                if (o.kind == LevelConfig.ObstacleKind.Ramp)
                {
                    BuildRamp(obstaclesRoot, name, o, c);
                    continue;
                }

                var go = Box(obstaclesRoot, name, o.position + Vector3.up * (o.size.y * 0.5f), o.size, o.yaw, c);
                if (o.kind == LevelConfig.ObstacleKind.Rock) TiltRock(go, o, i);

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
        static void BuildRamp(Transform parent, string name, LevelConfig.ObstacleDef o, Color color)
        {
            float rise = Mathf.Max(0.1f, o.size.y), run = Mathf.Max(0.5f, o.size.z);
            float theta = Mathf.Atan2(rise, run);
            float thickness = rise / Mathf.Cos(theta) + 0.2f;
            var yaw = Quaternion.Euler(0f, o.yaw, 0f);
            // 顶面的中点在（占地中心，升高的一半）；盒子的中心从那里沿顶面的法线往下退半个厚度
            Vector3 local = new Vector3(0f, rise * 0.5f - Mathf.Cos(theta) * thickness * 0.5f, Mathf.Sin(theta) * thickness * 0.5f);
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(o.position.x, o.position.y, o.position.z) + yaw * local;
            go.transform.rotation = yaw * Quaternion.Euler(-theta * Mathf.Rad2Deg, 0f, 0f);
            go.transform.localScale = new Vector3(o.size.x, thickness, Mathf.Sqrt(rise * rise + run * run));
            go.isStatic = true;
            go.GetComponent<MeshRenderer>().sharedMaterial = Mat(color, 0f);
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
                beamRenderer.sharedMaterial = Mat(RelayColor, 0.5f);
                beamRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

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
                lid.transform.localPosition = new Vector3(0f, 0.55f, 0f);
                lid.transform.localScale = new Vector3(0.8f, 0.1f, 0.7f);
                DestroyImmediate(lid.GetComponent<Collider>());
                lid.GetComponent<MeshRenderer>().sharedMaterial = Mat(new Color(0.3f, 1f, 0.4f), 0.8f);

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
        /// 代码基线：冷色月光方向光 + 反方向的补光。最终光照由用户手调。
        /// 强度配的是 LookProfile 里的固定曝光（倍率 ≈ 1，见 AgentScripts/Look.cs）：月光 8 lux、补光 3.2 lux。再暗的话集装箱只剩剪影，看不清敌人；灯一律用 HdLight.Add 建（原因见 HdLight）。
        /// </summary>
        void BuildMoonlight(Transform root)
        {
            var sunGo = new GameObject("Moonlight_Baseline");
            sunGo.transform.SetParent(root, false);
            sunGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            // 月光投影：东西有了落在地上的影子才"站得住"。只有这一盏灯投影（阴影距离和级数在 LookProfile 里）；
            // 本机核显实测帧率见 SPEC 变更记录 v0.10
            moonlight = HdLight.Add(sunGo, LightType.Directional, 8f, new Color(0.65f, 0.75f, 1f), shadows: LightShadows.Soft);

            // 补光：从月光的反方向（西北）打过来，不投影。没有它的话背光面和影子里接近纯黑，掩体只剩剪影
            var fillGo = new GameObject("Fill_Baseline");
            fillGo.transform.SetParent(root, false);
            fillGo.transform.rotation = Quaternion.Euler(35f, 140f, 0f);
            HdLight.Add(fillGo, LightType.Directional, 3.2f, new Color(0.55f, 0.62f, 0.8f));
        }

        void BuildLights(Transform root)
        {
            var lightsRoot = new GameObject("Lights").transform;
            lightsRoot.SetParent(root, false);
            var powered = new List<Light>();

            foreach (var def in config.lights)
            {
                var go = new GameObject("Light_" + def.label);
                go.transform.SetParent(lightsRoot, false);
                // 室外的灯挂在 4 m 高的"灯杆"上；height > 0 的是屋里的灯，挂在屋顶下面
                go.transform.position = def.position + Vector3.up * (def.height > 0f ? def.height : 4f);

                // 核显：点光不投影
                var light = HdLight.Add(go, LightType.Point, def.intensity, def.color, def.range);
                if (def.blackoutable) powered.Add(light);
            }

            var blackout = lightsRoot.gameObject.AddComponent<BlackoutController>();
            blackout.blackoutLights = powered.ToArray();
            blackout.moonlight = moonlight;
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
                var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                go.name = "Barrel_" + p.label;
                go.transform.SetParent(barrelsRoot, false);
                go.transform.position = p.position + Vector3.up * 0.6f;
                go.transform.localScale = new Vector3(0.7f, 0.6f, 0.7f); // 直径 0.7 m，高 1.2 m
                go.GetComponent<MeshRenderer>().sharedMaterial = Mat(new Color(0.8f, 0.22f, 0.08f), 0.15f);

                var hp = go.AddComponent<Health>();
                hp.maxHP = 20f; // 步枪一发引爆
                go.AddComponent<ExplosiveBarrel>();

                var obstacle = go.AddComponent<UnityEngine.AI.NavMeshObstacle>();
                obstacle.shape = UnityEngine.AI.NavMeshObstacleShape.Capsule;
                obstacle.radius = 0.5f;
                obstacle.height = 2f;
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

            var weapon = playerRoot.AddComponent<Weapon>();
            weapon.config = combat;
            weapon.cam = cam;
            weapon.viewModel = view;
            weapon.viewAdsPosition = new Vector3(0f, -sightY, 0.42f);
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
            var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = name;
            go.transform.SetParent(squadRoot, false);
            Vector3 pos = OnNavMesh(config.playerSpawn + offsetFromSpawn);
            go.transform.position = pos + Vector3.up * 0.9f; // 与 SquadMate 的 baseOffset 一致
            go.transform.localScale = new Vector3(0.65f, 0.9f, 0.65f);
            go.GetComponent<MeshRenderer>().sharedMaterial = Mat(color, 0.1f);

            go.AddComponent<UnityEngine.AI.NavMeshAgent>();
            go.AddComponent<Health>();
            var mate = go.AddComponent<Squad.SquadMate>();
            mate.config = combat;
            mate.role = role;
            go.AddComponent<Downable>().config = combat;
            // 胸口高度、朝前。胶囊是非等比缩放的（0.65, 0.9, 0.65），局部坐标要除掉
            mate.beam = Torch(go.transform, new Vector3(0f, 0.55f, 0.6f));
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

            BodyPart(go.transform, PrimitiveType.Capsule, "Body", new Vector3(0f, 0.9f, 0f), new Vector3(0.6f, 0.9f, 0.6f),
                Mat(new Color(0.15f, 0.17f, 0.11f), 0.01f, 0.3f), false); // v0.10 试玩反馈"颜色稍微深一些"：原来是 (0.3, 0.33, 0.2)
            BodyPart(go.transform, PrimitiveType.Sphere, "Head", new Vector3(0f, 1.62f, 0.1f), Vector3.one * 0.34f,
                Mat(new Color(0.4f, 0.22f, 0.06f), 0.15f), false);
            BodyPart(go.transform, PrimitiveType.Cube, "Rifle", new Vector3(0.22f, 1.25f, 0.42f), new Vector3(0.08f, 0.1f, 0.8f),
                Mat(new Color(0.1f, 0.1f, 0.12f), 0f, 0.4f), false);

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

            var armor = Mat(new Color(0.2f, 0.21f, 0.25f), 0f, 0.55f);
            BodyPart(go.transform, PrimitiveType.Cube, "Body", new Vector3(0f, 1.3f, 0f), new Vector3(1.8f, 2.6f, 1.4f), armor, true);
            BodyPart(go.transform, PrimitiveType.Cube, "Cannon", new Vector3(0.55f, 2.85f, 0.3f), new Vector3(0.45f, 0.45f, 1.7f),
                Mat(new Color(0.12f, 0.12f, 0.14f), 0f, 0.4f), false);
            BodyPart(go.transform, PrimitiveType.Sphere, "Eye", new Vector3(0f, 2.1f, 0.7f), Vector3.one * 0.45f,
                Mat(new Color(0.9f, 0.3f, 0.1f), 0.3f), false);
            var vent = BodyPart(go.transform, PrimitiveType.Cube, "Vent", new Vector3(0f, 1.5f, -0.8f), new Vector3(1.1f, 1f, 0.3f),
                Mat(new Color(0.35f, 0.2f, 0.08f), 0f, 0.3f), true);
            vent.AddComponent<AI.EliteVent>();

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

        /// <summary>无人机占位：压扁的球（机身，带碰撞）+ 十字机臂 + 机腹的眼灯（亮度和颜色由 DroneAI 按状态驱动）。</summary>
        GameObject CreateDrone(Transform parent, Vector3 position, string name)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            var scale = new Vector3(1.1f, 0.35f, 1.1f); // 球形碰撞体按最大轴取：半径 0.55 m
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = Mat(new Color(0.22f, 0.27f, 0.36f), 0.05f, 0.5f);

            // 子物体的局部尺寸要除掉机身的非等比缩放
            var armMat = Mat(new Color(0.12f, 0.13f, 0.16f), 0f, 0.4f);
            DronePart(go.transform, PrimitiveType.Cube, "ArmX", Vector3.zero, new Vector3(1.9f, 0.07f, 0.14f), scale, armMat);
            DronePart(go.transform, PrimitiveType.Cube, "ArmZ", Vector3.zero, new Vector3(0.14f, 0.07f, 1.9f), scale, armMat);
            DronePart(go.transform, PrimitiveType.Sphere, "Eye", new Vector3(0f, -0.16f, 0.38f), Vector3.one * 0.3f, scale,
                Mat(new Color(0.2f, 0.7f, 1f), 0.3f));

            go.AddComponent<Health>();
            go.AddComponent<AI.DroneAI>().config = combat;
            return go;
        }

        static void DronePart(Transform parent, PrimitiveType type, string name, Vector3 offset, Vector3 size, Vector3 parentScale, Material mat)
        {
            var part = GameObject.CreatePrimitive(type);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = new Vector3(offset.x / parentScale.x, offset.y / parentScale.y, offset.z / parentScale.z);
            part.transform.localScale = new Vector3(size.x / parentScale.x, size.y / parentScale.y, size.z / parentScale.z);
            DestroyImmediate(part.GetComponent<Collider>());
            var r = part.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        GameObject CreateDog(Transform parent, Vector3 groundPos, string name)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = groundPos + Vector3.up * 0.5f; // 与 DogAI 的 baseOffset 一致
            go.transform.localScale = new Vector3(0.6f, 0.5f, 1.1f);
            // v0.10 试玩反馈"颜色稍微深一些"：身体 (0.5, 0.28, 0.28) → 深铁锈色；头的底色也压暗（亮不亮由 DogAI 的状态灯决定）
            go.GetComponent<MeshRenderer>().sharedMaterial = Mat(new Color(0.26f, 0.13f, 0.13f), 0.02f);

            // 头：朝向指示 + 状态灯（亮度和颜色由 DogAI 按状态驱动）
            var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            head.name = "Head";
            head.transform.SetParent(go.transform, false);
            head.transform.localPosition = new Vector3(0f, 0.1f, 0.55f);
            head.transform.localScale = Vector3.one * 0.45f;
            DestroyImmediate(head.GetComponent<Collider>());
            head.GetComponent<MeshRenderer>().sharedMaterial = Mat(new Color(0.5f, 0.12f, 0.1f), 0.4f);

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
        static GameObject Box(Transform parent, string name, Vector3 center, Vector3 size, float yaw, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = size;
            go.isStatic = true;
            go.GetComponent<MeshRenderer>().sharedMaterial = Mat(color, 0f);
            return go;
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
