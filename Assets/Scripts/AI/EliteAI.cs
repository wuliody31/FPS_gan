using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using FPSGan.Core;
using FPSGan.Gameplay;
using FPSGan.Objectives;

namespace FPSGan.AI
{
    /// <summary>
    /// 精英「破城者」（SPEC §7.3、§4.1）。数值全部来自 CombatConfig.elite。
    ///
    /// 平时休眠在岗位上；小队有人进入守卫点（relay C）wakeRadius 内、或者它挨了打，就启动。
    /// 启动后：慢慢转向目标（转得很慢，可以绕背），隔一段时间打一发迫击炮、召唤一次狗；血量过半后狂暴。
    ///
    /// 护甲：全身受到的伤害 ×0.5。背部散热口只在两种时候暴露（×2）：
    ///   开炮：从炮弹出膛前 ventLead 秒起共 ventWindow 秒，这段时间它站住不动、不转身；
    ///   被 EMP 命中：瘫痪 empVentTime 秒。
    /// 所以打法是绕到背后等它开炮，或者用 EMP 强行打开。
    ///
    /// 感知不看朝向、不看遮挡（炮是曲射的）；断电后感知距离大幅缩短，除非刚听到枪声。感知不到任何人就不开炮、不转身。
    /// relay C 切断时它若还活着：停炮，retreatDelay 秒后退场（不算击杀，没有战利品）。被击杀则掉战利品箱。
    /// 不占威胁点；它在场时，警报波次的威胁点上限乘 alarm.eliteCapMultiplier。
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent), typeof(Health))]
    public class EliteAI : MonoBehaviour, IEnemy, IEmpTarget, IDamageModifier
    {
        public enum EliteState { Dormant, Active, Stunned, Leaving, Gone, Dead }

        [Tooltip("数值来源，由 SceneBuilder 赋值；为空时用代码默认值")]
        public CombatConfig config;
        [Tooltip("守卫点（relay C 的位置）：小队有人进入它周围 wakeRadius 内就启动")]
        public Vector3 guardPoint;
        [Tooltip("未激活的狗模板，召唤时克隆它")]
        public GameObject dogTemplate;

        public static readonly List<EliteAI> All = new List<EliteAI>();
        public static event System.Action<EliteAI> Woke;
        public static event System.Action<EliteAI> Enraged;
        /// <summary>炮弹出膛（预警圈同时出现）。</summary>
        public static event System.Action<EliteAI> MortarFired;
        public static event System.Action<EliteAI> Died;
        /// <summary>退场（relay C 切断后）。</summary>
        public static event System.Action<EliteAI> Left;

        /// <summary>正在场上战斗的那只（已启动、没死、没开始退场）；没有则为 null。HUD 的 Boss 血条和威胁点上限读它。</summary>
        public static EliteAI Engaged
        {
            get
            {
                foreach (var e in All)
                    if (e != null && e.IsEngaged) return e;
                return null;
            }
        }

        public EliteState State { get; private set; } = EliteState.Dormant;
        public bool IsEngaged => State == EliteState.Active || State == EliteState.Stunned;
        public bool IsEnraged { get; private set; }
        public bool IsBracing { get; private set; }
        /// <summary>现在有没有感知到的目标。没有的话不开炮、不转身。</summary>
        public bool HasTarget => target != null;
        public Health Target => target;
        public bool VentExposed => IsAlive && Time.time < ventUntil;
        /// <summary>打在散热口碰撞体上的伤害倍率。</summary>
        public float VentMultiplier => VentExposed ? T.ventMultiplier : T.armorMultiplier;
        public int MortarsFired { get; private set; }
        public int Summons { get; private set; }
        public string WakeReason { get; private set; } = "";

        // ---- IEnemy ----
        public Health Health => health;
        public string Kind => "elite";
        public bool IsAlive => State != EliteState.Dead && State != EliteState.Gone;
        public bool IsUnaware => State == EliteState.Dormant;
        public float Suspicion => State == EliteState.Dormant ? 0f : 1f;
        public int ThreatPoints => 0;
        public Vector3 AimPoint => transform.position + Vector3.up * 1.6f;
        /// <summary>同伴的嚎叫叫不醒它：只有靠近守卫点或者打它才会启动。</summary>
        public void Alert(Health who, string reason) { }
        public void Investigate(Vector3 point) { }

        EliteTuning T => config != null ? config.elite : EliteTuning.Default;
        AlarmTuning Alarm => config != null ? config.alarm : AlarmTuning.Default;

        NavMeshAgent agent;
        Health health;
        Renderer eyeRenderer, ventRenderer;
        MaterialPropertyBlock mpb;
        GameState subscribedTo;

        Health target;
        Vector3 post;
        float retargetTimer;
        float mortarTimer, summonTimer;
        float braceEnd, launchAt;
        bool launched;
        float ventUntil;
        float stunUntil;
        float leaveAt;
        int summonSerial;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            All.Clear();
            Woke = null;
            Enraged = null;
            MortarFired = null;
            Died = null;
            Left = null;
        }

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            health = GetComponent<Health>();
            health.maxHP = T.maxHP;
            health.currentHP = T.maxHP;
            health.Damaged += OnDamaged;
            health.Died += OnDied;

            agent.speed = T.moveSpeed;
            agent.acceleration = 8f;
            agent.updateRotation = false; // 转身由自己控制：要慢
            agent.stoppingDistance = 1f;
            agent.radius = 1f;
            agent.height = 3.2f;
            agent.baseOffset = 0f;

            var eye = transform.Find("Eye");
            if (eye != null) eyeRenderer = eye.GetComponent<Renderer>();
            var vent = transform.Find("Vent");
            if (vent != null) ventRenderer = vent.GetComponent<Renderer>();
            mpb = new MaterialPropertyBlock();
            post = transform.position;
        }

        void OnEnable()
        {
            if (!IsAlive) return;
            if (!All.Contains(this)) All.Add(this);
            EnemyRegistry.Register(this);
        }

        void OnDisable()
        {
            All.Remove(this);
            EnemyRegistry.Unregister(this);
        }

        void Start()
        {
            // 在 Start 里订阅：Awake / OnEnable 时 GameState 可能还没初始化
            subscribedTo = GameState.Instance;
            if (subscribedTo != null) subscribedTo.RelayCut += OnRelayCut;
        }

        void OnDestroy()
        {
            if (subscribedTo != null) subscribedTo.RelayCut -= OnRelayCut;
        }

        /// <summary>reinforce_cancel（切断 C）：停炮，过一会儿退场。只认事件本身，不看 flag。</summary>
        void OnRelayCut(string relayId)
        {
            if (relayId == "C" && isActiveAndEnabled) Retreat();
        }

        bool OnMesh => agent.enabled && agent.isOnNavMesh;

        void Stop(bool stopped)
        {
            if (OnMesh) agent.isStopped = stopped;
        }

        void Update()
        {
            if (!IsAlive) return;
            float dt = Time.deltaTime;

            switch (State)
            {
                case EliteState.Dormant:
                    if (SquadNearGuardPoint()) Wake("proximity");
                    break;
                case EliteState.Active:
                    TickActive(dt);
                    break;
                case EliteState.Stunned:
                    if (Time.time >= stunUntil)
                    {
                        State = EliteState.Active;
                        mortarTimer = Mathf.Max(mortarTimer, 1.5f); // 刚缓过来不会立刻开炮
                    }
                    break;
                case EliteState.Leaving:
                    if (Time.time >= leaveAt) Leave();
                    break;
            }
            UpdateGlow();
        }

        // ---------- 启动 ----------

        bool SquadNearGuardPoint()
        {
            foreach (var m in SquadRegistry.Members)
            {
                if (m == null || m.IsDead) continue;
                if (FlatDistance(m.transform.position, guardPoint) <= T.wakeRadius) return true;
            }
            return false;
        }

        void Wake(string reason)
        {
            if (State != EliteState.Dormant) return;
            State = EliteState.Active;
            WakeReason = reason;
            mortarTimer = T.mortarFirstDelay;
            summonTimer = T.summonFirstDelay;
            GameState.Instance?.NotifyDetected($"{name} ({reason})");
            Report($"[ELITE] {name} woke ({reason}) hp={health.currentHP:F0}");
            Woke?.Invoke(this);
        }

        // ---------- 战斗 ----------

        void TickActive(float dt)
        {
            retargetTimer -= dt;
            if (retargetTimer <= 0f || (target != null && target.IsDead))
            {
                retargetTimer = 0.4f;
                target = PickTarget();
            }

            // 计时不因为摆架势而停：间隔是"两次开炮之间"，不是"收势之后再等"
            mortarTimer -= dt;
            summonTimer -= dt;

            if (IsBracing)
            {
                // 开炮的架势：站住、不转身，散热口开着
                Stop(true);
                if (!launched && Time.time >= launchAt) Launch();
                if (Time.time >= braceEnd) IsBracing = false;
                return;
            }

            if (target == null)
            {
                Stop(true); // 感知不到任何人：原地待着
                mortarTimer = Mathf.Max(mortarTimer, 1f); // 重新感知到之后至少过 1 s 才开炮
                return;
            }

            Face(target.transform.position, dt);
            Move();

            if (mortarTimer <= 0f) BeginMortar();
            else if (summonTimer <= 0f) Summon();
        }

        float PerceiveRadius()
        {
            var gs = GameState.Instance;
            if (gs != null && gs.Blackout && !SquadNoise.LoudHeardAt(transform.position, T.perceiveRadius, T.loudMemory))
                return T.blackoutPerceiveRadius;
            return T.perceiveRadius;
        }

        /// <summary>感知范围内：正在读 relay 的人优先（SPEC §7.3），其次最近的小队成员。</summary>
        Health PickTarget()
        {
            float range = PerceiveRadius();
            bool reading = false;
            foreach (var r in RelayObjective.All)
                if (r != null && r.IsInteracting) { reading = true; break; }

            Health best = null;
            float bestDist = float.MaxValue;
            foreach (var m in SquadRegistry.Members)
            {
                if (m == null || m.IsDead) continue;
                float d = FlatDistance(transform.position, m.transform.position);
                if (d > range) continue;
                if (reading && m.CompareTag("Player")) return m; // 读条的只能是玩家
                if (d < bestDist) { bestDist = d; best = m; }
            }
            return best;
        }

        void Move()
        {
            if (!OnMesh) return;
            Vector3 goal = target.transform.position;
            if (FlatDistance(transform.position, goal) <= T.holdDistance)
            {
                Stop(true);
                return;
            }
            // 不离岗位太远
            Vector3 fromPost = goal - post;
            fromPost.y = 0f;
            if (fromPost.magnitude > T.leashRadius) goal = post + fromPost.normalized * T.leashRadius;
            if (FlatDistance(transform.position, goal) < 1.5f)
            {
                Stop(true);
                return;
            }
            Stop(false);
            agent.SetDestination(goal);
        }

        void BeginMortar()
        {
            IsBracing = true;
            launched = false;
            float window = IsEnraged ? T.ventWindowEnraged : T.ventWindow;
            launchAt = Time.time + T.ventLead;
            braceEnd = Time.time + window;
            ventUntil = Mathf.Max(ventUntil, braceEnd);
            mortarTimer = IsEnraged ? T.mortarIntervalEnraged : T.mortarInterval;
            Stop(true);
        }

        void Launch()
        {
            launched = true;
            var aim = PickTarget() ?? target; // 出膛那一刻再选一次：有人开始读条就改打他
            if (aim == null || aim.IsDead) return;
            MortarShell.Spawn(aim.transform.position, T.mortarRadius, T.mortarDamage, T.mortarWarning, gameObject);
            MortarsFired++;
            MortarFired?.Invoke(this);
        }

        /// <summary>在身体两侧召唤狗，刷出来就已经知道小队在哪。不走威胁预算，但受硬上限约束（保护帧率和场面）。</summary>
        void Summon()
        {
            summonTimer = IsEnraged ? T.summonCooldownEnraged : T.summonCooldown;
            if (dogTemplate == null) return;

            int room = Alarm.maxAwareThreat - EnemyRegistry.AwareThreatPoints();
            int made = 0;
            for (int i = 0; i < T.summonCount; i++)
            {
                if (room < Alarm.dogThreat) break;
                Vector3 side = transform.right * (i % 2 == 0 ? 3f : -3f) + transform.forward * 1.5f;
                if (!NavMesh.SamplePosition(transform.position + side, out var hit, 4f, NavMesh.AllAreas)) continue;

                var go = Instantiate(dogTemplate, hit.position + Vector3.up * 0.5f, transform.rotation, transform.parent);
                go.name = $"Dog_elite_{summonSerial++}";
                var dog = go.GetComponent<DogAI>();
                dog.config = config;
                dog.groupSize = T.summonCount;
                dog.groupIndex = i;
                dog.patrolWaypoints = new Vector3[0];
                go.SetActive(true);
                dog.ForceAware(target, "summon");
                room -= Alarm.dogThreat;
                made++;
            }
            if (made > 0)
            {
                Summons++;
                Report($"[ELITE] {name} summoned {made} dogs");
            }
        }

        // ---------- 伤害、EMP、狂暴 ----------

        /// <summary>护甲：打在身体上的伤害倍率。散热口的碰撞体由 EliteVent 回答。</summary>
        public float DamageMultiplierFrom(GameObject attacker) => T.armorMultiplier;

        void OnDamaged(float dmg, float remaining)
        {
            if (!IsAlive || remaining <= 0f) return;
            if (State == EliteState.Dormant) Wake("hit");

            if (!IsEnraged && health.Normalized < T.enrageBelow)
            {
                IsEnraged = true;
                mortarTimer = Mathf.Min(mortarTimer, T.mortarIntervalEnraged);
                summonTimer = Mathf.Min(summonTimer, T.summonCooldownEnraged);
                Report($"[ELITE] {name} enraged at hp={health.currentHP:F0}");
                Enraged?.Invoke(this);
            }
        }

        /// <summary>EMP：打断当前动作（还没出膛的炮弹作废），瘫痪并暴露散热口。</summary>
        public void OnEmp(Vector3 center)
        {
            if (!IsAlive || State == EliteState.Leaving) return;
            if (State == EliteState.Dormant) Wake("emp");
            IsBracing = false;
            State = EliteState.Stunned;
            stunUntil = Time.time + T.empVentTime;
            ventUntil = Mathf.Max(ventUntil, stunUntil);
            Stop(true);
        }

        void OnDied()
        {
            if (!IsAlive) return;
            State = EliteState.Dead;
            IsBracing = false;
            All.Remove(this);
            EnemyRegistry.NotifyKilled(this);
            foreach (var col in GetComponentsInChildren<Collider>()) col.enabled = false;
            if (OnMesh) agent.isStopped = true;
            agent.enabled = false;

            Vector3 ground = transform.position;
            LootCrate.Spawn(ground + transform.forward * 1.5f, T.lootEmp, T.lootStims);
            Report($"[ELITE] {name} killed, loot dropped");
            Died?.Invoke(this);

            // 占位的死亡表现：前倾倒下、灯灭，过一会儿消失
            transform.rotation *= Quaternion.Euler(75f, 0f, 0f);
            SetGlow(eyeRenderer, Color.black);
            SetGlow(ventRenderer, Color.black);
            Destroy(gameObject, 4f);
        }

        // ---------- 退场 ----------

        /// <summary>relay C 切断：停炮，retreatDelay 秒后退场。</summary>
        public void Retreat()
        {
            if (!IsAlive || State == EliteState.Leaving) return;
            bool wasDormant = State == EliteState.Dormant;
            State = EliteState.Leaving;
            IsBracing = false;
            ventUntil = 0f;
            target = null;
            leaveAt = Time.time + T.retreatDelay;
            if (OnMesh)
            {
                agent.isStopped = false;
                agent.SetDestination(post);
            }
            if (!wasDormant) Report($"[ELITE] {name} retreating: relay C cut, leaves in {T.retreatDelay:F0} s (hp={health.currentHP:F0})");
        }

        void Leave()
        {
            State = EliteState.Gone;
            All.Remove(this);
            EnemyRegistry.Unregister(this); // 不是击杀：不触发 Killed
            Report($"[ELITE] {name} left the field");
            Left?.Invoke(this);
            ExplosionFlash.Spawn(AimPoint, 2.5f, new Color(0.4f, 0.7f, 1f) * 5f, 0.35f);
            Destroy(gameObject);
        }

        // ---------- 小工具 ----------

        void Face(Vector3 point, float dt)
        {
            Vector3 dir = point - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), T.turnRate * dt);
        }

        static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f; b.y = 0f;
            return Vector3.Distance(a, b);
        }

        static void Report(string line)
        {
            Debug.Log(line);
            AutoPlayBot.Instance?.AppendLine(line);
        }

        // ---------- 灯：状态提示 ----------

        static readonly int EmissiveId = Shader.PropertyToID("_EmissiveColor");
        static readonly Color DormantGlow = new Color(0.9f, 0.3f, 0.1f) * 0.4f;
        static readonly Color ActiveGlow = new Color(1f, 0.15f, 0.05f) * 6f;
        static readonly Color StunGlow = new Color(0.1f, 0.8f, 1f);
        static readonly Color VentGlow = new Color(1f, 0.55f, 0.05f);

        void UpdateGlow()
        {
            Color eye;
            switch (State)
            {
                case EliteState.Dormant: eye = DormantGlow; break;
                case EliteState.Stunned: eye = StunGlow * (8f + 5f * Mathf.Sin(Time.time * 18f)); break;
                case EliteState.Leaving: eye = DormantGlow * 2f; break;
                default: eye = IsEnraged ? ActiveGlow * (2f + Mathf.Sin(Time.time * 12f)) : ActiveGlow; break;
            }
            SetGlow(eyeRenderer, eye);
            // 散热口：暴露时亮橙色快闪，这就是"打这里"的信号。闪烁的低谷也要明显是亮的（×10 时看起来和没亮一样）
            SetGlow(ventRenderer, VentExposed ? VentGlow * (40f + 15f * Mathf.Sin(Time.time * 25f)) : Color.black);
        }

        void SetGlow(Renderer r, Color emissive)
        {
            if (r == null) return;
            r.GetPropertyBlock(mpb);
            mpb.SetColor(EmissiveId, emissive);
            r.SetPropertyBlock(mpb);
        }

        // ---------- 测试入口 ----------

        /// <summary>测试用：放到指定位置和朝向，岗位和守卫点也跟着改。</summary>
        public void DebugPlace(Vector3 position, Vector3 forward, Vector3 guard)
        {
            if (OnMesh)
            {
                agent.Warp(position);
                agent.ResetPath();
            }
            else transform.position = position;
            forward.y = 0f;
            if (forward.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(forward);
            post = transform.position;
            guardPoint = guard;
        }

        /// <summary>测试用：下一帧就开炮 / 召唤。</summary>
        public void DebugMortarNow() => mortarTimer = 0f;
        public void DebugSummonNow() { summonTimer = 0f; mortarTimer = Mathf.Max(mortarTimer, 1f); }
        /// <summary>测试用：把下一次召唤推迟到 seconds 秒之后（探针要自己决定什么时候召唤）。</summary>
        public void DebugDelaySummon(float seconds) => summonTimer = seconds;

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(guardPoint, T.wakeRadius);
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, T.perceiveRadius);
        }
    }
}
