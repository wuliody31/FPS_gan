using System.Collections.Generic;
#if UNITY_EDITOR
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
#endif
using UnityEngine;
using FPSGan.Gameplay;

namespace FPSGan.Core
{
    /// <summary>
    /// 读 LevelConfig，生成功能性场景基线（铁律 1：布局数据化）。
    /// - 地面 + 边界墙
    /// - 灯光（含 blackoutable 标记，运行时由 GameState.Blackout 控制）
    /// - relay / 出生点 / 刷怪点 / 补给点 / 油桶点 / 防守入口 / 着陆台的占位标记
    /// - NavMesh 烘焙（编辑器内）
    ///
    /// 美术构图由用户在编辑器里手摆，不归这里管。
    /// 生成物统一挂在 "Generated" 根下，重建时先删整棵子树。
    /// </summary>
    [RequireComponent(typeof(GameState))]
    public class SceneBuilder : MonoBehaviour
    {
        [SerializeField] LevelConfig config;

        const string RootName = "Generated";

        public LevelConfig Config => config;

        /// <summary>代码里注入配置（脚手架生成 / 运行时装载都用它，别反射改序列化字段）。</summary>
        public void SetConfig(LevelConfig value) => config = value;

#if UNITY_EDITOR
        static readonly Color RelayColor = new Color(1f, 0.55f, 0.1f);
        static readonly Color SpawnColor = new Color(0.9f, 0.2f, 0.2f);
        static readonly Color SupplyColor = new Color(0.2f, 0.9f, 0.3f);
        static readonly Color EntranceColor = new Color(0.3f, 0.6f, 1f);

        [ContextMenu("Rebuild Level")]
        public void RebuildLevel() => Build(createNavMesh: true);

        /// <summary>生成全部功能性内容（编辑器或运行时均可，NavMesh 仅编辑器）。</summary>
        public void Build(bool createNavMesh)
        {
            if (config == null)
            {
                Debug.LogError("[SceneBuilder] 没有指定 LevelConfig。");
                return;
            }

            var old = transform.Find(RootName);
            if (old != null) DestroyImmediate(old.gameObject);
            var root = new GameObject(RootName).transform;
            root.SetParent(transform, false);

            BuildGround(root);
            BuildMoonlight(root);
            BuildLights(root);
            BuildMarkers(root);
            BuildRelays(root);
            BuildBarrels(root);
            BuildPlayer(root);
            BuildTargets(root);

            var state = GetComponent<GameState>();
            if (state == null) state = gameObject.AddComponent<GameState>();

            if (createNavMesh)
            {
                var surface = root.gameObject.GetComponent<NavMeshSurface>();
                if (surface == null) surface = root.gameObject.AddComponent<NavMeshSurface>();
                surface.collectObjects = CollectObjects.Children;
                surface.BuildNavMesh();
            }

            Debug.Log($"[SceneBuilder] 生成完成：relay {config.relays.Length}，刷怪点 {config.enemySpawnPoints.Length}，灯 {config.lights.Length}。");
        }

        void BuildGround(Transform root)
        {
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.SetParent(root, false);
            ground.transform.localScale = new Vector3(config.groundSize.x / 10f, 1f, config.groundSize.y / 10f);
            ground.isStatic = true;

            var half = config.groundSize * 0.5f;
            float[] xs = { -half.x, half.x };
            float[] zs = { -half.y, half.y };
            foreach (var x in xs)
            foreach (var z in zs)
                CreateMarker(root, $"Bounds_{x}_{z}", new Vector3(x, 0f, z), Color.gray, 1f);
        }

        void BuildLights(Transform root)
        {
            var lightsRoot = new GameObject("Lights").transform;
            lightsRoot.SetParent(root, false);

            foreach (var def in config.lights)
            {
                var go = new GameObject("Light_" + def.label);
                go.transform.SetParent(lightsRoot, false);
                go.transform.position = def.position + Vector3.up * 4f;

                var light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.range = def.range;
                light.intensity = def.intensity;
                light.color = def.color;
                light.shadows = LightShadows.None; // 核显：点光默认不投影
            }
        }

