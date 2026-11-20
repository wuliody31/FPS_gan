using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using FPSGan.Core;
using FPSGan.Gameplay;

namespace FPSGan.AI
{
    /// <summary>
    /// 机器狗（SPEC §7.1、§7.4）。数值全部来自 CombatConfig.dog。
    ///
    /// 状态机：巡逻 / 搜索（未察觉）→ 索敌 → 追击（左右穿插）⇄ 绕侧 → 前摇 → 扑咬 → 恢复；受击硬直 / 被打翻；死亡。
    ///
    /// 侦测三条通道：
    ///   视觉：视锥内看见后警觉度上涨，涨满才确认（越近越快，蹲着更慢）；过半时会停下来盯着看
    ///   脚步：很近的全向半径，立刻确认
    ///   枪声 / 爆炸：立刻确认
    /// 靠自己的感官确认目标的狗会嚎叫，把附近还没察觉的同伴一起叫来。
    ///
    /// 扑咬：在几米外停下蓄力（头灯橙色渐亮），前摇的后一半是弹反窗口（头部闪白），
    /// 窗口开始时锁定扑咬方向（按目标当时的速度预判落点）。
    /// 所以一直朝一个方向跑躲不掉，要在头部闪白之后变向、急停，或者用猛击弹反。
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent), typeof(Health))]
    public class DogAI : MonoBehaviour, IEnemy, IEmpTarget, IDamageModifier, IParryTarget, IExecutable
    {
        public enum DogState { Patrol, Investigate, Alert, Chase, Flank, Windup, Pounce, Recover, Stunned, Dead }

        [Tooltip("数值来源，由 SceneBuilder / 刷怪方赋值；为空时用代码默认值")]
        public CombatConfig config;
        public Vector3[] patrolWaypoints = new Vector3[0];
        /// <summary>同组狗（绕侧判定用）。必须是序列化字段，否则存进场景后会丢。</summary>
        public int groupSize = 1;
        public int groupIndex;

        /// <summary>场上所有存活且激活的狗。</summary>
        public static readonly List<DogAI> All = new List<DogAI>();
        public static event System.Action<DogAI, DogState> StateChanged;
        public static event System.Action<DogAI> Howled;
        /// <summary>某只狗的弹反窗口刚刚打开（头部闪白的那一刻）。</summary>
        public static event System.Action<DogAI> ParryWindowOpened;

        /// <summary>逻辑根（碰撞体的中心）离地多高。SceneBuilder 摆灰盒、DogAI 设 NavMeshAgent 都用它。</summary>
        public const float CenterHeight = 0.25f;

        public DogState State { get; private set; } = DogState.Patrol;
        public bool IsParryWindow { get; private set; }
        public bool IsUnaware => State == DogState.Patrol || State == DogState.Investigate;
        public bool IsKnockedDown => State == DogState.Stunned && knockedDown;
        /// <summary>被 EMP 瘫痪中（SPEC §7.6）：动不了、可处决，但没有伤害加成。</summary>
        public bool IsParalyzed => State == DogState.Stunned && paralyzed;
        /// <summary>"打翻"、"瘫痪"、"未察觉"可处决；普通受击硬直不算。</summary>
        public bool CanBeExecuted => IsKnockedDown || IsParalyzed || IsUnaware;

        // ---- IEnemy ----
        public Health Health => health;
        public string Kind => "dog";
        public bool IsAlive => State != DogState.Dead;
        public int ThreatPoints => config != null ? config.alarm.dogThreat : AlarmTuning.Default.dogThreat;
        public Vector3 AimPoint => transform.position;
        public void Alert(Health who, string reason) => BecomeAware(who, reason);
        /// <summary>视觉警觉度 0–1，涨满即确认目标。</summary>
        public float Suspicion { get; private set; }
        public Health Target => target;
        /// <summary>扑咬前摇走到哪了，0–1；不在前摇中为 0。HUD 的弹反时机条用。</summary>
        public float WindupProgress => State == DogState.Windup ? Mathf.Clamp01(stateTimer / Mathf.Max(0.01f, T.pounceWindup)) : 0f;
        /// <summary>弹反窗口从前摇的哪个比例开始（比如 0.5 = 后一半）。</summary>
        public float ParryWindowStart01 => 1f - Mathf.Clamp01(T.parryWindowLast / Mathf.Max(0.01f, T.pounceWindup));
        /// <summary>是怎么发现目标的：vision / footsteps / loud / hit / pack / alarm。</summary>
        public string DetectReason => detectReason;

        DogTuning T => config != null ? config.dog : DogTuning.Default;

        NavMeshAgent agent;
        Health health;
        VisualRig visual;
        int headLamp;

        Health target;
        Health suspect;
        string detectReason = "unknown";

        float stateTimer;
        float cooldownTimer;
        float retargetTimer;
        float destTimer;
        float stunDuration;
        float staggerImmunity;
        float nextFlankTime;
        float flankSign;
        float weavePhase;
        bool knockedDown;
        bool paralyzed;
        GameState subscribedTo;

        int patrolIndex;
        float patrolWait;
        Vector3 investigatePoint;
        float wanderTimer;

        Vector3 pounceDir;
        float pounceTime;
        bool pounceDirLocked;
        bool pounceHit;

        bool pendingHowl;
        float howlTimer;

        Vector3 lastTargetPos;
        Health lastTarget;
        Vector3 targetVelocity;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            All.Clear();
            StateChanged = null;
            Howled = null;
            ParryWindowOpened = null;
        }

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            health = GetComponent<Health>();
            health.maxHP = T.maxHP;
            health.currentHP = T.maxHP;
            health.Damaged += OnDamaged;
            health.Died += OnDied;

            agent.speed = T.patrolSpeed;
            agent.acceleration = T.acceleration;
            agent.angularSpeed = T.angularSpeed;
            agent.stoppingDistance = 0.5f;
            // 根不缩放，尺寸全部显式写：和 v0.9.4 里被根的缩放 (0.6, 0.5, 1.1) 乘过之后的实际值一样
            //（半径 0.5 × 1.1、高 2 × 0.5、baseOffset 0.5 × 0.5——自检 bodies 那一行量的是 0.25）
            agent.radius = 0.55f;
            agent.height = 1f;
            agent.baseOffset = CenterHeight;

            visual = VisualRig.Of(this);
            headLamp = visual.Index(VisualIds.Head);
            weavePhase = Random.value * 10f;
        }

        void OnEnable()
        {
            if (State == DogState.Dead) return;
            if (!All.Contains(this)) All.Add(this);
            EnemyRegistry.Register(this);
        }

        void OnDisable()
        {
            All.Remove(this);
            EnemyRegistry.Unregister(this);
        }

        void OnDestroy()
        {
            if (subscribedTo != null) subscribedTo.RelayCut -= OnRelayCut;
        }

        /// <summary>alert（切断 A）：巡逻变搜索——还没察觉的狗离开固定路线，在自己那一片游荡。</summary>
        void OnRelayCut(string relayId)
        {
            if (relayId == "A" && isActiveAndEnabled && State == DogState.Patrol) Investigate(transform.position);
        }

        void Start()
        {
            // 在 Start 里订阅：Awake / OnEnable 时 GameState 可能还没初始化
            subscribedTo = GameState.Instance;
            if (subscribedTo != null) subscribedTo.RelayCut += OnRelayCut;

            flankSign = groupIndex % 4 == 1 ? 1f : -1f;
            if (State == DogState.Patrol && patrolWaypoints.Length > 0 && OnMesh)
                agent.SetDestination(patrolWaypoints[0]);
        }

        bool OnMesh => agent.enabled && agent.isOnNavMesh;

        void Stop(bool stopped)
        {
            if (OnMesh) agent.isStopped = stopped;
        }

        void Update()
        {
            if (State == DogState.Dead) return;

            float dt = Time.deltaTime;
            stateTimer += dt;
            cooldownTimer -= dt;
            staggerImmunity -= dt;

            if (pendingHowl)
            {
                howlTimer -= dt;
                if (howlTimer <= 0f) { pendingHowl = false; Howl(); }
            }

            if (IsUnaware)
            {
                TickUnaware(dt);
                UpdateHead();
                return;
            }

            retargetTimer -= dt;
            bool committed = State == DogState.Windup || State == DogState.Pounce; // 前摇和扑咬途中不换目标
            if (!committed && (retargetTimer <= 0f || target == null || target.IsOut))
            {
                retargetTimer = 0.5f;
                target = NearestMember() ?? target;
            }
            if (target == null || (target.IsOut && !committed))
            {
                Stop(true); // 小队全灭：原地待着
                UpdateHead();
                return;
            }

            TrackTargetVelocity(dt);
            float dist = FlatDistance(transform.position, target.transform.position);

            switch (State)
            {
                case DogState.Alert:
                    Face(target.transform.position);
                    if (stateTimer > T.alertDelay) EnterChase();
                    break;
                case DogState.Chase:
                    TickChase(dist, dt);
                    break;
                case DogState.Flank:
                    TickFlank(dist);
                    break;
                case DogState.Windup:
                    TickWindup(dist);
                    break;
                case DogState.Pounce:
                    TickPounce(dt);
                    break;
                case DogState.Recover:
                    // 扑完往后跳开，退到蓄力距离再来下一次。不退的话它会贴在目标脸上连续出手，玩家看不清也来不及反应
                    BackOff(dist, dt);
                    if (stateTimer >= T.recoverTime) EnterChase();
                    break;
                case DogState.Stunned:
                    if (stateTimer >= stunDuration)
                    {
                        knockedDown = false;
                        paralyzed = false;
                        staggerImmunity = T.staggerImmunity;
                        EnterChase();
                    }
                    break;
            }

            UpdateHead();
        }

        // ---------- 未察觉：巡逻 / 搜索 ----------

        void TickUnaware(float dt)
        {
            if (Sense(dt, out var found, out var reason))
            {
                BecomeAware(found, reason);
                return;
            }

            // 警觉度过半：停下来盯着看。这是给玩家的预警——它在看你，再不躲就来不及了
            bool staring = suspect != null && Suspicion >= T.stareThreshold;
            Stop(staring);
            if (staring)
            {
                Face(suspect.transform.position);
                return;
            }

            if (!OnMesh) return;
            if (State == DogState.Patrol)
            {
                if (patrolWaypoints.Length == 0) return;
                if (!agent.pathPending && agent.remainingDistance < 1f)
                {
                    // 到点后原地站一会儿再折返：给跟在后面的玩家一个摸上来处决的窗口
                    patrolWait += dt;
                    if (patrolWait >= T.patrolPause)
                    {
                        patrolWait = 0f;
                        patrolIndex = (patrolIndex + 1) % patrolWaypoints.Length;
                        agent.SetDestination(patrolWaypoints[patrolIndex]);
                    }
                }
            }
            else
            {
                // 搜索：先跑到出事的地点，再在附近转
                wanderTimer -= dt;
                if (!agent.pathPending && agent.remainingDistance < 2f && wanderTimer <= 0f)
                {
                    wanderTimer = 2.5f;
                    Vector2 r = Random.insideUnitCircle * 6f;
                    agent.SetDestination(investigatePoint + new Vector3(r.x, 0f, r.y));
                }
            }
        }

        /// <summary>感官判定。返回 true 表示已确认目标。</summary>
        bool Sense(float dt, out Health found, out string reason)
        {
            found = null;
            reason = null;

            float footstep = FootstepRadius();
            float vision = 0f; // 看得见的那个目标对应的视觉距离
            Health nearest = null, visible = null;
            float nearestD = float.MaxValue, visibleD = float.MaxValue;

            foreach (var m in SquadRegistry.Members)
            {
                if (m == null || m.IsOut) continue;
                float d = FlatDistance(transform.position, m.transform.position);
                if (d < nearestD) { nearestD = d; nearest = m; }
                float reach = VisionRadius(m);
                if (d <= reach && d < visibleD && InVisionCone(m) && HasLineOfSight(m))
                {
                    visibleD = d;
                    visible = m;
                    vision = reach;
                }
            }
            if (nearest == null) return false;

            if (nearestD <= footstep)
            {
                found = nearest;
                reason = "footsteps";
                return true;
            }
            if (SquadNoise.LoudHeardAt(transform.position, T.detectionRadius, T.loudMemory))
            {
                found = nearest;
                reason = "loud";
                return true;
            }

            if (visible != null)
            {
                suspect = visible;
                float t = Mathf.InverseLerp(T.sightNearDistance, vision, visibleD);
                float confirm = Mathf.Lerp(T.sightConfirmNear, T.sightConfirmFar, t);
                if (SquadNoise.CurrentStance == SquadNoise.Stance.Crouch) confirm *= T.crouchSightMultiplier;
                Suspicion = Mathf.Min(1f, Suspicion + dt / Mathf.Max(0.01f, confirm));
                if (Suspicion >= 1f)
                {
                    found = visible;
                    reason = "vision";
                    return true;
                }
            }
            else
            {
                Suspicion = Mathf.Max(0f, Suspicion - dt / Mathf.Max(0.01f, T.suspicionDecay));
                if (Suspicion <= 0f) suspect = null;
            }
            return false;
        }

        bool InVisionCone(Health m)
        {
            Vector3 to = m.transform.position - transform.position;
            to.y = 0f;
            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            return Vector3.Angle(fwd, to) <= T.visionHalfAngle;
        }

        float FootstepRadius()
        {
            switch (SquadNoise.CurrentStance)
            {
                case SquadNoise.Stance.Crouch: return T.hearCrouch;
                case SquadNoise.Stance.Sprint: return T.hearSprint;
                default: return T.hearWalk;
            }
        }

        /// <summary>看 m 能看多远（SPEC §7.4）：断电后，没开手电、也不在光圈里的目标只有很短的距离。</summary>
        float VisionRadius(Health m) =>
            SquadLight.IsLit(m.transform.position) ? T.detectionRadius : T.blackoutVisionRadius;

        bool HasLineOfSight(Health m)
        {
            var col = m.GetComponent<Collider>();
            Vector3 eye = transform.position + Vector3.up * 0.3f;
            Vector3 point = col != null ? col.bounds.center : m.transform.position + Vector3.up;
            if (!Physics.Linecast(eye, point, out var hit, ~0, QueryTriggerInteraction.Ignore)) return true;
            // 只有场景几何体挡视线；打到角色（目标本人、别的狗、别的队员）不算遮挡
            return hit.collider.GetComponentInParent<Health>() != null;
        }

        // ---------- 确认目标、嚎叫、外部触发 ----------

        void BecomeAware(Health who, string reason)
        {
            if (State == DogState.Dead || !IsUnaware) return;
            target = who != null ? who : NearestMember();
            detectReason = reason;
            Suspicion = 1f;
            Stop(false);
            SetState(DogState.Alert);

            // 只有靠自己的眼睛 / 耳朵 / 挨打发现目标的狗才嚎叫；被叫来的、被警报惊动的不再往外传
            if (reason == "vision" || reason == "footsteps" || reason == "hit")
            {
                pendingHowl = true;
                howlTimer = Random.Range(T.packCallDelayMin, T.packCallDelayMax);
            }
        }

        void Howl()
        {
            if (State == DogState.Dead) return;
            Howled?.Invoke(this);
            EnemyRegistry.AlertNearby(transform.position, T.packCallRadius, target, "pack", this);
        }

        /// <summary>外部触发：让一只未察觉的狗立刻进入战斗（警报波次刷出来的狗、测试）。</summary>
        public void ForceAware(Health who, string reason) => BecomeAware(who, reason);

        /// <summary>外部触发：未察觉的狗跑去某个地点搜索（警报响起时的巡逻狗）。搜索途中仍按正常规则侦测。</summary>
        public void Investigate(Vector3 point)
        {
            if (!IsUnaware || !OnMesh) return;
            investigatePoint = point;
            wanderTimer = 0f;
            SetState(DogState.Investigate);
            agent.speed = T.patrolSpeed * T.searchSpeedMultiplier;
            agent.SetDestination(point);
        }

        Health NearestMember()
        {
            Health best = null;
            float bestDist = float.MaxValue;
            foreach (var m in SquadRegistry.Members)
            {
                if (m == null || m.IsOut) continue;
                float d = FlatDistance(transform.position, m.transform.position);
                if (d < bestDist) { bestDist = d; best = m; }
            }
            return best;
        }

        // ---------- 战斗 ----------

        void TickChase(float dist, float dt)
        {
            agent.speed = T.chaseSpeed;

            if (dist <= T.pounceRange && cooldownTimer <= 0f && HasLineOfSight(target))
            {
                SetState(DogState.Windup);
                return;
            }

            if (groupSize >= 2 && groupIndex % 2 == 1 && Time.time >= nextFlankTime &&
                dist > T.flankMinDist && dist < T.flankMaxDist)
            {
                SetState(DogState.Flank);
                return;
            }

            destTimer -= dt;
            if (destTimer <= 0f && OnMesh)
            {
                destTimer = 0.1f;
                agent.SetDestination(ChaseDestination(dist));
            }
        }

        /// <summary>远处左右穿插着靠近（更难瞄），近了直线扑上来。</summary>
        Vector3 ChaseDestination(float dist)
        {
            Vector3 goal = target.transform.position;
            if (T.weaveAmplitude <= 0f || dist <= T.weaveMinDist) return goal;

            Vector3 to = goal - transform.position;
            to.y = 0f;
            Vector3 fwd = to.normalized;
            Vector3 side = Vector3.Cross(Vector3.up, fwd);
            float s = Mathf.Sin((Time.time + weavePhase) * T.weaveFrequency * 2f * Mathf.PI);
            return transform.position + fwd * 4f + side * (s * T.weaveAmplitude);
        }

        void TickFlank(float dist)
        {
            agent.speed = T.chaseSpeed;
            Vector3 toTarget = target.transform.position - transform.position;
            toTarget.y = 0f;
            Vector3 side = Quaternion.Euler(0f, T.flankAngle * flankSign, 0f) * toTarget.normalized;
            if (OnMesh) agent.SetDestination(transform.position + side * 6f);

            if (dist <= T.pounceRange && cooldownTimer <= 0f && HasLineOfSight(target))
            {
                nextFlankTime = Time.time + 4f;
                SetState(DogState.Windup);
                return;
            }
            if (dist > T.flankMaxDist || dist < T.flankMinDist - 2f || stateTimer > 3f)
            {
                nextFlankTime = Time.time + 4f;
                EnterChase();
            }
        }

        void TickWindup(float dist)
        {
            float remaining = T.pounceWindup - stateTimer;
            bool window = remaining <= T.parryWindowLast;

            if (!window)
            {
                // 前摇前半段：边蓄力边贴近，贴到 windupCloseDistance 才站住。
                // 如果一进前摇就原地站住，目标直线走开就永远扑不中（前摇 0.4 s 里目标已经走出 2 m）
                bool closeEnough = dist <= T.windupCloseDistance;
                Stop(closeEnough);
                if (!closeEnough && OnMesh) agent.SetDestination(target.transform.position);
                else BackOff(dist, Time.deltaTime); // 目标自己贴上来了：边蓄力边退回蓄力距离
                Face(target.transform.position);
            }
            else
            {
                Stop(true);
                if (!pounceDirLocked) LockPounceDirection(dist);
            }

            IsParryWindow = window && remaining > 0f;

            if (remaining <= 0f)
            {
                IsParryWindow = false;
                pounceHit = false;
                SetState(DogState.Pounce);
            }
        }

        /// <summary>离目标比蓄力距离近时往后退（沿 NavMesh，退不动就算了），始终面朝目标。</summary>
        void BackOff(float dist, float dt)
        {
            if (dist >= T.windupCloseDistance - 0.3f || !OnMesh) return;
            Vector3 away = transform.position - target.transform.position;
            away.y = 0f;
            if (away.sqrMagnitude < 0.0001f) away = -transform.forward;
            agent.Move(away.normalized * (T.backOffSpeed * dt));
            Face(target.transform.position);
        }

        /// <summary>弹反窗口开始的那一刻锁定方向：按目标当时的速度预判扑到时它会在哪。之后目标变向就扑空。</summary>
        void LockPounceDirection(float dist)
        {
            pounceDirLocked = true;

            // 求拦截点：目标按当前速度匀速走，狗再蓄力 w 秒后以速度 s 扑出去，两者在 t 秒后相遇
            //   |r + v·t| = s·(t − w)   →   (v·v − s²)·t² + 2(r·v + s²·w)·t + (r·r − s²·w²) = 0
            // 只按"当前距离"估飞行时间的话，目标直线走开就永远差一截（蓄力的这段时间它又走远了）
            Vector3 r = target.transform.position - transform.position;
            r.y = 0f;
            Vector3 v = targetVelocity * T.pounceLead;
            float s = Mathf.Max(1f, T.pounceLungeSpeed), w = T.parryWindowLast;
            float a = Vector3.Dot(v, v) - s * s;
            float b = 2f * (Vector3.Dot(r, v) + s * s * w);
            float c = Vector3.Dot(r, r) - s * s * w * w;
            float disc = b * b - 4f * a * c;
            float t = a < -0.01f && disc >= 0f ? (-b - Mathf.Sqrt(disc)) / (2f * a) : w + r.magnitude / s;

            Vector3 dir = r + v * Mathf.Max(t, w);
            // 扑咬有最远距离：目标全速跑开时够不着，这是留给玩家的出路（代价是没法好好开枪）
            float reach = Mathf.Min(dir.magnitude, T.pounceMaxDistance) + 0.8f;
            pounceTime = Mathf.Max(T.pounceDuration, reach / s);
            pounceDir = dir.sqrMagnitude > 0.0001f ? dir.normalized : transform.forward;
            transform.rotation = Quaternion.LookRotation(pounceDir);
            ParryWindowOpened?.Invoke(this);
        }

        void TickPounce(float dt)
        {
            // 咬中之后不再往前冲（否则会穿过目标冲出去好几米），留在目标身边
            float speed = pounceHit ? T.pounceLungeSpeed * 0.15f : T.pounceLungeSpeed;
            Vector3 step = pounceDir * (speed * dt);
            if (OnMesh) agent.Move(step);   // 走 NavMesh：不会穿墙扑过来
            else transform.position += step;

            // 整次扑咬只结算一次伤害
            if (!pounceHit)
            {
                foreach (var m in SquadRegistry.Members)
                {
                    if (m == null || m.IsOut) continue;
                    if (FlatDistance(transform.position, m.transform.position) > T.pounceHitRadius) continue;
                    m.TakeDamage(T.pounceDamage, m.transform.position, pounceDir, gameObject);
                    pounceHit = true;
                    break;
                }
            }

            if (stateTimer > pounceTime)
            {
                cooldownTimer = T.cooldown;
                SetState(DogState.Recover);
            }
        }

        void TrackTargetVelocity(float dt)
        {
            Vector3 p = target.transform.position;
            if (lastTarget == target && dt > 0f)
            {
                Vector3 v = (p - lastTargetPos) / dt;
                v.y = 0f;
                if (v.magnitude > 9f) v = Vector3.zero; // 传送，不是移动
                targetVelocity = Vector3.Lerp(targetVelocity, v, 0.35f);
            }
            else targetVelocity = Vector3.zero;
            lastTargetPos = p;
            lastTarget = target;
        }

        void EnterChase()
        {
            Stop(false);
            agent.speed = T.chaseSpeed;
            destTimer = 0f;
            SetState(DogState.Chase);
        }

        void SetState(DogState next)
        {
            bool wasUnaware = IsUnaware;
            State = next;
            if (visual != null) visual.Play(next.ToString());
            stateTimer = 0f;
            pounceDirLocked = false;

            bool nowUnaware = next == DogState.Patrol || next == DogState.Investigate;
            if (wasUnaware && !nowUnaware && next != DogState.Dead)
                GameState.Instance?.NotifyDetected($"{name} ({detectReason})");

            IsParryWindow = false; // 只有前摇的最后一段为 true，由 TickWindup 逐帧设置

            // 这些状态下原地不动；前摇自己逐帧决定走不走；其余状态放行
            bool hold = next == DogState.Alert || next == DogState.Pounce || next == DogState.Recover ||
                        next == DogState.Stunned || next == DogState.Dead;
            if (next != DogState.Windup) Stop(hold);
            if (next == DogState.Dead) agent.enabled = false;

            StateChanged?.Invoke(this, next);
        }

        void Face(Vector3 point)
        {
            Vector3 dir = point - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.Slerp(transform.rotation,
                    Quaternion.LookRotation(dir), 10f * Time.deltaTime);
        }

        static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f; b.y = 0f;
            return Vector3.Distance(a, b);
        }

        // ---------- 伤害 ----------

        public float DamageMultiplierFrom(GameObject attacker)
        {
            if (IsUnaware) return T.assassinMultiplier;
            if (knockedDown) return T.knockdownMultiplier;
            return 1f;
        }

        void OnDamaged(float dmg, float remaining)
        {
            if (State == DogState.Dead) return;
            // 致命一击不改状态：否则暗杀 / 处决会先把目标"打醒"一帧，误报潜行被打破
            if (remaining <= 0f) return;

            if (IsUnaware) BecomeAware(NearestMember(), "hit");

            // 硬直会打断前摇和扑咬；但刚硬直过的狗短时间内打不出第二次，否则会被连射定在原地
            if (dmg >= T.staggerDamage && State != DogState.Stunned && staggerImmunity <= 0f)
            {
                knockedDown = false;
                paralyzed = false;
                stunDuration = T.staggerTime;
                SetState(DogState.Stunned);
            }
        }

        public void OnParried()
        {
            if (State == DogState.Dead) return;
            knockedDown = true;
            stunDuration = T.knockdownTime;
            SetState(DogState.Stunned);
        }

        /// <summary>EMP：瘫痪 empParalysis 秒。之前没察觉的，醒来时已经知道小队在哪。</summary>
        public void OnEmp(Vector3 center)
        {
            if (State == DogState.Dead) return;
            if (IsUnaware)
            {
                target = NearestMember();
                detectReason = "emp";
                Suspicion = 1f;
            }
            pendingHowl = false;
            knockedDown = false;
            paralyzed = true;
            stunDuration = T.empParalysis;
            SetState(DogState.Stunned);
        }

        void OnDied()
        {
            All.Remove(this);
            SetState(DogState.Dead);
            EnemyRegistry.NotifyKilled(this);
            foreach (var col in GetComponentsInChildren<Collider>()) col.enabled = false;

            // 占位的死亡表现：侧翻、头灯熄灭，过一会儿消失。美术带了 Dead 动画的话，姿态归它管
            if (!visual.Has(nameof(DogState.Dead)))
            {
                transform.rotation *= Quaternion.Euler(0f, 0f, 90f);
                transform.position += Vector3.down * 0.2f;
            }
            SetHead(Color.black);
            Destroy(gameObject, 1.5f);
        }

        // ---------- 头部灯：状态提示 ----------

        static readonly Color IdleGlow = new Color(0.9f, 0.25f, 0.2f) * 0.6f;
        static readonly Color SuspectGlow = new Color(1f, 0.85f, 0.1f) * 8f;
        static readonly Color HuntGlow = new Color(1f, 0.12f, 0.08f) * 4f;
        static readonly Color WindupGlow = new Color(1f, 0.45f, 0.05f);
        static readonly Color ParryGlow = new Color(1f, 1f, 1f) * 12f; // 原来是 40：狗在 2.5 m 外闪白时泛光盖住三分之一个屏幕，连枪都看不见
        static readonly Color DownGlow = new Color(0.1f, 0.8f, 1f);

        void UpdateHead()
        {
            Color c;
            switch (State)
            {
                case DogState.Patrol:
                case DogState.Investigate:
                    c = Color.Lerp(IdleGlow, SuspectGlow, Suspicion);
                    break;
                case DogState.Windup:
                    c = IsParryWindow
                        ? ParryGlow
                        : WindupGlow * Mathf.Lerp(6f, 18f, stateTimer / Mathf.Max(0.01f, T.pounceWindup - T.parryWindowLast));
                    break;
                case DogState.Pounce:
                    c = HuntGlow * 3f;
                    break;
                case DogState.Stunned:
                    c = knockedDown || paralyzed ? DownGlow * (8f + 5f * Mathf.Sin(Time.time * 18f)) : HuntGlow * 0.5f;
                    break;
                default:
                    c = HuntGlow;
                    break;
            }
            SetHead(c);
        }

        void SetHead(Color emissive) => visual.Set(headLamp, emissive);

        // ---------- 测试入口 ----------

        /// <summary>测试用：把狗放到指定位置和朝向，并停止巡逻（原地不动，朝向不变）。</summary>
        public void DebugPlace(Vector3 position, Vector3 forward)
        {
            patrolWaypoints = new Vector3[0];
            if (OnMesh)
            {
                agent.Warp(position);
                agent.ResetPath();
            }
            forward.y = 0f;
            if (forward.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(forward);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, T.detectionRadius);
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, T.pounceRange);
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(transform.position, T.packCallRadius);
        }
    }
}
