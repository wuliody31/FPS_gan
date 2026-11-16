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
    ///   1. 预兆（tellSeconds）：HUD 警告 + 警报音；附近还没察觉的巡逻狗转为向 relay 搜索。
    ///   2. 预兆结束：从刷怪点刷出一波已经知道小队位置的狗，数量随已切 relay 数增加。
    ///   3. 场上的狗超过上限时，多出来的排队，等场上有空位再补。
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

        public static AlarmDirector Instance { get; private set; }
        /// <summary>(relay, 预兆秒数)</summary>
        public static event System.Action<RelayObjective, float> TellStarted;
        /// <summary>(relay, 这次刷出的数量)</summary>
        public static event System.Action<RelayObjective, int> WaveSpawned;

        public int WaveCount { get; private set; }
        public int DogsSpawned { get; private set; }
        public int Pending { get; private set; }
        /// <summary>预兆还剩多少秒；不在预兆中为 0。</summary>
        public float TellRemaining => Mathf.Max(0f, tellEndTime - Time.time);
        public RelayObjective ActiveRelay { get; private set; }

        AlarmTuning T => config != null ? config.alarm : AlarmTuning.Default;

        /// <summary>取消还在排队的增援（测试用：免得它们在后面的探针里冒出来）。</summary>
        public void CancelPending() => Pending = 0;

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

            // 巡逻变搜索：还没察觉的狗往出事的 relay 跑
            int investigating = 0;
            foreach (var dog in DogAI.All)
            {
                if (dog == null || !dog.IsUnaware) continue;
                if (Flat(dog.transform.position, focus) > T.investigateRadius) continue;
                dog.Investigate(focus);
                investigating++;
            }

            Report($"[ALARM] wave {wave} at relay {relay.relayId}: tell {T.tellSeconds:F0} s, {investigating} patrol dogs investigating");
            TellStarted?.Invoke(relay, T.tellSeconds);

            yield return new WaitForSeconds(T.tellSeconds);

            var gs = GameState.Instance;
            if (gs == null || gs.IsOver) yield break;

            int[] table = T.dogsByRelaysCut;
            int want = table != null && table.Length > 0 ? table[Mathf.Clamp(gs.RelaysCut, 0, table.Length - 1)] : 4;
            int spawned = SpawnDogs(want, focus, wave);
            Pending += want - spawned;
            pendingFocus = focus;

            Report($"[ALARM] wave {wave} spawned {spawned}/{want} (alive {DogAI.All.Count}/{T.maxAliveDogs}, pending {Pending})");
            WaveSpawned?.Invoke(relay, spawned);
        }

        void OnRelayCut(RelayObjective relay)
        {
            if (Pending <= 0) return;
            Report($"[ALARM] relay {relay.relayId} cut: {Pending} pending reinforcements cancelled");
            Pending = 0;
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
            if (gs == null || gs.IsOver) { Pending = 0; return; }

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

            int spawned = SpawnDogs(Pending, pendingFocus, WaveCount);
            if (spawned > 0)
            {
                Pending -= spawned;
                Report($"[ALARM] reinforcements +{spawned} (alive {DogAI.All.Count}/{T.maxAliveDogs}, pending {Pending})");
            }
        }

        /// <summary>在 focus 附近的刷怪点刷出最多 want 只已察觉的狗，受场上上限约束。返回实际刷出的数量。</summary>
        int SpawnDogs(int want, Vector3 focus, int wave)
        {
            if (dogTemplate == null) return 0;
            int room = T.maxAliveDogs - DogAI.All.Count;
            int count = Mathf.Min(want, room);
            if (count <= 0) return 0;

            var points = PickSpawnPoints(focus);
            if (points.Count == 0) return 0;

            var target = NearestMember(focus);
            int made = 0;
            for (int i = 0; i < count; i++)
            {
                // 轮流用不同的刷怪点，敌人才会从多个方向来
                Vector3 point = points[i % points.Count];
                Vector2 jitter = Random.insideUnitCircle * 2f;
                Vector3 p = point + new Vector3(jitter.x, 0f, jitter.y);
                if (TooCloseToSquad(p)) p = point; // 抖动不能把刷怪位置推进最小距离以内
                if (!NavMesh.SamplePosition(p, out var hit, 4f, NavMesh.AllAreas)) continue;
                if (TooCloseToSquad(hit.position)) continue;

                Vector3 look = focus - hit.position;
                look.y = 0f;
                var rot = look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look) : Quaternion.identity;
                var go = Instantiate(dogTemplate, hit.position + Vector3.up * 0.5f, rot, transform);
                go.name = $"Dog_w{wave}_{DogsSpawned}";
                var dog = go.GetComponent<DogAI>();
                dog.config = config;
                dog.groupSize = count;
                dog.groupIndex = i;
                dog.patrolWaypoints = new Vector3[0];
                go.SetActive(true);
                dog.ForceAware(target, "alarm");

                DogsSpawned++;
                made++;
            }
            return made;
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