        void BuildMarkers(Transform root)
        {
            CreateMarker(root, "PlayerSpawn", config.playerSpawn, SpawnColor, 1.5f);
            CreateMarker(root, "ExfilBeacon", config.exfilBeacon, Color.white, 1f);
            CreateMarker(root, "LandingPad", config.landingPad, Color.white, 1f);

            foreach (var p in config.enemySpawnPoints)
                CreateMarker(root, "EnemySpawn_" + p.label, p.position, SpawnColor, 0.5f);
            foreach (var p in config.coverPoints)
                CreateMarker(root, "Cover_" + p.label, p.position, Color.gray, 0.3f);
            foreach (var p in config.supplyPoints)
                CreateMarker(root, "Supply_" + p.label, p.position, SupplyColor, 0.5f);
            foreach (var p in config.defenseEntrances)
                CreateMarker(root, "Entrance_" + p.label, p.position, EntranceColor, 1f);
            foreach (var w in config.airWaypoints)
                CreateMarker(root, "AirWp", w, Color.cyan, 0.3f);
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

                // 视觉：底座 + 塔身 + 顶部灯
                var baseCyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                baseCyl.name = "Base";
                baseCyl.transform.SetParent(go.transform, false);
                baseCyl.transform.localPosition = new Vector3(0f, -0.5f, 0f);
                baseCyl.transform.localScale = new Vector3(1.2f, 0.25f, 1.2f);
                baseCyl.GetComponent<MeshRenderer>().sharedMaterial = CreateLitMaterial(new Color(0.25f, 0.25f, 0.28f), 0f);

                var tower = GameObject.CreatePrimitive(PrimitiveType.Cube);
                tower.name = "Tower";
                tower.transform.SetParent(go.transform, false);
                tower.transform.localPosition = new Vector3(0f, 1.2f, 0f);
                tower.transform.localScale = new Vector3(0.55f, 2.2f, 0.55f);
                tower.GetComponent<MeshRenderer>().sharedMaterial = CreateLitMaterial(new Color(0.45f, 0.45f, 0.5f), 0f);

                var lamp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                lamp.name = "Lamp";
                lamp.transform.SetParent(go.transform, false);
                lamp.transform.localPosition = new Vector3(0f, 2.45f, 0f);
                lamp.transform.localScale = Vector3.one * 0.4f;
                DestroyImmediate(lamp.GetComponent<Collider>());
                lamp.GetComponent<MeshRenderer>().sharedMaterial = CreateLitMaterial(RelayColor, 1.2f);

                var trigger = go.AddComponent<BoxCollider>();
                trigger.isTrigger = true;
                trigger.size = new Vector3(1.6f, 3f, 1.6f);
                trigger.center = new Vector3(0f, 1f, 0f);

                var relay = go.AddComponent<Objectives.RelayObjective>();
                relay.relayId = r.id;
                relay.fixedFirst = r.fixedFirst;
            }
        }

        /// <summary>爆炸油桶（SPEC §8）：圆柱占位 + Health + ExplosiveBarrel。挂 NavMeshObstacle，寻路会绕开，炸掉后自动让出。</summary>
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
                go.GetComponent<MeshRenderer>().sharedMaterial = CreateLitMaterial(new Color(0.8f, 0.22f, 0.08f), 0.15f);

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

        /// <summary>代码基线：冷色月光方向光。最终光照由用户手调。</summary>
        void BuildMoonlight(Transform root)
        {
            var sunGo = new GameObject("Moonlight_Baseline");
            sunGo.transform.SetParent(root, false);
            sunGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 0.6f;
            sun.color = new Color(0.65f, 0.75f, 1f);
            sun.shadows = LightShadows.None; // 核显基线：阴影留给 LOOKDEV 阶段
        }

