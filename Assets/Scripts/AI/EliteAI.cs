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
    /// 启动后一次只做一个动作，动作之间留一小段空档：
    ///   迫击炮  站住、散热口打开 → 炮弹出膛（预警圈）→ 落地。狂暴后一次三发：脚下、去路、另一名队员。
    ///   冲撞    目标在正前方的直线上 → 蓄力（地上一条红色通道，最后一小段锁定方向）→ 直线猛冲，撞到人就伤。
    ///           冲完过热（散热口暴露、不转身）；撞上墙、掩体、relay 的塔身或者油桶则眩晕更久（散热口暴露）。
    ///           所以对付它的办法是横着闪开，让它从身边冲过去，再打它的后背；或者把它引到墙上。
    ///   机炮    正面看得见目标 → 激光瞄准 → 一串可见弹道。瞄准点追人的速度有限：走着就甩得掉，站着读条的人全吃；掩体挡得住。
    ///   震地    有人在它身边赖着不走 → 以它为圆心的预警圈 → 落地。防止贴着后背白打。
    ///   召唤    在身体两侧叫出狗。
    ///
    /// 护甲：全身受到的伤害乘 armorMultiplier。背部散热口只在这些时候暴露（乘 ventMultiplier）：
    ///   开炮的架势、被 EMP 瘫痪、冲撞后的过热、撞墙后的眩晕。
    /// 转身很慢，所以绕到背后是可行的；它背对着的人既挨不到冲撞也挨不到机炮。
    ///
    /// 感知不看朝向、不看遮挡（炮是曲射的）；断电后感知距离大幅缩短，除非刚听到枪声。感知不到任何人就什么都不做。
    /// relay C 切断时它若还活着：停手，retreatDelay 秒后退场（不算击杀，没有战利品）。被击杀则掉战利品箱。
    /// 不占威胁点；它在场时，警报波次的威胁点上限乘 alarm.eliteCapMultiplier。
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent), typeof(Health))]
    public class EliteAI : MonoBehaviour, IEnemy, IEmpTarget, IDamageModifier
    {
        public enum EliteState { Dormant, Active, Stunned, Leaving, Gone, Dead }
        /// <summary>启动之后正在做的动作。None = 在转身 / 走位，随时可以开始下一个动作。</summary>
        public enum EliteAction { None, Mortar, ChargeWindup, Charging, Overheat, Cannon, Stomp }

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
        /// <summary>开始蓄力冲撞。</summary>
        public static event System.Action<EliteAI> ChargeStarted;
        /// <summary>冲撞结束：(精英, 是不是撞上了东西)。</summary>
        public static event System.Action<EliteAI, bool> ChargeEnded;
        /// <summary>机炮开始瞄准。</summary>
        public static event System.Action<EliteAI> CannonStarted;
        /// <summary>机炮打出一发。</summary>
        public static event System.Action<EliteAI> CannonFired;
        public static event System.Action<EliteAI> Stomped;

        /// <summary>本局累计（战报与自检用）。</summary>
        public static int ChargesTotal { get; private set; }
        public static int ChargeHitsTotal { get; private set; }
        public static int CrashesTotal { get; private set; }
        public static int CannonBurstsTotal { get; private set; }
        public static int StompsTotal { get; private set; }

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

        EliteState state = EliteState.Dormant;
        EliteAction action = EliteAction.None;
        public EliteState State
        {
            get => state;
            private set { if (state == value) return; state = value; Pose(); }
        }
        public EliteAction Action
        {
            get => action;
            private set { if (action == value) return; action = value; Pose(); }
        }

        /// <summary>外观的姿态：正在做动作时是动作名（Mortar / ChargeWindup / Charging / …），否则是状态名。美术没带 Animator 时什么都不做。</summary>
        void Pose()
        {
            if (visual != null) visual.Play(action != EliteAction.None ? action.ToString() : state.ToString());
        }
        public bool IsEngaged => State == EliteState.Active || State == EliteState.Stunned;
        public bool IsEnraged { get; private set; }
        /// <summary>正摆着开炮的架势。</summary>
        public bool IsBracing => Action == EliteAction.Mortar;
        /// <summary>现在有没有感知到的目标。没有的话什么都不做。</summary>
        public bool HasTarget => target != null;
        public Health Target => target;
        public bool VentExposed => IsAlive && Time.time < ventUntil;
        /// <summary>散热口为什么开着：mortar / emp / overheat / crash（HUD 的提示用）。</summary>
        public string VentReason { get; private set; } = "";
        /// <summary>打在散热口碰撞体上的伤害倍率。</summary>
        public float VentMultiplier => VentExposed ? T.ventMultiplier : T.armorMultiplier;
        /// <summary>冲撞的方向（蓄力的最后一段起锁定）。</summary>
        public Vector3 ChargeDirection => chargeDir;
        public int MortarsFired { get; private set; }
        public int Summons { get; private set; }
        public int Charges { get; private set; }
        public int Crashes { get; private set; }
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

        static readonly RaycastHit[] Hits = new RaycastHit[16];
        static readonly Collider[] Overlaps = new Collider[16];
        static readonly int UnlitColorId = Shader.PropertyToID("_UnlitColor");
        static Material laserMat, laneMat;

        NavMeshAgent agent;
        Health health;
        VisualRig visual;
        int eyeLamp, ventLamp;
        MaterialPropertyBlock mpb; // 冲撞通道那块地面标记用
        GameState subscribedTo;
        LineRenderer laser;
        Transform lane;
        Renderer laneRenderer;

        Health target;
        Vector3 post;
        float retargetTimer;
        float mortarTimer, summonTimer, chargeTimer, cannonTimer, stompTimer;
        float nextActionTime;
        float actionStart, actionEnd;
        float launchAt;
        bool launched;
        float ventUntil;
        float stunUntil;
        float leaveAt;
        int summonSerial;
        float lingerTime;

        Vector3 chargeDir = Vector3.forward;
        bool chargeLocked;
        float chargeTravelled;
        readonly HashSet<Health> chargeHit = new HashSet<Health>();

        Health cannonTarget;
        Vector3 cannonAim;
        int cannonShotsLeft;
        float nextCannonShot;

        Vector3 lastTargetPos;
        Health lastTarget;
        Vector3 targetVelocity;

        bool chargeEnabled = true, cannonEnabled = true, stompEnabled = true, salvoEnabled = true;

        bool lastBulletEnabled = true;
        bool lastBulletTried;     // 这只精英已经触发过一次（一只只触发一次）
        float lastBulletFloor;    // 触发时血量停在哪

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            All.Clear();
            Woke = null;
            Enraged = null;
            MortarFired = null;
            Died = null;
            Left = null;
            ChargeStarted = null;
            ChargeEnded = null;
            CannonStarted = null;
            CannonFired = null;
            Stomped = null;
            ChargesTotal = ChargeHitsTotal = CrashesTotal = CannonBurstsTotal = StompsTotal = 0;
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

            visual = VisualRig.Of(this);
            eyeLamp = visual.Index(VisualIds.Eye);
            ventLamp = visual.Index(VisualIds.Vent);
            mpb = new MaterialPropertyBlock();
            post = transform.position;

            // 机炮的瞄准激光：运行时才建，不存进场景
            if (laserMat == null)
            {
                laserMat = new Material(Shader.Find("HDRP/Unlit")) { hideFlags = HideFlags.DontSave };
                if (laserMat.HasProperty(UnlitColorId)) laserMat.SetColor(UnlitColorId, new Color(1f, 0.1f, 0.05f) * 3f);
            }
            var lg = new GameObject("CannonLaser");
            lg.transform.SetParent(transform, false);
            laser = lg.AddComponent<LineRenderer>();
            laser.sharedMaterial = laserMat;
            laser.startWidth = 0.06f;
            laser.endWidth = 0.06f;
            laser.useWorldSpace = true;
            laser.positionCount = 2;
            laser.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            laser.receiveShadows = false;
            laser.enabled = false;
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
            ShowLane(false);
            // 它被直接拿掉了（测试清场）而那一发还没打：把枪还给玩家。整个场景在卸载时不管，新一局会 Reset
            if (AwaitingLastBullet && gameObject.scene.isLoaded) LastBullet.Cancel();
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
            if (lane != null) Destroy(lane.gameObject);
        }

        /// <summary>reinforce_cancel（切断 C）：停手，过一会儿退场。只认事件本身，不看 flag。</summary>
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
                        nextActionTime = Mathf.Max(nextActionTime, Time.time + ActionGap);
                    }
                    break;
                case EliteState.Leaving:
                    if (Time.time >= leaveAt) Leave();
                    break;
            }
            UpdateLaser();
            UpdateGlow();
        }

        // ---------- 启动 ----------

        bool SquadNearGuardPoint()
        {
            foreach (var m in SquadRegistry.Members)
            {
                if (m == null || m.IsOut) continue;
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
            chargeTimer = T.chargeFirstDelay;
            cannonTimer = T.cannonFirstDelay;
            stompTimer = 0f;
            GameState.Instance?.NotifyDetected($"{name} ({reason})");
            Report($"[ELITE] {name} woke ({reason}) hp={health.currentHP:F0}");
            Woke?.Invoke(this);
        }

        // ---------- 战斗：一次一个动作 ----------

        float ActionGap => IsEnraged ? T.actionGapEnraged : T.actionGap;

        void TickActive(float dt)
        {
            retargetTimer -= dt;
            if (retargetTimer <= 0f || (target != null && target.IsOut))
            {
                retargetTimer = 0.4f;
                target = PickTarget();
            }
            TrackTargetVelocity(dt);

            // 计时不因为正在做动作而停：间隔是"两次之间"，不是"收势之后再等"
            mortarTimer -= dt;
            summonTimer -= dt;
            chargeTimer -= dt;
            cannonTimer -= dt;
            stompTimer -= dt;
            TickLinger(dt);

            switch (Action)
            {
                case EliteAction.Mortar: TickMortar(); return;
                case EliteAction.ChargeWindup: TickChargeWindup(dt); return;
                case EliteAction.Charging: TickCharging(dt); return;
                case EliteAction.Cannon: TickCannon(dt); return;
                case EliteAction.Overheat:
                case EliteAction.Stomp:
                    Stop(true); // 站住、不转身
                    if (Time.time >= actionEnd) EndAction();
                    return;
            }

            if (target == null)
            {
                Stop(true); // 感知不到任何人：原地待着
                mortarTimer = Mathf.Max(mortarTimer, 1f); // 重新感知到之后至少过 1 s 才开炮
                return;
            }

            Face(target.transform.position, dt, T.turnRate);
            Move();

            if (Time.time < nextActionTime) return;
            if (stompEnabled && stompTimer <= 0f && lingerTime >= T.stompLinger) BeginStomp();
            else if (mortarTimer <= 0f) BeginMortar();
            else if (chargeEnabled && chargeTimer <= 0f && CanCharge()) BeginCharge();
            else if (cannonEnabled && cannonTimer <= 0f && CanCannon()) BeginCannon();
            else if (summonTimer <= 0f) Summon();
        }

        void EndAction()
        {
            Action = EliteAction.None;
            nextActionTime = Time.time + ActionGap;
            ShowLane(false);
        }

        /// <summary>中途被打断（EMP、退场、死亡）：收掉当前动作的所有表现，不留空档计时。</summary>
        void CancelAction()
        {
            if (Action == EliteAction.ChargeWindup || Action == EliteAction.Charging) ChargeEnded?.Invoke(this, false);
            Action = EliteAction.None;
            ShowLane(false);
            laser.enabled = false;
        }

        /// <summary>感知 m 的距离。断电后缩得很短，除非刚听到枪声，或者 m 身上有光（开着手电 / 站在光圈里）。</summary>
        float PerceiveRadius(Health m)
        {
            if (SquadLight.IsLit(m.transform.position)) return T.perceiveRadius; // 没断电时一律算有光
            if (SquadNoise.LoudHeardAt(transform.position, T.perceiveRadius, T.loudMemory)) return T.perceiveRadius;
            return T.blackoutPerceiveRadius;
        }

        /// <summary>感知范围内：正在读 relay 的人优先（SPEC §7.3），其次最近的小队成员。</summary>
        Health PickTarget()
        {
            bool reading = false;
            foreach (var r in RelayObjective.All)
                if (r != null && r.IsInteracting) { reading = true; break; }

            Health best = null;
            float bestDist = float.MaxValue;
            foreach (var m in SquadRegistry.Members)
            {
                if (m == null || m.IsOut) continue;
                float d = FlatDistance(transform.position, m.transform.position);
                if (d > PerceiveRadius(m)) continue;
                if (reading && m.CompareTag("Player")) return m; // 读条的只能是玩家
                if (d < bestDist) { bestDist = d; best = m; }
            }
            return best;
        }

        void TrackTargetVelocity(float dt)
        {
            if (target == null) { lastTarget = null; targetVelocity = Vector3.zero; return; }
            Vector3 p = target.transform.position;
            if (lastTarget == target && dt > 0f)
            {
                Vector3 v = (p - lastTargetPos) / dt;
                v.y = 0f;
                if (v.magnitude > 12f) v = Vector3.zero; // 传送，不是移动
                targetVelocity = Vector3.Lerp(targetVelocity, v, 0.35f);
            }
            else targetVelocity = Vector3.zero;
            lastTargetPos = p;
            lastTarget = target;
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

        // ---------- 迫击炮 ----------

        void BeginMortar()
        {
            Action = EliteAction.Mortar;
            launched = false;
            float window = IsEnraged ? T.ventWindowEnraged : T.ventWindow;
            launchAt = Time.time + T.ventLead;
            actionEnd = Time.time + window;
            OpenVent(actionEnd, "mortar");
            mortarTimer = IsEnraged ? T.mortarIntervalEnraged : T.mortarInterval;
            Stop(true);
        }

        void TickMortar()
        {
            // 开炮的架势：站住、不转身，散热口开着
            Stop(true);
            if (!launched && Time.time >= launchAt) Launch();
            if (Time.time >= actionEnd) EndAction();
        }

        void Launch()
        {
            launched = true;
            var aim = PickTarget() ?? target; // 出膛那一刻再选一次：有人开始读条就改打他
            if (aim == null || aim.IsOut) return;
            Vector3 at = aim.transform.position;
            Shell(at, 0f);

            if (IsEnraged && salvoEnabled)
            {
                // 狂暴三连炮。第二发打目标的去路（它站着就随便偏一侧）：直线跑会撞进去，得变向。
                Vector3 v = aim == target ? targetVelocity : Vector3.zero;
                Vector3 lead;
                if (v.magnitude > 1f) lead = v.normalized * T.salvoSpread;
                else
                {
                    Vector2 r = Random.insideUnitCircle.normalized;
                    lead = new Vector3(r.x, 0f, r.y) * T.salvoSpread;
                }
                Shell(at + lead, T.salvoStagger);

                // 第三发打另一名感知得到的队员；没有就打第二发的另一侧
                Health other = null;
                foreach (var m in SquadRegistry.Members)
                {
                    if (m == null || m.IsOut || m == aim) continue;
                    if (FlatDistance(transform.position, m.transform.position) > PerceiveRadius(m)) continue;
                    other = m;
                    break;
                }
                Shell(other != null ? other.transform.position : at - lead, T.salvoStagger * 2f);
            }
            MortarFired?.Invoke(this);
        }

        void Shell(Vector3 at, float extraFuse)
        {
            MortarShell.Spawn(at, T.mortarRadius, T.mortarDamage, T.mortarWarning + extraFuse, gameObject);
            MortarsFired++;
        }

        // ---------- 冲撞 ----------

        /// <summary>目标在正前方的直线上、距离合适，而且到目标之间没有东西挡着。</summary>
        bool CanCharge()
        {
            Vector3 to = target.transform.position - transform.position;
            to.y = 0f;
            float d = to.magnitude;
            if (d < T.chargeMinRange || d > T.chargeMaxRange) return false;
            if (Vector3.Angle(transform.forward, to) > T.chargeArcDeg) return false;
            // 只查到目标为止：目标身后有墙没关系——人闪开、它冲过头撞上去，那是人赚到的。
            // 目标身前有东西挡着就不冲：自己撞墙等于白送一个散热口窗口
            return !BlockedAhead(to / d, d);
        }

        /// <summary>前方 distance 米内有没有场景几何体（墙、掩体、relay 的塔身）。角色不算。</summary>
        bool BlockedAhead(Vector3 dir, float distance)
        {
            Vector3 origin = transform.position + Vector3.up * 1.3f;
            int n = Physics.SphereCastNonAlloc(origin, 0.7f, dir, Hits, distance, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = Hits[i].collider;
                if (c.transform.IsChildOf(transform)) continue;
                if (c.GetComponentInParent<Health>() != null) continue;
                return true;
            }
            return false;
        }

        void BeginCharge()
        {
            Action = EliteAction.ChargeWindup;
            actionStart = Time.time;
            chargeLocked = false;
            chargeTravelled = 0f;
            chargeHit.Clear();
            chargeTimer = IsEnraged ? T.chargeCooldownEnraged : T.chargeCooldown;
            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            chargeDir = fwd.sqrMagnitude > 0.001f ? fwd.normalized : Vector3.forward;
            Stop(true);
            Charges++;
            ChargesTotal++;
            ShowLane(true);
            ChargeStarted?.Invoke(this);
        }

        void TickChargeWindup(float dt)
        {
            Stop(true);
            float elapsed = Time.time - actionStart;
            if (!chargeLocked)
            {
                // 蓄力的前一段还在对准目标（比平时转得快）；最后 chargeLockLast 秒锁死方向——这之后闪开就撞不到
                if (target != null) Face(target.transform.position, dt, T.chargeTurnRate);
                Vector3 fwd = transform.forward;
                fwd.y = 0f;
                if (fwd.sqrMagnitude > 0.001f) chargeDir = fwd.normalized;
                if (elapsed >= T.chargeWindup - T.chargeLockLast)
                {
                    // 锁定的那一刻再看一眼：蓄力的这段时间目标躲到掩体后面去了，就收手，过一会儿再找机会
                    float reach = target != null ? FlatDistance(transform.position, target.transform.position) : 0f;
                    if (target == null || BlockedAhead(chargeDir, Mathf.Min(reach, T.chargeDistance)))
                    {
                        chargeTimer = T.chargeRetryDelay;
                        Charges--;
                        ChargesTotal--;
                        ChargeEnded?.Invoke(this, false);
                        EndAction();
                        return;
                    }
                    chargeLocked = true;
                }
            }
            UpdateLane();
            if (elapsed >= T.chargeWindup) Action = EliteAction.Charging;
        }

        void TickCharging(float dt)
        {
            float step = T.chargeSpeed * dt;
            Vector3 before = transform.position;

            // 撞上油桶：把它撞炸（爆炸会伤到自己），并且算撞停
            bool crashed = false;
            int n = Physics.OverlapSphereNonAlloc(before + Vector3.up + chargeDir, 1.5f, Overlaps, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var barrel = Overlaps[i].GetComponentInParent<ExplosiveBarrel>();
                if (barrel == null || barrel.Exploded) continue;
                barrel.GetComponent<Health>().TakeDamage(999f, barrel.transform.position, -chargeDir, gameObject);
                crashed = true;
            }

            if (!crashed) crashed = BlockedAhead(chargeDir, step + 0.9f);
            if (!crashed)
            {
                if (OnMesh) agent.Move(chargeDir * step); // 走 NavMesh：不会穿墙
                else transform.position += chargeDir * step;
                float moved = FlatDistance(before, transform.position);
                chargeTravelled += moved;
                if (moved < step * 0.4f) crashed = true; // NavMesh 的边：被墙脚、掩体或者地图边缘挡住了
            }

            // 撞人：整次冲撞每人只结算一次
            foreach (var m in SquadRegistry.Members.ToArray()) // 拷贝：被撞死的队友会从名单里退出
            {
                if (m == null || m.IsOut || chargeHit.Contains(m)) continue;
                if (FlatDistance(transform.position, m.transform.position) > T.chargeHitRadius) continue;
                chargeHit.Add(m);
                ChargeHitsTotal++;
                m.TakeDamage(T.chargeDamage, m.transform.position, chargeDir, gameObject);
            }

            if (crashed) Crash();
            else if (chargeTravelled >= T.chargeDistance) Overheat();
        }

        /// <summary>冲完了、没撞上东西：过热，站着不动、不转身，散热口暴露。它多半已经冲到目标身后，背对着目标。</summary>
        void Overheat()
        {
            ShowLane(false);
            Action = EliteAction.Overheat;
            actionEnd = Time.time + T.chargeOverheat;
            OpenVent(actionEnd, "overheat");
            Stop(true);
            ChargeEnded?.Invoke(this, false);
        }

        /// <summary>撞上了墙 / 掩体 / relay 的塔身 / 油桶：眩晕，散热口暴露。</summary>
        void Crash()
        {
            ShowLane(false);
            Action = EliteAction.None;
            State = EliteState.Stunned;
            stunUntil = Time.time + T.chargeCrashStun;
            OpenVent(stunUntil, "crash");
            Stop(true);
            Crashes++;
            CrashesTotal++;
            Report($"[ELITE] {name} crashed after {chargeTravelled:F0} m, stunned {T.chargeCrashStun:F1} s");
            ExplosionFlash.Spawn(AimPoint + chargeDir, 2.5f, new Color(1f, 0.8f, 0.4f) * 3f, 0.2f);
            ChargeEnded?.Invoke(this, true);
        }

        // ---------- 机炮 ----------

        Vector3 CannonMuzzle => transform.TransformPoint(new Vector3(0.55f, 2.85f, 1.2f));

        /// <summary>目标在正面的扇区里、够近、从炮口看得见。绕到它侧后就挨不到机炮。</summary>
        bool CanCannon()
        {
            Vector3 to = target.transform.position - transform.position;
            to.y = 0f;
            if (to.magnitude > T.cannonRange) return false;
            if (Vector3.Angle(transform.forward, to) > T.cannonArcDeg) return false;
            return EnemySense.CanSee(CannonMuzzle, target);
        }

        void BeginCannon()
        {
            Action = EliteAction.Cannon;
            actionStart = Time.time;
            cannonTimer = IsEnraged ? T.cannonCooldownEnraged : T.cannonCooldown;
            cannonTarget = target;
            cannonAim = EnemySense.Center(target);
            cannonShotsLeft = Mathf.Max(1, T.cannonShots);
            nextCannonShot = Time.time + T.cannonAimTime;
            Stop(true);
            CannonBurstsTotal++;
            CannonStarted?.Invoke(this);
        }

        void TickCannon(float dt)
        {
            Stop(true);
            if (cannonTarget == null || cannonTarget.IsOut) { EndAction(); return; }

            // 瞄准点追人的速度有限：走着就能把它甩在身后，站着读条的人全吃
            cannonAim = Vector3.MoveTowards(cannonAim, EnemySense.Center(cannonTarget), T.cannonTrackSpeed * dt);
            Face(cannonTarget.transform.position, dt, T.turnRate);

            if (cannonShotsLeft > 0)
            {
                if (Time.time < nextCannonShot) return;
                Vector3 origin = CannonMuzzle;
                Vector3 dir = Ballistics.Deviate(cannonAim - origin, T.cannonErrorDeg);
                EnemyBullet.Spawn(origin, dir * T.cannonBulletSpeed, T.cannonDamage, gameObject);
                cannonShotsLeft--;
                nextCannonShot = Time.time + T.cannonInterval;
                if (cannonShotsLeft == 0) actionEnd = Time.time + 0.3f;
                CannonFired?.Invoke(this);
            }
            else if (Time.time >= actionEnd) EndAction();
        }

        /// <summary>有没有哪只精英的机炮正瞄着 / 打着 who。from = 炮口位置。HUD 的提示和 bot 的横移用。</summary>
        public static bool CannonAimingAt(Health who, out Vector3 from)
        {
            from = Vector3.zero;
            if (who == null) return false;
            foreach (var e in All)
            {
                if (e == null || e.Action != EliteAction.Cannon || e.cannonTarget != who) continue;
                from = e.CannonMuzzle;
                return true;
            }
            return false;
        }

        // ---------- 震地 ----------

        /// <summary>有人在身边 stompTriggerRadius 内连续待了多久。</summary>
        void TickLinger(float dt)
        {
            bool close = false;
            foreach (var m in SquadRegistry.Members)
            {
                if (m == null || m.IsOut) continue;
                if (FlatDistance(m.transform.position, transform.position) > T.stompTriggerRadius) continue;
                close = true;
                break;
            }
            lingerTime = close ? lingerTime + dt : 0f;
        }

        void BeginStomp()
        {
            Action = EliteAction.Stomp;
            stompTimer = T.stompCooldown;
            lingerTime = 0f;
            actionEnd = Time.time + T.stompWarning + 0.3f;
            Stop(true);
            // 预警圈和落地结算复用迫击炮的那一套：队友和 bot 本来就会躲红圈
            MortarShell.Spawn(transform.position, T.stompRadius, T.stompDamage, T.stompWarning, gameObject);
            StompsTotal++;
            Stomped?.Invoke(this);
        }

        // ---------- 召唤 ----------

        /// <summary>在身体两侧召唤狗，刷出来就已经知道小队在哪。不走威胁预算，但受硬上限约束（保护帧率和场面）。</summary>
        void Summon()
        {
            summonTimer = IsEnraged ? T.summonCooldownEnraged : T.summonCooldown;
            nextActionTime = Time.time + 0.5f;
            if (dogTemplate == null) return;

            int room = Alarm.maxAwareThreat - EnemyRegistry.AwareThreatPoints();
            int made = 0;
            int count = IsEnraged ? T.summonCountEnraged : T.summonCount;
            for (int i = 0; i < count; i++)
            {
                if (room < Alarm.dogThreat) break;
                // 头两只在身体两侧靠前，第三只起刷在身后（左右错开），不和前两只叠在一起
                Vector3 side = i < 2 ? transform.right * (i == 0 ? 3f : -3f) + transform.forward * 1.5f
                    : transform.right * (i % 2 == 0 ? 1.5f : -1.5f) - transform.forward * 3f;
                if (!NavMesh.SamplePosition(transform.position + side, out var hit, 4f, NavMesh.AllAreas)) continue;

                var go = Instantiate(dogTemplate, hit.position + Vector3.up * 0.5f, transform.rotation, transform.parent);
                go.name = $"Dog_elite_{summonSerial++}";
                var dog = go.GetComponent<DogAI>();
                dog.config = config;
                dog.groupSize = count;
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

        void OpenVent(float until, string reason)
        {
            ventUntil = Mathf.Max(ventUntil, until);
            VentReason = reason;
        }

        void OnDamaged(float dmg, float remaining)
        {
            if (!IsAlive) return;

            // 最后一颗子弹进行中：血量冻在那条线上，谁打都不算数（Health 在这个回调之后才判断死没死）
            if (AwaitingLastBullet)
            {
                health.currentHP = lastBulletFloor;
                return;
            }
            // 血量掉到斩杀线（maxHP × lastBulletBelow）：停在那里（这一下打得再重也不会直接打死），开始"最后一颗子弹"。正在退场的不触发
            float floor = health.maxHP * T.lastBulletBelow;
            if (lastBulletEnabled && !lastBulletTried && T.lastBulletBelow > 0f && State != EliteState.Leaving && remaining <= floor)
            {
                lastBulletTried = true;
                lastBulletFloor = floor;
                health.currentHP = floor;
                if (State == EliteState.Dormant) Wake("hit");
                Enrage();
                BeginLastBullet();
                return;
            }

            if (remaining <= 0f) return;
            if (State == EliteState.Dormant) Wake("hit");
            if (health.Normalized < T.enrageBelow) Enrage();
        }

        void Enrage()
        {
            if (IsEnraged) return;
            IsEnraged = true;
            mortarTimer = Mathf.Min(mortarTimer, T.mortarIntervalEnraged);
            summonTimer = Mathf.Min(summonTimer, T.summonCooldownEnraged);
            chargeTimer = Mathf.Min(chargeTimer, T.chargeCooldownEnraged);
            cannonTimer = Mathf.Min(cannonTimer, T.cannonCooldownEnraged);
            Report($"[ELITE] {name} enraged at hp={health.currentHP:F0}");
            Enraged?.Invoke(this);
        }

        // ---------- 最后一颗子弹（规则写在 Gameplay/LastBullet.cs 的类注释里）----------

        /// <summary>"最后一颗子弹"正等着打向这只精英：血量冻住，别的伤害不算数。</summary>
        public bool AwaitingLastBullet => LastBullet.Active && LastBullet.Elite == this;

        /// <summary>手里的动作全部打断，踉跄 lastBulletStagger 秒、散热口大开，然后把那一发交给玩家。</summary>
        void BeginLastBullet()
        {
            CancelAction();
            State = EliteState.Stunned;
            stunUntil = Time.time + T.lastBulletStagger;
            OpenVent(stunUntil, "last bullet");
            Stop(true);
            Report($"[ELITE] {name} staggered at hp={health.currentHP:F0}: last bullet");
            LastBullet.Begin(this);
        }

        /// <summary>那一发打中了：当场停机（照常算击杀、掉战利品）。</summary>
        public void FinishOff()
        {
            if (IsAlive) health.Kill();
        }

        /// <summary>测试用：关掉 / 打开这只精英的"最后一颗子弹"（关掉之后和 v0.9.1 一样，血打光才死）。</summary>
        public void DebugLastBullet(bool enabled) => lastBulletEnabled = enabled;

        /// <summary>EMP：打断当前动作（还没出膛的炮弹作废、冲撞当场停下），瘫痪并暴露散热口。</summary>
        public void OnEmp(Vector3 center)
        {
            if (!IsAlive || State == EliteState.Leaving) return;
            if (State == EliteState.Dormant) Wake("emp");
            CancelAction();
            State = EliteState.Stunned;
            stunUntil = Time.time + T.empVentTime;
            OpenVent(stunUntil, "emp");
            Stop(true);
        }

        void OnDied()
        {
            if (!IsAlive) return;
            if (AwaitingLastBullet) LastBullet.Cancel(); // 不是被那一发打死的（测试里直接 Kill）
            CancelAction();
            State = EliteState.Dead;
            All.Remove(this);
            EnemyRegistry.NotifyKilled(this);
            foreach (var col in GetComponentsInChildren<Collider>()) col.enabled = false;
            if (OnMesh) agent.isStopped = true;
            agent.enabled = false;

            Vector3 ground = transform.position;
            LootCrate.Spawn(ground + transform.forward * 1.5f, T.lootEmp, T.lootBlink, T.lootStims);
            Report($"[ELITE] {name} killed, loot dropped (charges {Charges}, crashes {Crashes})");
            Died?.Invoke(this);

            // 占位的死亡表现：前倾倒下、灯灭，过一会儿消失。美术带了 Dead 动画的话，姿态归它管
            if (!visual.Has(nameof(EliteState.Dead))) transform.rotation *= Quaternion.Euler(75f, 0f, 0f);
            visual.Set(eyeLamp, Color.black);
            visual.Set(ventLamp, Color.black);
            Destroy(gameObject, 4f);
        }

        // ---------- 退场 ----------

        /// <summary>relay C 切断：停手，retreatDelay 秒后退场。</summary>
        public void Retreat()
        {
            if (!IsAlive || State == EliteState.Leaving) return;
            bool wasDormant = State == EliteState.Dormant;
            if (AwaitingLastBullet) LastBullet.Cancel(); // 它要走了：那一发作废，枪还给玩家
            CancelAction();
            State = EliteState.Leaving;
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

        // ---------- 给队友和 bot 的查询 ----------

        /// <summary>
        /// p 是不是站在某只精英正在蓄力 / 正在冲的通道里（两侧各加 margin 米）。
        /// 是的话 away 给出离开通道最近的方向（垂直于冲撞方向）。
        /// </summary>
        public static bool ChargeThreatens(Vector3 p, float margin, out Vector3 away)
        {
            away = Vector3.zero;
            foreach (var e in All)
            {
                if (e == null || (e.Action != EliteAction.ChargeWindup && e.Action != EliteAction.Charging)) continue;
                Vector3 rel = p - e.transform.position;
                rel.y = 0f;
                float along = Vector3.Dot(rel, e.chargeDir);
                float remaining = e.T.chargeDistance - e.chargeTravelled;
                if (along < -1f || along > remaining + 2f) continue;
                Vector3 lateral = rel - e.chargeDir * along;
                if (lateral.magnitude > e.T.chargeHitRadius + margin) continue;
                away = lateral.sqrMagnitude > 0.04f ? lateral.normalized : Vector3.Cross(Vector3.up, e.chargeDir);
                return true;
            }
            return false;
        }

        // ---------- 小工具 ----------

        void Face(Vector3 point, float dt, float rate)
        {
            Vector3 dir = point - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), rate * dt);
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

        // ---------- 冲撞通道、激光、灯：都是给玩家看的预警 ----------

        /// <summary>地上的一条红色通道：从脚下沿冲撞方向伸出去 chargeDistance 米。</summary>
        void ShowLane(bool on)
        {
            if (!on)
            {
                if (lane != null) lane.gameObject.SetActive(false);
                return;
            }
            if (lane == null)
            {
                if (laneMat == null) laneMat = new Material(Shader.Find("HDRP/Unlit")) { hideFlags = HideFlags.DontSave };
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "ChargeLane";
                var col = go.GetComponent<Collider>();
                col.enabled = false; // Destroy 要到帧末才生效，先关掉
                Destroy(col);
                laneRenderer = go.GetComponent<MeshRenderer>();
                laneRenderer.sharedMaterial = laneMat;
                laneRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lane = go.transform; // 不挂在自己身上：冲出去之后通道留在原地
            }
            lane.gameObject.SetActive(true);
            UpdateLane();
        }

        void UpdateLane()
        {
            if (lane == null || !lane.gameObject.activeSelf) return;
            float length = T.chargeDistance;
            lane.localScale = new Vector3(T.chargeHitRadius * 2f, 0.02f, length);
            lane.rotation = Quaternion.LookRotation(chargeDir);
            Vector3 origin = transform.position;
            origin.y = post.y;
            lane.position = origin + chargeDir * (length * 0.5f) + Vector3.up * 0.04f;

            // _UnlitColor 按伽马解释，0.75–1.1 是"看得出是红色"的范围（和迫击炮的预警圈同一个结论）。锁定之后更亮、闪得更快
            float k = chargeLocked ? 1.05f + 0.15f * Mathf.Sin(Time.time * 40f) : 0.7f + 0.15f * Mathf.Sin(Time.time * 14f);
            mpb.Clear();
            mpb.SetColor(UnlitColorId, new Color(0.9f, 0.1f, 0.04f) * k);
            laneRenderer.SetPropertyBlock(mpb);
        }

        void UpdateLaser()
        {
            bool on = State == EliteState.Active && Action == EliteAction.Cannon && cannonTarget != null;
            laser.enabled = on;
            if (!on) return;
            laser.SetPosition(0, CannonMuzzle);
            laser.SetPosition(1, cannonAim);
        }

        static readonly Color DormantGlow = new Color(0.9f, 0.3f, 0.1f) * 0.4f;
        static readonly Color ActiveGlow = new Color(1f, 0.15f, 0.05f) * 6f;
        static readonly Color StunGlow = new Color(0.1f, 0.8f, 1f);
        static readonly Color VentGlow = new Color(1f, 0.55f, 0.05f);
        static readonly Color ChargeGlow = new Color(1f, 0.9f, 0.8f);

        void UpdateGlow()
        {
            Color eye;
            if (State == EliteState.Dormant) eye = DormantGlow;
            else if (State == EliteState.Stunned) eye = StunGlow * (8f + 5f * Mathf.Sin(Time.time * 18f));
            else if (State == EliteState.Leaving) eye = DormantGlow * 2f;
            else if (Action == EliteAction.ChargeWindup || Action == EliteAction.Charging)
                eye = ChargeGlow * (30f + 20f * Mathf.Sin(Time.time * 30f)); // 蓄力 / 冲撞：头灯白热
            else eye = IsEnraged ? ActiveGlow * (2f + Mathf.Sin(Time.time * 12f)) : ActiveGlow;
            visual.Set(eyeLamp, eye);
            // 散热口：暴露时亮橙色快闪，这就是"打这里"的信号。闪烁的低谷也要明显是亮的（×10 时看起来和没亮一样）
            visual.Set(ventLamp, VentExposed ? VentGlow * (14f + 4f * Mathf.Sin(Time.time * 25f)) : Color.black); // 原来是 40 ± 15：站在它背后 3 m 时整个屏幕一片黄，看不见散热口在哪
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

        /// <summary>测试用：逐项开关新招式（迫击炮和召唤始终开着）。探针一次只看一样。</summary>
        public void DebugAbilities(bool charge, bool cannon, bool stomp, bool salvo)
        {
            chargeEnabled = charge;
            cannonEnabled = cannon;
            stompEnabled = stomp;
            salvoEnabled = salvo;
        }

        /// <summary>测试用：下一帧就开炮 / 召唤 / 冲撞 / 开机炮（条件满足的话）。</summary>
        public void DebugMortarNow() { mortarTimer = 0f; nextActionTime = 0f; }
        public void DebugSummonNow() { summonTimer = 0f; nextActionTime = 0f; mortarTimer = Mathf.Max(mortarTimer, 1f); }
        public void DebugChargeNow() { chargeTimer = 0f; nextActionTime = 0f; mortarTimer = Mathf.Max(mortarTimer, 8f); }
        public void DebugCannonNow() { cannonTimer = 0f; nextActionTime = 0f; mortarTimer = Mathf.Max(mortarTimer, 6f); }
        /// <summary>测试用：把下一次召唤 / 开炮推迟到 seconds 秒之后（探针要自己决定什么时候触发）。</summary>
        public void DebugDelaySummon(float seconds) => summonTimer = seconds;
        public void DebugDelayMortar(float seconds) => mortarTimer = seconds;

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(guardPoint, T.wakeRadius);
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, T.perceiveRadius);
        }
    }
}
