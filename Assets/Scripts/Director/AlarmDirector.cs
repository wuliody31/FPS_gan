using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using FPSGan.AI;
using FPSGan.Core;
using FPSGan.Gameplay;
using FPSGan.Objectives;

namespace FPSGan.Director
{
    /// <summary>
    /// relay 警报波次。数值来自 CombatConfig.alarm。
    ///
    /// 玩家第一次开始读某个 relay 时触发：
    ///   1. 预兆（tellSeconds）：HUD 警告 + 警报音；附近还没察觉的巡逻单位转为向 relay 搜索。
    ///   2. 预兆结束：从刷怪点刷出一波已经知道小队位置的敌人——狗和无人机混编，数量按已切 relay 数查表。
    ///   3. 已察觉的敌人合计威胁点（狗 2、无人机 3）超过上限时，多出来的排队，等场上有空位再补。
    ///   4. 安全阀：玩家血量见底或有队友倒下时，排队的增援先不刷（已经刷出来的不会消失）。
    ///   5. 这个 relay 一切断，还没刷出来的增援全部取消——硬撑着读完是结束这一波的办法。
    ///
    /// 公平规则沿用 SPEC §6.4：不在小队成员 spawnMinDistance 内刷、优先不在玩家视野内刷、
    /// 只刷怪不扣血。这是 M2b 的 AI Director 的前身——那时这里的"固定一波"会换成按压力值抽遭遇卡。
    /// </summary>
    public class AlarmDirector : MonoBehaviour
    {
        [Tooltip("数值来源，由 SceneBuilder 赋值；为空时用代码默认值")]
        public CombatConfig config;
        [Tooltip("刷怪点（来自 LevelConfig.enemySpawnPoints）")]
        public Vector3[] spawnPoints = new Vector3[0];
        [Tooltip("未激活的狗模板，刷怪时克隆它")]
        public GameObject dogTemplate;
        [Tooltip("未激活的无人机模板")]
        public GameObject droneTemplate;
        [Tooltip("未激活的精英模板。警报波次不刷精英（它是岗位上的脚本事件）；模板放在这里和另外两个一起管，自检从这里克隆")]
        public GameObject eliteTemplate;

        public static AlarmDirector Instance { get; private set; }
        /// <summary>(relay, 预兆秒数)</summary>
        public static event System.Action<RelayObjective, float> TellStarted;
        /// <summary>(relay, 这次刷出的数量)</summary>
        public static event System.Action<RelayObjective, int> WaveSpawned;

        public int WaveCount { get; private set; }
        public int DogsSpawned { get; private set; }
        public int DronesSpawned { get; private set; }
        /// <summary>还在排队的增援数量（狗 + 无人机）。</summary>
        public int Pending => pendingDogs + pendingDrones;
        /// <summary>预兆还剩多少秒；不在预兆中为 0。</summary>
        public float TellRemaining => Mathf.Max(0f, tellEndTime - Time.time);
        public RelayObjective ActiveRelay { get; private set; }
        /// <summary>威胁点上限的倍率：精英在场（已启动、还没退场）时是 eliteCapMultiplier（SPEC §6.2），否则 1。</summary>
        public float CapMultiplier => EliteAI.Engaged != null ? T.eliteCapMultiplier : 1f;
        /// <summary>当前生效的已察觉威胁点上限。</summary>
        public int ThreatCap => Mathf.Max(0, Mathf.RoundToInt(T.maxAwareThreat * CapMultiplier));

        AlarmTuning T => config != null ? config.alarm : AlarmTuning.Default;

        /// <summary>取消还在排队的增援（relay 切断时；测试里也用，免得它们在后面的探针里冒出来）。</summary>
        public void CancelPending() => pendingDogs = pendingDrones = 0;

        int pendingDogs, pendingDrones;
        float tellEndTime;
        float trickleTimer;
        Vector3 pendingFocus;
        int maxMembers;
        bool holding;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
            TellStarted = null;
            WaveSpawned = null;
        }

        void OnEnable()
        {
            Instance = this;
            RelayObjective.AlarmRaised += OnAlarm;
            RelayObjective.Completed += OnRelayCut;
        }

        void OnDisable()
        {
            RelayObjective.AlarmRaised -= OnAlarm;
            RelayObjective.Completed -= OnRelayCut;
            if (Instance == this) Instance = null;
        }

        void OnAlarm(RelayObjective relay)
        {
            // 拉响警报本身就结束潜行（哪怕一路没被发现）
            GameState.Instance?.NotifyDetected($"relay {relay.relayId} alarm");
            StartCoroutine(Wave(relay));
        }