        /// <summary>第一人称玩家：胶囊体 + CharacterController + 相机 + 步枪 + 猛击。</summary>
        void BuildPlayer(Transform root)
        {
            var playerRoot = new GameObject("Player");
            playerRoot.transform.SetParent(root, false);
            playerRoot.transform.position = config.playerSpawn + Vector3.up * 1f;
            playerRoot.tag = "Player";

            var cc = playerRoot.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.35f;
            cc.center = new Vector3(0f, 0.9f, 0f);

            var health = playerRoot.AddComponent<Health>();
            health.maxHP = 100f;

            // 眼位（1.6 m）
            var eye = new GameObject("Eye").transform;
            eye.SetParent(playerRoot.transform, false);
            eye.localPosition = new Vector3(0f, 1.6f, 0f);

            var camGo = new GameObject("PlayerCamera");
            camGo.transform.SetParent(eye, false);
            camGo.tag = "MainCamera";
            camGo.AddComponent<Camera>().nearClipPlane = 0.05f;
            camGo.AddComponent<AudioListener>();

            var motor = playerRoot.AddComponent<PlayerMotor>();
            motor.cameraPivot = eye;

            var weapon = playerRoot.AddComponent<Weapon>();
            weapon.cam = camGo.GetComponent<Camera>();

            var muzzle = new GameObject("Muzzle").transform;
            muzzle.SetParent(camGo.transform, false);
            muzzle.localPosition = new Vector3(0.25f, -0.2f, 0.5f);
            weapon.muzzle = muzzle;

            playerRoot.AddComponent<MeleeSlam>();

            // 身体胶囊占位（侧面能看见自己，便于第三人称截图检查）
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "BodyPlaceholder";
            body.transform.SetParent(playerRoot.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            body.transform.localScale = new Vector3(0.6f, 0.9f, 0.6f);
            DestroyImmediate(body.GetComponent<Collider>());
            body.GetComponent<MeshRenderer>().sharedMaterial = CreateLitMaterial(new Color(0.25f, 0.45f, 0.85f), 0f);
        }

        /// <summary>M1 占位靶：站着不动的机器狗占位（60 HP），用来验证 TTK 与命中。</summary>
        void BuildTargets(Transform root)
        {
            var targetsRoot = new GameObject("Targets").transform;
            targetsRoot.SetParent(root, false);

            var spots = new[]
            {
                new Vector3(0f, 0f, -60f), new Vector3(-8f, 0f, -52f), new Vector3(8f, 0f, -52f),
            };
            foreach (var s in spots)
            {
                var t = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                t.name = "Target_Dog";
                t.transform.SetParent(targetsRoot, false);
                t.transform.position = s + Vector3.up * 0.4f;
                t.transform.localScale = new Vector3(0.6f, 0.4f, 1f);
                t.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                t.GetComponent<MeshRenderer>().sharedMaterial = CreateLitMaterial(new Color(0.85f, 0.2f, 0.25f), 0.1f);
                var h = t.AddComponent<Health>();
                h.maxHP = 60f;
            }

            BuildDogs(root);
            BuildSquad(root);
        }

        /// <summary>M1 队友：NavMeshAgent + 胶囊占位 + SquadMate（跟随 + 交战）。</summary>
        void BuildSquad(Transform root)
        {
            var squadRoot = new GameObject("Squad").transform;
            squadRoot.SetParent(root, false);

            var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = "SquadMate_Assault";
            go.transform.SetParent(squadRoot, false);
            Vector3 pos = config.playerSpawn + new Vector3(-2.5f, 0f, 3f);
            if (UnityEngine.AI.NavMesh.SamplePosition(pos, out var navHit, 10f, UnityEngine.AI.NavMesh.AllAreas))
                pos = navHit.position;
            go.transform.position = pos + Vector3.up * 0.9f; // 与 SquadMate 的 baseOffset 一致
            go.transform.localScale = new Vector3(0.65f, 0.9f, 0.65f);
            go.GetComponent<MeshRenderer>().sharedMaterial = CreateLitMaterial(new Color(0.35f, 0.7f, 0.45f), 0.1f);

            go.AddComponent<UnityEngine.AI.NavMeshAgent>();
            var h = go.AddComponent<Health>();
            h.maxHP = 120f;
            var mate = go.AddComponent<Squad.SquadMate>();
            mate.maxHP = 120f;
        }

        /// <summary>M1 活狗：NavMeshAgent + 胶囊占位 + DogAI。首批放在 A 区外围，用于验证巡逻/追击/扑咬。</summary>
        void BuildDogs(Transform root)
        {
            var dogsRoot = new GameObject("Dogs").transform;
            dogsRoot.SetParent(root, false);

            // 一条巡逻路线一只狗，出生在路线的第一个点、面朝第二个点
            var routes = config.patrolRoutes;
            for (int i = 0; i < routes.Length; i++)
            {
                var waypoints = routes[i].waypoints;
                if (waypoints == null || waypoints.Length == 0) continue;

                Vector3 spawn = waypoints[0];
                var dog = CreateDog(dogsRoot, spawn, $"Dog_{i}");
                var ai = dog.GetComponent<AI.DogAI>();
                ai.groupSize = routes.Length;
                ai.groupIndex = i;
                ai.patrolWaypoints = waypoints;

                if (UnityEngine.AI.NavMesh.SamplePosition(spawn, out var navHit, 10f, UnityEngine.AI.NavMesh.AllAreas))
                    dog.transform.position = navHit.position + Vector3.up * 0.5f; // 与 DogAI 的 baseOffset 一致

                if (waypoints.Length > 1)
                {
                    Vector3 facing = waypoints[1] - waypoints[0];
                    facing.y = 0f;
                    if (facing.sqrMagnitude > 0.001f) dog.transform.rotation = Quaternion.LookRotation(facing);
                }
            }
        }

        GameObject CreateDog(Transform parent, Vector3 pos, string name)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = pos + Vector3.up * 0.5f;
            go.transform.localScale = new Vector3(0.6f, 0.5f, 1.1f);
            go.GetComponent<MeshRenderer>().sharedMaterial = CreateLitMaterial(new Color(0.55f, 0.3f, 0.3f), 0.05f);

            // 视觉头（朝向指示）
            var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            head.name = "Head";
            head.transform.SetParent(go.transform, false);
            head.transform.localPosition = new Vector3(0f, 0.1f, 0.55f);
            head.transform.localScale = Vector3.one * 0.45f;
            DestroyImmediate(head.GetComponent<Collider>());
            head.GetComponent<MeshRenderer>().sharedMaterial = CreateLitMaterial(new Color(0.9f, 0.25f, 0.2f), 0.4f);

            go.AddComponent<UnityEngine.AI.NavMeshAgent>();
            var h = go.AddComponent<Health>();
            h.maxHP = 60f;
            var ai = go.AddComponent<AI.DogAI>();
            ai.maxHP = 60f;
            return go;
        }

