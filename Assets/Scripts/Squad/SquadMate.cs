using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using FPSGan.AI;
using FPSGan.Core;
using FPSGan.Gameplay;
using FPSGan.Objectives;

namespace FPSGan.Squad
{
    /// <summary>
    /// 队友（SPEC §5.2–§5.4）：突击位（数值在 CombatConfig.mate）和支援位（CombatConfig.support）是同一个组件，role 不同。
    /// 站在哪由小队指令（SquadOrders，四个模式的完整规则写在那个类的注释里）决定：
    ///   跟随   待在队长身边 followRadius 的圈里，交战时也不出圈（够不着的目标挪到圈边上打）；出了圈先归队，边走边打。没目标时站在队长身后两侧。
    ///   保护   圈大一些（protectRadius），只清小怪：狗 / 无人机 / 枪兵里离队长最近的那个；不打精英。
    ///   坚守   先走到坚守点附近的掩护位，到位之后才追击，而且不离开坚守点 holdLeash 以外。
    ///   掩护   不是指令：指令是"跟随"、而玩家正在读 relay 时，自己占住 relay 周围的掩护位，读完回到跟随。
    ///   协助   走到 relay 旁边帮忙读条，期间不开火。
    /// 指令一来（SquadOrders.Serial 变了）当帧就重新决定去哪、打谁，不等例行扫描。
    /// 精英在场时不站桩（v0.9.2）：被它的机炮点名就横着走；离它不到 eliteKeepAway 就往外退；正在打它时每隔一会儿横着挪一步。
    /// 这些走位都不出当前指令允许的范围（跟随 / 保护的圈、坚守的追击距离）。
    /// 打谁：集火指令指定的目标优先（够得着的话）；否则最近的已察觉敌人，精英排在最后。不打还没察觉的敌人。
    /// HP 归零先倒地（躺着等人扶，流血归 Downable 管）；有人倒地时，离得最近的那名队友会去扶。
    /// 流血流完才算阵亡，阵亡后在下一次切断 relay 时重新部署（SPEC §5.4）。玩家开补给箱时回血。撤退重整还没做。
    ///
    /// 队友输出刻意低于玩家：有瞄准误差与反应延迟，子弹也打不出硬直。
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent), typeof(Health))]
    public class SquadMate : MonoBehaviour
    {
        public enum MateRole { Assault, Support }
        public enum MateState { Follow, Combat, Hold, Cover, Assist, Revive, Downed, Rally, Protect }

        [Tooltip("数值来源，由 SceneBuilder 赋值；为空时用代码默认值")]
        public CombatConfig config;
        [Tooltip("突击位用 CombatConfig.mate，支援位用 CombatConfig.support")]
        public MateRole role = MateRole.Assault;
        [Tooltip("身上的手电（聚光灯），由 SceneBuilder 赋值；跟着队长的手电一起开关")]
        public Light beam;

        /// <summary>场景里所有的队友，阵亡的、被禁用的也在里面。</summary>
        public static readonly List<SquadMate> All = new List<SquadMate>();
        public static event System.Action<SquadMate> Fired;
        public static event System.Action<SquadMate> Redeployed;

        /// <summary>
        /// 逻辑根（胶囊碰撞体的中心）离地多高。v0.9.4 里根是一个缩放成 (0.65, 0.9, 0.65) 的胶囊，NavMeshAgent 的 baseOffset 写的是 0.9，
        /// 被 y 缩放乘过之后实际是 0.81（自检 bodies 那一行量的）；根不缩放之后直接写实际值，身体的位置才和原来一样。
        /// </summary>
        public const float CenterHeight = 0.81f;

        MateState state = MateState.Follow;
        public MateState State
        {
            get => state;
            private set
            {
                if (state == value) return;
                state = value;
                if (visual != null) visual.Play(value.ToString());
            }
        }
        public IEnemy Target { get; private set; }
        public Transform Leader { get; private set; }
        public string RoleName => role == MateRole.Support ? "支援位" : "突击位";

        /// <summary>坚守 / 掩护 / 协助时要站的位置，和现在是不是已经站到了。跟随时没有意义。</summary>
        public Vector3 Post { get; private set; }
        public bool AtPost { get; private set; }
        /// <summary>Post 是不是一个真的掩护位（LevelConfig.coverPoints）；false = 附近没有掩护位，站在中心点旁边凑合。</summary>
        public bool PostIsCover { get; private set; }

        /// <summary>诊断用：开火次数、命中敌人次数、最后一次射线打到了什么。</summary>
        public int ShotsFired { get; private set; }
        public int ShotsHit { get; private set; }
        public string LastHitName { get; private set; } = "-";

        MateTuning T
        {
            get
            {
                if (role == MateRole.Support) return config != null ? config.support : SupportTuning.Default;
                return config != null ? config.mate : MateTuning.Default;
            }
        }

        SquadTuning S => config != null ? config.squad : SquadTuning.Default;

        /// <summary>分掩护位 / 站位用：每名队友一个号，不会挤到同一个位子上。</summary>
        int Slot => role == MateRole.Support ? 1 : 0;

        const float PostReach = 1.2f;   // 离 Post 这么近算站到了
        const float FocusReach = 1.3f;  // 集火目标在 射程 × 这个数 以内才去打它，更远的够不着，照常打身边的

        NavMeshAgent agent;
        Health health;
        float nextShotTime;
        float acquiredAt;
        float scanTimer;
        int burstShots;
        float sidestepUntil;
        float sidestepSign = 1f;

        MateState mode = MateState.Follow; // 站位方式：Follow / Protect / Hold / Cover / Assist（Combat、Rally 只是 Follow / Protect 下的显示状态）
        Vector3 postCenter;
        RelayObjective postRelay;
        bool postReached;        // 坚守：这个位置到过没有。没到过之前不追击、也不就地站住打

        int seenSerial;          // 上一次照办的是第几条指令（SquadOrders.Serial）
        bool returning;          // 跟随 / 保护：出了圈，正在往回赶
        bool formationMoving;    // 没目标时：正在走向队长身后的位置
        bool pointedOut;         // 现在的目标是队长点名的（集火）
        float quickShotReadyAt;  // "点名之后不等点射间歇"下一次能用的时间
        float shuffleAt;         // 打精英时下一次横向挪位的时间
        float shuffleSign = 1f;  // 往哪一侧挪：两名队友相反，慢慢分到它两侧
        Vector3 shuffleGoal;
        bool cannonDodging;      // 正在躲精英的机炮
        float dodgeSign = 1f;

        Collider leaderBody;
        PlayerMotor leaderMotor;
        Downable patient;        // 我正要去扶的人
        float reviveWaitSince;
        bool lying;
        float standYaw;
        VisualRig visual;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            All.Clear();
            Fired = null;
            Redeployed = null;
        }

        void Awake()
        {
            if (!All.Contains(this)) All.Add(this);
            agent = GetComponent<NavMeshAgent>();
            health = GetComponent<Health>();
            health.maxHP = T.maxHP;
            health.currentHP = T.maxHP;
            health.Died += Die;
            health.Downed += GoDown;
            health.Revived += GetUp;
            // 根不缩放，尺寸全部显式写：和 v0.9.4 里被根的缩放乘过之后的实际值一样（半径 0.5 × 0.65、高 2 × 0.9）
            agent.radius = 0.325f;
            agent.height = 1.8f;
            agent.baseOffset = CenterHeight;
            visual = VisualRig.Of(this);
        }

        void OnEnable()
        {
            SquadRegistry.Register(GetComponent<Health>());
            PassThroughLeader(); // 物体被关掉再打开之后，忽略碰撞的设置会丢
            seenSerial = SquadOrders.Serial; // 不在场的时候下过的指令不追认（上一局的、阵亡期间的）：回来之后按现在的指令照常站位
        }

        void OnDisable() => SquadRegistry.Unregister(GetComponent<Health>());

        /// <summary>
        /// 队长不会被队友的身体挡住：两名队友并排停在门口、或者有人倒在窄道里的时候，能把路堵死（bot 在配电室南门口就这样卡住过）。
        /// 只是走得过去——子弹照样打得到队友，队友之间也照样互相避让。
        /// </summary>
        void PassThroughLeader()
        {
            if (leaderBody == null) return;
            foreach (var c in GetComponentsInChildren<Collider>())
                Physics.IgnoreCollision(leaderBody, c, true);
        }

        void Start()
        {
            var p = GameObject.FindGameObjectWithTag("Player");
            if (p != null)
            {
                Leader = p.transform;
                leaderBody = p.GetComponent<CharacterController>();
                leaderMotor = p.GetComponent<PlayerMotor>();
                if (leaderMotor != null) leaderMotor.BodyReset += PassThroughLeader;
                PassThroughLeader();
            }
            agent.speed = T.moveSpeed;
            agent.stoppingDistance = 0.3f;
            shuffleSign = Slot == 0 ? 1f : -1f;
            shuffleGoal = transform.position;

            // 这两个订阅不随 enabled 开关：阵亡后组件是禁用的，但还要听得到"relay 切断了"
            if (GameState.Instance != null) GameState.Instance.RelayCut += OnRelayCut;
            SupplyCrate.Opened += OnSupplyOpened;
        }

        void OnDestroy()
        {
            All.Remove(this);
            if (leaderMotor != null) leaderMotor.BodyReset -= PassThroughLeader;
            if (GameState.Instance != null) GameState.Instance.RelayCut -= OnRelayCut;
            SupplyCrate.Opened -= OnSupplyOpened;
        }

        /// <summary>SPEC §5.4：阵亡的队友在下一次切断 relay 时，在该 relay 旁重新部署。</summary>
        void OnRelayCut(string relayId)
        {
            if (!health.IsDead) return;

            Vector3 pos = Leader != null ? Leader.position : transform.position;
            foreach (var r in RelayObjective.All)
                if (r != null && r.relayId == relayId) pos = r.transform.position;
            if (Leader != null)
            {
                // 落在 relay 朝队长方向 2 m 处，别和 relay 的塔身重叠；两个人错开一点
                Vector3 toLeader = Leader.position - pos;
                toLeader.y = 0f;
                if (toLeader.sqrMagnitude > 0.01f)
                    pos += toLeader.normalized * 2f + Vector3.Cross(Vector3.up, toLeader.normalized) * (Slot == 0 ? -0.8f : 0.8f);
            }
            if (NavMesh.SamplePosition(pos, out var hit, 6f, NavMesh.AllAreas)) pos = hit.position;

            Redeploy(pos);
            Debug.Log($"[SQUAD] {name} redeployed at relay {relayId}, hp={health.currentHP:F0}");
        }

        /// <summary>把阵亡的队友在 pos 重新部署：血量为上限的 redeployHealthFraction，回到跟随状态。</summary>
        public void Redeploy(Vector3 pos)
        {
            if (!health.IsDead) return;
            lying = false;
            transform.rotation = Quaternion.identity;
            agent.enabled = true;
            agent.updateRotation = true;
            agent.Warp(pos);
            health.Revive(T.maxHP * T.redeployHealthFraction);
            Target = null;
            State = MateState.Follow;
            mode = MateState.Follow;
            AtPost = false;
            enabled = true; // OnEnable 会把它重新登记进小队
            Redeployed?.Invoke(this);
        }

        void OnSupplyOpened(SupplyCrate crate)
        {
            if (!health.IsDead) health.Heal(T.supplyHeal);
        }

        bool OnMesh => agent.enabled && agent.isOnNavMesh;

        /// <summary>这名队友是不是正在 relay 旁边帮忙读条（指令是"协助"、人活着、已经走到跟前）。</summary>
        public bool IsAssisting(RelayObjective relay)
        {
            if (relay == null || !isActiveAndEnabled || health.IsOut) return false;
            if (SquadOrders.Current != SquadOrder.Assist || SquadOrders.AssistRelay != relay) return false;
            return Flat(transform.position, relay.transform.position) <= S.assistRadius;
        }

        void Update()
        {
            // 手电跟着队长开关（SPEC §5.2：队友使用手电，灯光计入暴露规则）；亮度和队长的手电用同一个数
            if (beam != null)
            {
                beam.enabled = SquadLight.FlashlightOn && !health.IsOut;
                float intensity = config != null ? config.player.flashlightIntensity : PlayerTuning.Default.flashlightIntensity;
                if (beam.intensity != intensity) beam.intensity = intensity;
            }

            if (health.IsDead || Leader == null) return;
            if (health.IsDowned)
            {
                State = MateState.Downed;
                return;
            }
            if (!OnMesh) return;

            // 起步 / 转身的快慢跟着配置走（Play 途中改资产立即生效）
            if (agent.acceleration != S.mateAcceleration) agent.acceleration = S.mateAcceleration;
            if (agent.angularSpeed != S.mateTurnSpeed) agent.angularSpeed = S.mateTurnSpeed;

            SquadOrders.Tick();
            if (SquadOrders.Serial != seenSerial) OnOrder();
            ResolvePost();

            scanTimer -= Time.deltaTime;
            if (scanTimer <= 0f || Gone(Target))
            {
                scanTimer = 0.3f;
                var next = PickTarget();
                if (next != Target)
                {
                    acquiredAt = Time.time; // 换目标要重新反应
                    pointedOut = SquadOrders.Current == SquadOrder.Focus && next != null && ReferenceEquals(next, SquadOrders.FocusTarget);
                    if (pointedOut && Time.time >= quickShotReadyAt)
                    {
                        // 队长点了名：不用自己再认一遍，手里的点射间歇也不等了
                        quickShotReadyAt = Time.time + S.orderReactionCooldown;
                        nextShotTime = Mathf.Min(nextShotTime, Time.time + S.orderReaction);
                    }
                }
                Target = next;
            }

            // 站在迫击炮预警圈里：别的都先放下，走出去
            if (MortarShell.Threatens(transform.position, 1f, out var shellCenter, out float shellRadius))
            {
                Vector3 away = transform.position - shellCenter;
                away.y = 0f;
                if (away.sqrMagnitude < 0.01f) away = -transform.forward;
                agent.isStopped = false;
                agent.SetDestination(shellCenter + away.normalized * (shellRadius + 2.5f));
                return;
            }

            // 站在精英的冲撞通道里：横着让开
            if (EliteAI.ChargeThreatens(transform.position, 1.5f, out var laneAway))
            {
                agent.isStopped = false;
                agent.SetDestination(transform.position + laneAway * 4f);
                return;
            }

            // 被精英的机炮点名、被枪兵瞄着、被无人机盯上：横着走，一直走到它打完。
            // 它们的子弹只做一部分预判——站着不动基本全中，走着的大多落空。协助的人照样不开火
            if (EliteAI.CannonAimingAt(health, out var shooter) || AimedAtBy(out shooter))
            {
                StrafeFrom(shooter);
                if (mode != MateState.Assist && !Gone(Target)) TryShoot(Vector3.Distance(transform.position, Target.AimPoint));
                return;
            }
            cannonDodging = false;

            if (TickRevive()) return;

            switch (mode)
            {
                case MateState.Assist:
                    TickAssist();
                    break;
                case MateState.Hold:
                    TickPost(S.holdLeash);
                    break;
                case MateState.Cover:
                    TickPost(0f);
                    break;
                case MateState.Protect:
                    TickEscort(S.protectRadius);
                    break;
                default:
                    TickEscort(S.followRadius);
                    break;
            }
        }

        /// <summary>
        /// 队长刚下了一条指令（或者游戏把指令收回到"跟随"）：当帧就重新看一遍该打谁，不等 0.3 s 一次的例行扫描。
        /// 去哪由紧接着的 ResolvePost 和各模式自己的走位决定。
        /// </summary>
        void OnOrder()
        {
            seenSerial = SquadOrders.Serial;
            scanTimer = 0f;
        }

        /// <summary>有没有枪兵正瞄着我 / 朝我点射，或者无人机正对着我预警 / 俯冲。有的话 from = 它的位置。</summary>
        bool AimedAtBy(out Vector3 from)
        {
            foreach (var g in GunnerAI.All)
            {
                if (g == null || !g.IsAimingAt(health)) continue;
                from = g.transform.position;
                return true;
            }
            foreach (var d in DroneAI.All)
            {
                if (d == null || d.Target != health) continue;
                if (d.State != DroneAI.DroneState.Warn && d.State != DroneAI.DroneState.Strafe) continue;
                from = d.transform.position;
                return true;
            }
            from = Vector3.zero;
            return false;
        }

        /// <summary>现在的指令让我围着哪个点转：坚守 / 掩护 / 协助是那个位置，跟随 / 保护是队长。</summary>
        Vector3 Anchor => mode == MateState.Hold || mode == MateState.Cover || mode == MateState.Assist ? postCenter : Leader.position;

        /// <summary>
        /// 横着走开（躲机炮）：垂直于"炮口 → 我"的方向，朝离锚点更近的那一侧，免得越躲离队长越远；那一侧没路就换另一侧。
        /// 方向在开始躲的那一帧定下来，躲的途中不换。
        /// </summary>
        void StrafeFrom(Vector3 from)
        {
            Vector3 line = transform.position - from;
            line.y = 0f;
            if (line.sqrMagnitude < 0.01f) line = transform.forward;
            Vector3 side = Vector3.Cross(Vector3.up, line.normalized);
            if (!cannonDodging)
            {
                cannonDodging = true;
                Vector3 toAnchor = Anchor - transform.position;
                toAnchor.y = 0f;
                // 就在锚点旁边：两个人各走一边
                dodgeSign = toAnchor.sqrMagnitude < 4f ? shuffleSign : Vector3.Dot(side, toAnchor) >= 0f ? 1f : -1f;
            }
            if (!NavMesh.SamplePosition(transform.position + side * (dodgeSign * 4f), out var hit, 1.5f, NavMesh.AllAreas))
            {
                dodgeSign = -dodgeSign;
                if (!NavMesh.SamplePosition(transform.position + side * (dodgeSign * 4f), out hit, 1.5f, NavMesh.AllAreas)) return;
            }
            agent.isStopped = false;
            agent.SetDestination(hit.position);
        }

        /// <summary>
        /// 跟随 / 保护：以队长为圆心、leash 为半径的圈。出了圈先回来（边走边打）；在圈里有目标就打——
        /// 够不着的挪到圈边上打，不出圈；没目标就站到队长身后。
        /// </summary>
        void TickEscort(float leash)
        {
            float leaderDist = Flat(transform.position, Leader.position);
            bool hasTarget = !Gone(Target);

            // 出圈了：归队。回到圈里 1.5 m 才算完，免得在圈边上来回抖
            if (leaderDist > leash) returning = true;
            else if (leaderDist < leash - 1.5f) returning = false;
            if (returning)
            {
                State = MateState.Rally;
                formationMoving = false;
                agent.isStopped = false;
                agent.SetDestination(Leader.position);
                if (hasTarget) TryShoot(Vector3.Distance(transform.position, Target.AimPoint));
                return;
            }

            if (!hasTarget)
            {
                State = mode == MateState.Protect ? MateState.Protect : MateState.Follow;
                if (TickEliteSpacing(Leader.position, leash)) return;
                // 精英在场时不回到队长身后那两个挨着的位置：散开着等
                if (EliteAI.Engaged != null) agent.isStopped = true;
                else TickFormation(leaderDist, leash);
                return;
            }

            State = MateState.Combat;
            formationMoving = false;
            Vector3 toTarget = Target.AimPoint - transform.position;
            float dist = toTarget.magnitude;
            FaceTarget(toTarget);

            if (Time.time < sidestepUntil) agent.isStopped = false; // 射界被队友挡住：正在横向挪开
            else if (TickEliteSpacing(Leader.position, leash)) { }  // 精英在场：保持距离、不站桩
            else if (Target.Kind != "elite" && dist > T.engageRange * T.advanceBeyond)
            {
                // 够不着：往目标那边挪到圈边上。不追出去；精英不往前凑
                Vector3 edge = Leashed(Target.transform.position, Leader.position, leash);
                edge.y = transform.position.y; // 目标可能在天上（无人机）
                MoveTo(edge);
            }
            else agent.isStopped = true;

            TryShoot(dist);
        }

        /// <summary>没有目标时待的位置：队长身后一左一右。站定之后队长原地转身不跟着挪，离远了才重新就位。</summary>
        void TickFormation(float leaderDist, float leash)
        {
            if (!formationMoving && leaderDist <= leash * 0.6f)
            {
                agent.isStopped = true;
                return;
            }
            Vector3 slot = OnNav(Leader.position - Leader.forward * 2.6f + Leader.right * (Slot == 0 ? -2.2f : 2.2f), 2f);
            formationMoving = Flat(transform.position, slot) > 1f;
            if (formationMoving)
            {
                agent.isStopped = false;
                agent.SetDestination(slot);
            }
            else agent.isStopped = true;
        }

        /// <summary>
        /// 精英在场时的走位（返回 true = 这一帧往哪走由它定）：
        /// 离已经启动的精英不到 eliteKeepAway 就往外退；正在打它、又没别的理由走动时，每隔 eliteShuffleEvery 横着挪一步。
        /// 往哪走都不出 anchor 周围 leash 的圈——队长自己贴着它的话，退无可退，就只剩横着挪。
        /// </summary>
        bool TickEliteSpacing(Vector3 anchor, float leash)
        {
            var elite = EliteAI.Engaged;
            if (elite == null) return false;
            Vector3 fromElite = transform.position - elite.transform.position;
            fromElite.y = 0f;
            float d = fromElite.magnitude;
            Vector3 away = d > 0.1f ? fromElite / d : -transform.forward;

            bool tooClose = d < S.eliteKeepAway;
            if (tooClose)
            {
                Vector3 back = Leashed(transform.position + away * 4f, anchor, leash);
                if (Flat(back, transform.position) > 1f)
                {
                    agent.isStopped = false;
                    agent.SetDestination(back);
                    return true;
                }
            }

            // 散开：迫击炮的圈半径 4 m，三个人挤在一起一发炸一片。和队长、和另一名队友都隔开 eliteSpread
            Vector3 crowd = CrowdPush();
            if (crowd.sqrMagnitude > 0.01f)
            {
                Vector3 apart = Leashed(transform.position + crowd.normalized * 3f, anchor, leash);
                if (Flat(apart, transform.position) > 0.8f)
                {
                    agent.isStopped = false;
                    agent.SetDestination(apart);
                    return true;
                }
            }

            if (!tooClose && (Gone(Target) || Target.Kind != "elite")) return false;

            if (Time.time >= shuffleAt)
            {
                shuffleAt = Time.time + S.eliteShuffleEvery;
                Vector3 step = Vector3.Cross(Vector3.up, away) * (shuffleSign * 3.5f) + away * 0.5f;
                Vector3 goal = Leashed(transform.position + step, anchor, leash);
                if (Flat(goal, transform.position) < 1.2f || !NavMesh.SamplePosition(goal, out var hit, 1.5f, NavMesh.AllAreas))
                {
                    shuffleSign = -shuffleSign; // 这一侧走不动了（到圈边 / 没路）：下一次换另一侧
                    shuffleGoal = transform.position;
                }
                else shuffleGoal = hit.position;
            }
            MoveTo(shuffleGoal);
            return true;
        }

        /// <summary>离队长或者另一名站着的队友不到 eliteSpread：给出一个把自己推开的方向（没挤着就是零）。</summary>
        Vector3 CrowdPush()
        {
            Vector3 push = Vector3.zero;
            AddPush(ref push, Leader.position);
            foreach (var m in All)
                if (m != null && m != this && m.isActiveAndEnabled && !m.health.IsOut) AddPush(ref push, m.transform.position);
            return push;
        }

        void AddPush(ref Vector3 push, Vector3 other)
        {
            Vector3 from = transform.position - other;
            from.y = 0f;
            float gap = from.magnitude;
            if (gap >= S.eliteSpread) return;
            // 正好叠在一起时没有方向可言：两个人各往一边
            Vector3 dir = gap > 0.2f ? from / gap : Leader.right * shuffleSign;
            push += dir * (S.eliteSpread - gap);
        }

        /// <summary>把 p 拉回以 anchor 为圆心、leash 为半径的圈里（留 0.8 m 的余量）。</summary>
        static Vector3 Leashed(Vector3 p, Vector3 anchor, float leash)
        {
            Vector3 offset = p - anchor;
            offset.y = 0f;
            Vector3 inside = anchor + Vector3.ClampMagnitude(offset, Mathf.Max(0f, leash - 0.8f));
            inside.y = p.y;
            return inside;
        }

        // ---------- 站位 ----------

        /// <summary>按指令（和"玩家是不是在读 relay"）决定站位方式；方式或者中心点变了就重新挑一个位置。</summary>
        void ResolvePost()
        {
            MateState next = MateState.Follow;
            Vector3 center = default;
            RelayObjective relay = null;

            var order = SquadOrders.Positioning;
            if (order == SquadOrder.Assist && SquadOrders.AssistRelay != null)
            {
                next = MateState.Assist;
                relay = SquadOrders.AssistRelay;
                center = relay.transform.position;
            }
            else if (order == SquadOrder.Hold)
            {
                next = MateState.Hold;
                center = SquadOrders.HoldPoint;
            }
            else if (order == SquadOrder.Protect) next = MateState.Protect; // 保护的人不去占掩护位：圈跟着队长走
            else
            {
                relay = ReadingRelay();
                if (relay != null)
                {
                    next = MateState.Cover;
                    center = relay.transform.position;
                }
            }

            bool escort = next == MateState.Follow || next == MateState.Protect;
            if (next == mode && (escort || Flat(center, postCenter) < 0.1f)) return;

            mode = next;
            postCenter = center;
            postRelay = relay;
            AtPost = false;
            PostIsCover = false;
            postReached = false;
            returning = false;
            formationMoving = false;
            if (escort) return;

            if (next == MateState.Assist) Post = Beside(center, 2.2f);
            else if (CoverPoints.TryPick(center, S.coverSearchRadius, Slot, out var cover))
            {
                Post = OnNav(cover, 2f);
                PostIsCover = true;
            }
            else Post = Beside(center, next == MateState.Cover ? 3.5f : 1.8f); // 附近没有掩护位：站在中心点两侧
        }

        /// <summary>玩家正在读的 relay：按着 E，或者人还在旁边、进度还没掉光（松手打两枪不算读完）。</summary>
        static RelayObjective ReadingRelay()
        {
            foreach (var r in RelayObjective.All)
                if (r != null && !r.IsCut && r.PlayerInRange && (r.IsInteracting || r.Progress > 0f)) return r;
            return null;
        }

        /// <summary>center 旁边 distance 米的一个位置：相对"center → 队长"的方向，两名队友一左一右、略靠后。</summary>
        Vector3 Beside(Vector3 center, float distance)
        {
            Vector3 toLeader = Leader.position - center;
            toLeader.y = 0f;
            if (toLeader.sqrMagnitude < 0.25f) toLeader = Vector3.back;
            Vector3 dir = Quaternion.Euler(0f, Slot == 0 ? 110f : -110f, 0f) * toLeader.normalized;
            return OnNav(center + dir * distance, 3f);
        }

        static Vector3 OnNav(Vector3 p, float maxDistance) =>
            NavMesh.SamplePosition(p, out var hit, maxDistance, NavMesh.AllAreas) ? hit.position : p;

        void MoveTo(Vector3 destination)
        {
            if (Flat(transform.position, destination) <= 0.5f)
            {
                agent.isStopped = true;
                return;
            }
            agent.isStopped = false;
            agent.SetDestination(destination);
        }

        /// <summary>
        /// 坚守 / 掩护：守着 Post 打。leash > 0（坚守）时，够不着的目标可以往前追，但不离开中心点 leash 以外；
        /// leash = 0（掩护）时不离开掩护位。
        /// 坚守先到位：刚下指令、还没走到 Post 之前不追击也不就地站住，路上只打射程内的——
        /// 不然交战中下"坚守"，只要目标在射程里，人就一步都不挪（v0.9.1 之前就是这样）。
        /// </summary>
        void TickPost(float leash)
        {
            State = mode;
            AtPost = Flat(transform.position, Post) <= PostReach;
            if (AtPost) postReached = true;

            Vector3 destination = Post;
            bool hasTarget = !Gone(Target);
            float dist = 0f;
            if (hasTarget)
            {
                Vector3 toTarget = Target.AimPoint - transform.position;
                dist = toTarget.magnitude;
                FaceTarget(toTarget);
                if (leash <= 0f || !postReached) { } // 掩护不离位；坚守还没到位，先到位
                else if (dist > T.engageRange * T.advanceBeyond)
                {
                    Vector3 fromCenter = Target.transform.position - postCenter;
                    fromCenter.y = 0f;
                    destination = postCenter + Vector3.ClampMagnitude(fromCenter, leash);
                }
                // 追出去之后够得着了：就地站住打。不这样的话它会掉头走回 Post，一出射程又追，在射程边上来回抖
                else if (Flat(transform.position, postCenter) <= leash) destination = transform.position;
            }
            else if (AtPost) FaceTarget(transform.position - postCenter); // 没有目标：背对要守的东西，朝外看

            if (Time.time < sidestepUntil) agent.isStopped = false; // 正在给队友让射界
            else if (leash > 0f && postReached && TickEliteSpacing(postCenter, leash)) { } // 精英在场：保持距离、不站桩，但不出坚守的范围
            else MoveTo(destination);

            if (hasTarget) TryShoot(dist);
        }

        /// <summary>协助：走到 relay 旁边站着，不开火（SPEC §4.1）。</summary>
        void TickAssist()
        {
            State = MateState.Assist;
            AtPost = Flat(transform.position, Post) <= PostReach;
            MoveTo(Post);
            if (AtPost) FaceTarget(postCenter - transform.position);
        }

        // ---------- 倒地与扶人（SPEC §5.4、§5.5）----------

        /// <summary>倒地：原地躺下，不打不动，等人来扶；流血归 Downable 管。原文的"只能爬行"对队友没有做——他们躺着不动。</summary>
        void GoDown()
        {
            Target = null;
            State = MateState.Downed;
            mode = MateState.Follow;
            AtPost = false;
            patient = null;
            if (OnMesh)
            {
                agent.ResetPath();
                agent.isStopped = true;
            }
            Lie(true);
        }

        void GetUp()
        {
            Lie(false);
            if (OnMesh) agent.isStopped = false;
            State = MateState.Follow;
            acquiredAt = Time.time;
        }

        /// <summary>占位表现：躺下 = 整个胶囊放倒。躺着的时候不让 NavMeshAgent 改朝向，不然它会把人扶正。</summary>
        void Lie(bool down)
        {
            if (down == lying) return;
            lying = down;
            agent.updateRotation = !down;
            if (visual.Has(nameof(MateState.Downed))) return; // 美术带了倒地动画：姿态归它管，根不放倒
            if (down)
            {
                standYaw = transform.eulerAngles.y;
                transform.rotation = Quaternion.Euler(0f, standYaw, 0f) * Quaternion.Euler(90f, 0f, 0f);
            }
            else transform.rotation = Quaternion.Euler(0f, standYaw, 0f);
        }

        /// <summary>
        /// 扶人：有人倒地、而且轮到我去。他周围 reviveHoldBackRadius 内有已察觉的敌人就先照常交战，
        /// 最多等 reviveMaxWait 秒，之后硬着头皮去扶；已经扶上了就不再停下来。
        /// 返回 true 表示这一帧在扶人（或者正往那边走）。
        /// </summary>
        bool TickRevive()
        {
            var next = PatientForMe();
            if (next != patient)
            {
                patient = next;
                reviveWaitSince = Time.time;
            }
            if (patient == null) return false;

            Vector3 at = patient.transform.position;
            bool started = patient.ReviveProgress > 0f && patient.Reviver == gameObject;
            if (!started && Time.time - reviveWaitSince < S.reviveMaxWait && AwareEnemyNear(at, S.reviveHoldBackRadius)) return false;

            State = MateState.Revive;
            AtPost = false;
            if (Flat(transform.position, at) > S.reviveRange * 0.8f)
            {
                agent.isStopped = false;
                agent.SetDestination(at);
                return true;
            }
            agent.isStopped = true;
            FaceTarget(at - transform.position);
            patient.TickRevive(gameObject, Time.deltaTime);
            return true;
        }

        /// <summary>我该去扶谁：队长优先，其余取最近的。只去一个人——离他最近的、还站着的那名队友；另一名接着打。</summary>
        Downable PatientForMe()
        {
            Downable pick = null;
            float best = float.MaxValue;
            foreach (var d in Downable.All)
            {
                if (d == null || !d.IsDowned || d.gameObject == gameObject) continue;
                float score = d.IsPlayer ? -1f : Flat(transform.position, d.transform.position);
                if (score < best) { best = score; pick = d; }
            }
            if (pick == null) return null;

            // 已经是我在管的话，别人要近出 1.5 m 才换人：两个人离得差不多时不来回让
            float mine = Flat(transform.position, pick.transform.position) - (pick == patient ? 1.5f : 0f);
            foreach (var m in All)
            {
                if (m == null || m == this || !m.isActiveAndEnabled || m.health.IsOut) continue;
                float theirs = Flat(m.transform.position, pick.transform.position);
                if (theirs < mine || (Mathf.Approximately(theirs, mine) && m.Slot < Slot)) return null;
            }
            return pick;
        }

        static bool AwareEnemyNear(Vector3 point, float radius)
        {
            foreach (var e in EnemyRegistry.All)
            {
                if (Gone(e) || e.IsUnaware) continue;
                if (Flat(e.transform.position, point) <= radius) return true;
            }
            return false;
        }

        // ---------- 交战 ----------

        void TryShoot(float dist)
        {
            if (Time.time < acquiredAt + (pointedOut ? S.orderReaction : T.reactionDelay)) return;
            if (Time.time < nextShotTime) return;
            if (dist > T.engageRange) return;
            Shoot(Target.AimPoint);
        }

        void Shoot(Vector3 aimPoint)
        {
            nextShotTime = Time.time + 60f / T.roundsPerMinute;

            // 枪口在胸口高度、右侧偏 0.5 m（transform 在胶囊中心 0.9 m 处，再抬 0.5 m）
            Vector3 origin = transform.position + Vector3.up * 0.5f + transform.right * 0.5f;
            Vector3 dir = Ballistics.Deviate(aimPoint - origin, T.aimErrorDeg);

            if (!Physics.Raycast(origin, dir, out var hit, T.engageRange * FocusReach + 5f, ~0, QueryTriggerInteraction.Ignore))
            {
                Fire();
                LastHitName = "MISS";
                return;
            }

            LastHitName = hit.collider.name;
            var victim = hit.collider.GetComponentInParent<Health>();
            if (SquadRegistry.IsMember(victim))
            {
                // 小队成员挡在射线上：这一枪不开，朝侧面挪开让出射界
                sidestepSign = -sidestepSign;
                sidestepUntil = Time.time + 0.6f;
                agent.isStopped = false;
                agent.SetDestination(transform.position + transform.right * (2.5f * sidestepSign));
                return;
            }

            Fire();
            if (victim != null && !victim.IsDead)
            {
                float mult = hit.collider.GetComponentInParent<IDamageModifier>()?.DamageMultiplierFrom(gameObject) ?? 1f;
                victim.TakeDamage(T.damage * mult, hit.point, hit.normal, gameObject);
                if (victim.GetComponent<IEnemy>() != null) ShotsHit++;
            }
        }

        void Fire()
        {
            ShotsFired++;
            if (++burstShots >= T.burstLength)
            {
                // 点射打完停一下。半自动（burstLength 1、burstPause 0）时这里不改变射速
                burstShots = 0;
                nextShotTime = Mathf.Max(nextShotTime, Time.time + T.burstPause);
            }
            SquadNoise.ReportLoud(transform.position);
            Fired?.Invoke(this);
        }

        void FaceTarget(Vector3 toTarget)
        {
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude < 0.001f) return;
            transform.rotation = Quaternion.Slerp(transform.rotation,
                Quaternion.LookRotation(toTarget), 8f * Time.deltaTime);
        }

        /// <summary>目标没了：被销毁（接口引用不会自动变 null，要按 Unity 对象来判）或者已经死了。</summary>
        static bool Gone(IEnemy e) => e == null || (e as Object) == null || !e.IsAlive;

        IEnemy PickTarget()
        {
            if (mode == MateState.Assist) return null; // 协助的人不开火

            // 集火：队长点了名的目标优先，还没察觉的也打（这一枪是队长下令开的）；保护模式下点名精英也照打
            if (SquadOrders.Current == SquadOrder.Focus)
            {
                var focus = SquadOrders.FocusTarget;
                if (!Gone(focus) && !LeftToLeader(focus) && Vector3.Distance(transform.position, focus.AimPoint) <= T.engageRange * FocusReach) return focus;
            }
            return mode == MateState.Protect ? FindProtectTarget() : FindNearestEnemy();
        }

        /// <summary>"最后一颗子弹"正等着打向的那只精英：那一发归队长，队友不朝它开火（打了也不算数），照常清它身边的小怪。</summary>
        static bool LeftToLeader(IEnemy e) => LastBullet.Active && ReferenceEquals(e, LastBullet.Elite);

        /// <summary>保护：只清小怪。射程内、已察觉、不是精英的敌人里，离队长最近的那个——先打正冲着队长去的。没有就不开火。</summary>
        IEnemy FindProtectTarget()
        {
            IEnemy best = null;
            float bestScore = float.MaxValue;
            foreach (var e in EnemyRegistry.All)
            {
                if (Gone(e) || e.IsUnaware || e.Kind == "elite") continue;
                if (Vector3.Distance(transform.position, e.AimPoint) > T.engageRange) continue;
                float score = Flat(e.transform.position, Leader.position);
                if (score < bestScore) { bestScore = score; best = e; }
            }
            return best;
        }

        IEnemy FindNearestEnemy()
        {
            IEnemy best = null, elite = null;
            float bestDist = T.engageRange, eliteDist = T.engageRange;
            foreach (var e in EnemyRegistry.All)
            {
                if (Gone(e) || LeftToLeader(e)) continue;
                // 不打还没发现小队的敌人：潜行时由队长决定什么时候开第一枪
                if (e.IsUnaware) continue;
                float d = Vector3.Distance(transform.position, e.AimPoint);
                // 精英排在最后：有狗、有无人机就先打它们，护甲上磨血的事留到没别的可打的时候
                if (e.Kind == "elite")
                {
                    if (d < eliteDist) { eliteDist = d; elite = e; }
                }
                else if (d < bestDist) { bestDist = d; best = e; }
            }
            return best ?? elite;
        }

        static float Flat(Vector3 a, Vector3 b)
        {
            a.y = 0f; b.y = 0f;
            return Vector3.Distance(a, b);
        }

        /// <summary>测试用：把队友瞬移到指定位置。</summary>
        public void DebugPlace(Vector3 position)
        {
            if (OnMesh)
            {
                agent.Warp(position);
                agent.ResetPath();
            }
            else transform.position = position + Vector3.up * agent.baseOffset;
        }

        void Die()
        {
            if (OnMesh) agent.isStopped = true;
            agent.enabled = false;
            enabled = false;
            if (beam != null) beam.enabled = false; // 组件禁用后 Update 不再跑，这里手动关
            Lie(true); // 占位：倒下（流血流完的本来就躺着）
            Debug.Log($"[SQUAD] {name} dead — redeploys when the next relay is cut");
        }
    }
}