        IEnumerator Wave(RelayObjective relay)
        {
            WaveCount++;
            int wave = WaveCount;
            ActiveRelay = relay;
            Vector3 focus = relay.transform.position;
            tellEndTime = Time.time + T.tellSeconds;

            // 巡逻变搜索：还没察觉的巡逻单位往出事的 relay 赶
            int investigating = 0;
            foreach (var e in EnemyRegistry.All.ToArray())
            {
                if (e == null || !e.IsAlive || !e.IsUnaware) continue;
                if (Flat(e.transform.position, focus) > T.investigateRadius) continue;
                e.Investigate(focus);
                investigating++;
            }

            Report($"[ALARM] wave {wave} at relay {relay.relayId}: tell {T.tellSeconds:F0} s, {investigating} patrol units investigating");
            TellStarted?.Invoke(relay, T.tellSeconds);

            yield return new WaitForSeconds(T.tellSeconds);

            var gs = GameState.Instance;
            if (gs == null || gs.IsOver) yield break;

            int wantDogs = Lookup(T.dogsByRelaysCut, gs.RelaysCut, 4);
            int wantDrones = Lookup(T.dronesByRelaysCut, gs.RelaysCut, 0);
            Spawn(wantDogs, wantDrones, focus, wave, out int dogs, out int drones);
            pendingDogs += wantDogs - dogs;
            pendingDrones += wantDrones - drones;
            pendingFocus = focus;

            Report($"[ALARM] wave {wave} spawned {dogs + drones}/{wantDogs + wantDrones} (dogs {dogs}/{wantDogs}, drones {drones}/{wantDrones}; " +
                   $"aware threat {EnemyRegistry.AwareThreatPoints()}/{ThreatCap}, pending {Pending})");
            WaveSpawned?.Invoke(relay, dogs + drones);
        }

        static int Lookup(int[] table, int relaysCut, int fallback) =>
            table != null && table.Length > 0 ? table[Mathf.Clamp(relaysCut, 0, table.Length - 1)] : fallback;

        void OnRelayCut(RelayObjective relay)
        {
            if (Pending <= 0) return;
            Report($"[ALARM] relay {relay.relayId} cut: {Pending} pending reinforcements cancelled");
            CancelPending();
        }

        /// <summary>玩家血量见底，或者小队里有人倒下了。</summary>
        bool SquadInTrouble()
        {
            if (SquadRegistry.Members.Count < maxMembers) return true;
            foreach (var m in SquadRegistry.Members)
                if (m != null && m.CompareTag("Player") && m.Normalized < T.holdReinforcementsBelowHP) return true;
            return false;
        }

        void Update()
        {
            maxMembers = Mathf.Max(maxMembers, SquadRegistry.Members.Count);

            // 排队的增援：每 2 s 看一次场上有没有空位
            if (Pending <= 0) return;
            var gs = GameState.Instance;
            if (gs == null || gs.IsOver) { CancelPending(); return; }

            trickleTimer -= Time.deltaTime;
            if (trickleTimer > 0f) return;
            trickleTimer = 2f;

            if (SquadInTrouble())
            {
                if (!holding) Report($"[ALARM] reinforcements held: squad in trouble (pending {Pending})");
                holding = true;
                return;
            }
            holding = false;

            Spawn(pendingDogs, pendingDrones, pendingFocus, WaveCount, out int dogs, out int drones);
            if (dogs + drones > 0)
            {
                pendingDogs -= dogs;
                pendingDrones -= drones;
                Report($"[ALARM] reinforcements +{dogs + drones} (dogs {dogs}, drones {drones}; " +
                       $"aware threat {EnemyRegistry.AwareThreatPoints()}/{ThreatCap}, pending {Pending})");
            }
        }

        /// <summary>
        /// 在 focus 附近的刷怪点刷出最多 wantDogs 只狗、wantDrones 架无人机，全部已察觉。
        /// 出场顺序是"两只狗、一架无人机"轮着来；每出一个都要在威胁点上限里放得下，放不下的留给调用方排队。
        /// </summary>
        void Spawn(int wantDogs, int wantDrones, Vector3 focus, int wave, out int dogs, out int drones)
        {
            dogs = drones = 0;
            var points = PickSpawnPoints(focus);
            if (points.Count == 0) return;

            var target = NearestMember(focus);
            int room = ThreatCap - EnemyRegistry.AwareThreatPoints();
            int total = wantDogs + wantDrones;
            int dogsLeft = wantDogs, dronesLeft = wantDrones;

            for (int i = 0; i < total; i++)
            {
                // 第 3、6、9… 个位置给无人机；哪一种没有了就全给另一种
                bool drone = dronesLeft > 0 && (dogsLeft == 0 || i % 3 == 2);
                if (drone) dronesLeft--; else dogsLeft--;

                int cost = drone ? T.droneThreat : T.dogThreat;
                if (cost > room) continue;

                // 轮流用不同的刷怪点，敌人才会从多个方向来
                Vector3 point = points[i % points.Count];
                bool made = drone ? SpawnDrone(point, focus, target, wave) : SpawnDog(point, focus, target, wave, wantDogs, dogs);
                if (!made) continue;
                room -= cost;
                if (drone) drones++; else dogs++;
            }
        }