        static void CreateMarker(Transform root, string name, Vector3 pos, Color color, float scale)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(root, false);
            go.transform.position = pos + Vector3.up * (scale * 0.5f);
            go.transform.localScale = Vector3.one * scale;

            var col = go.GetComponent<Collider>();
            col.enabled = false; // 占位标记不参与物理与 NavMesh

            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = GetMarkerMaterial(color);
        }

        static readonly Dictionary<Color, Material> MarkerMaterials = new Dictionary<Color, Material>();

        static Material GetMarkerMaterial(Color color)
        {
            if (MarkerMaterials.TryGetValue(color, out var mat) && mat != null) return mat;
            mat = CreateLitMaterial(color, emission: 0.35f);
            MarkerMaterials[color] = mat;
            return mat;
        }

        /// <summary>HDRP 材质要设 _BaseColor / _EmissionColor，直接 material.color 写不到（属性名不同）。</summary>
        static Material CreateLitMaterial(Color color, float emission)
        {
            var shader = Shader.Find("HDRP/Lit");
            var mat = new Material(shader);
            mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_EmissiveColor"))
                mat.SetColor("_EmissiveColor", color * emission * 10f);
            if (mat.HasProperty("_Smoothness"))
                mat.SetFloat("_Smoothness", 0.2f);
            return mat;
        }
#endif
    }
}