        bool SpawnDog(Vector3 point, Vector3 focus, Health target, int wave, int groupSize, int groupIndex)
        {
            if (dogTemplate == null) return false;
            Vector2 jitter = Random.insideUnitCircle * 2f;
            Vector3 p = point + new Vector3(jitter.x, 0f, jitter.y);
            if (TooCloseToSquad(p)) p = point; // 抖动不能把刷怪位置推进最小距离以内
            if (!NavMesh.SamplePosition(p, out var hit, 4f, NavMesh.AllAreas)) return false;
            if (TooCloseToSquad(hit.position)) return false;

            var go = Instantiate(dogTemplate, hit.position + Vector3.up * 0.5f, LookAt(hit.position, focus), transform);
            go.name = $"Dog_w{wave}_{DogsSpawned}";
            var dog = go.GetComponent<DogAI>();
            dog.config = config;
            dog.groupSize = groupSize;
            dog.groupIndex = groupIndex;
            dog.patrolWaypoints = new Vector3[0];
            go.SetActive(true);
            dog.ForceAware(target, "alarm");
            DogsSpawned++;
            return true;
        }

        /// <summary>无人机从刷怪点的上空飞进来。</summary>
        bool SpawnDrone(Vector3 point, Vector3 focus, Health target, int wave)
        {
            if (droneTemplate == null) return false;
            if (TooCloseToSquad(point)) return false;
            var tuning = config != null ? config.drone : DroneTuning.Default;
            Vector3 p = new Vector3(point.x, Random.Range(tuning.orbitHeightMin, tuning.orbitHeightMax), point.z);

            var go = Instantiate(droneTemplate, p, LookAt(p, focus), transform);
            go.name = $"Drone_w{wave}_{DronesSpawned}";
            var drone = go.GetComponent<DroneAI>();
            drone.config = config;
            drone.patrolWaypoints = new Vector3[0];
            go.SetActive(true);
            drone.ForceAware(target, "alarm");
            DronesSpawned++;
            return true;
        }

        static Quaternion LookAt(Vector3 from, Vector3 to)
        {
            Vector3 look = to - from;
            look.y = 0f;
            return look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look) : Quaternion.identity;
        }

        /// <summary>
        /// 选刷怪点：离 focus 不太远、离每个小队成员都够远；优先选玩家看不见的，
        /// 实在没有再放宽到看得见的。返回值按离 focus 由近到远排，最多 3 个。
        /// </summary>
        List<Vector3> PickSpawnPoints(Vector3 focus)
        {
            var hidden = new List<Vector3>();
            var visible = new List<Vector3>();
            var cam = Camera.main;

            foreach (var p in spawnPoints)
            {
                if (Flat(p, focus) > T.spawnMaxDistanceFromRelay) continue;

                if (TooCloseToSquad(p)) continue;

                (SeenByCamera(cam, p) ? visible : hidden).Add(p);
            }

            var result = hidden.Count > 0 ? hidden : visible;
            result.Sort((a, b) => Flat(a, focus).CompareTo(Flat(b, focus)));
            if (result.Count > 3) result.RemoveRange(3, result.Count - 3);
            return result;
        }

        bool TooCloseToSquad(Vector3 p)
        {
            foreach (var m in SquadRegistry.Members)
            {
                if (m == null || m.IsDead) continue;
                if (Flat(p, m.transform.position) < T.spawnMinDistance) return true;
            }
            return false;
        }

        static bool SeenByCamera(Camera cam, Vector3 groundPoint)
        {
            if (cam == null) return false;
            Vector3 p = groundPoint + Vector3.up * 0.5f;
            Vector3 v = cam.WorldToViewportPoint(p);
            if (v.z <= 0f || v.x < 0f || v.x > 1f || v.y < 0f || v.y > 1f) return false;
            // 在画面里，再看有没有被场景挡住
            return !Physics.Linecast(cam.transform.position, p, out var hit, ~0, QueryTriggerInteraction.Ignore)
                   || hit.collider.GetComponentInParent<Health>() != null;
        }

        static Health NearestMember(Vector3 from)
        {
            Health best = null;
            float bestDist = float.MaxValue;
            foreach (var m in SquadRegistry.Members)
            {
                if (m == null || m.IsDead) continue;
                float d = Flat(from, m.transform.position);
                if (d < bestDist) { bestDist = d; best = m; }
            }
            return best;
        }

        static float Flat(Vector3 a, Vector3 b)
        {
            a.y = 0f; b.y = 0f;
            return Vector3.Distance(a, b);
        }

        static void Report(string line)
        {
            Debug.Log(line);
            AutoPlayBot.Instance?.AppendLine(line);
        }
    }
}
