using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using FPSGan.Core;
using FPSGan.Gameplay;

namespace FPSGan.AI
{
    /// <summary>
    /// 枪兵：持枪的人形机器人（v0.7 按试玩反馈新增）。数值全部来自 CombatConfig.gunner。
    ///
    /// 状态机：巡逻 / 搜索（未察觉）→ 索敌 → 推进（走到看得见目标的射程内；目标贴上来就后退）
    ///         → 瞄准（激光 + 面罩变亮，这是预警）→ 点射（可见弹道）→ 横向换位 → 推进…；受击硬直 / EMP 瘫痪；死亡。
    ///
    /// 它和狗相反：不往脸上冲，隔着十几二十米打你。对付它要么抢在瞄准的那 0.6 s 里打断它（单发 ≥ 18 伤害），
    /// 要么让掩体挡在中间（子弹和视线都会被场景挡住），要么横着走（子弹只做一部分预判）。
    /// 侦测规则和狗相同（EnemySense）。自己发现目标的会呼叫附近的同伴。EMP 让它瘫痪，瘫痪和未察觉时可以处决。
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent), typeof(Health))]
    public class GunnerAI : MonoBehaviour, IEnemy, IEmpTarget, IDamageModifier, IExecutable
    {
        public enum GunnerState { Patrol, Investigate, Alert, Advance, Aim, Burst, Reposition, Stunned, Dead }

        [Tooltip("数值来源，由 SceneBuilder / 刷怪方赋值；为空时用代码默认值")]
        public CombatConfig config;
        public Vector3[] patrolWaypoints = new Vector3[0];

        /// <summary>场上所有存活且激活的枪兵。</summary>
        public static readonly List<GunnerAI> All = new List<GunnerAI>();
        public static event System.Action<GunnerAI, GunnerState> StateChanged;
        /// <summary>打出一发子弹。</summary>
        public static event System.Action<GunnerAI> Fired;

        public GunnerState State { get; private set; } = GunnerState.Patrol;
        public Health Target => target;
        public int ShotsFired { get; private set; }
        /// <summary>是怎么发现目标的：vision / footsteps / loud / hit / pack / drone / radio / alarm / emp。</summary>
        public string DetectReason => detectReason;
        /// <summary>被 EMP 瘫痪中：动不了、可处决。</summary>
        public bool IsParalyzed => State == GunnerState.Stunned && paralyzed;
        public bool CanBeExecuted => IsParalyzed || IsUnaware;
        /// <summary>正在瞄准或者朝 who 点射（HUD 的提示和 bot 的横移用）。</summary>
        public bool IsAimingAt(Health who) => who != null && target == who && (State == GunnerState.Aim || State == GunnerState.Burst);

        // ---- IEnemy ----
        public Health Health => health;
        public string Kind => "gunner";
        public bool IsAlive => State != GunnerState.Dead;
        public bool IsUnaware => State == GunnerState.Patrol || State == GunnerState.Investigate;
        public float Suspicion => IsUnaware ? sense.Suspicion : 1f;
        public int ThreatPoints => config != null ? config.alarm.gunnerThreat : AlarmTuning.Default.gunnerThreat;
        public Vector3 AimPoint => transform.position + Vector3.up * 1.1f;
        public void Alert(Health who, string reason) => BecomeAware(who, reason);

        GunnerTuning T => config != null ? config.gunner : GunnerTuning.Default;

        readonly EnemySense sense = new EnemySense();
        NavMeshAgent agent;
        Health health;
        Renderer visorRenderer;
        MaterialPropertyBlock mpb;
        LineRenderer laser;
        GameState subscribedTo;

        Health target;
        string detectReason = "unknown";
        float stateTimer;
        float retargetTimer;
        float destTimer;
        float cooldownTimer;
        float stunDuration;
        float staggerImmunity;
        bool paralyzed;
        float lostSightTime;

        int patrolIndex;
        float patrolWait;
        Vector3 investigatePoint;
        float wanderTimer;

        int shotsLeft;
        float nextShotTime;
        float lastShotTime;
        Vector3 sidestepGoal;
        float sidestepSign = 1f;

        bool pendingCall;
        float callTimer;

        Vector3 lastTargetPos;
        Health lastTarget;
        Vector3 targetVelocity;

        static Material laserMat;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            All.Clear();
            StateChanged = null;
            Fired = null;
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
            agent.stoppingDistance = 0.3f;
            agent.baseOffset = 0f;
            agent.radius = 0.35f;
            agent.height = 1.8f;
            agent.updateRotation = false; // 朝向自己管：交战时始终面朝目标（后退、横移时也是）

            var head = transform.Find("Head");
            if (head != null) visorRenderer = head.GetComponent<Renderer>();
            mpb = new MaterialPropertyBlock();
            sidestepSign = Random.value < 0.5f ? -1f : 1f;

            // 瞄准激光：运行时才建，不存进场景
            var lg = new GameObject("Laser");
            lg.transform.SetParent(transform, false);
            laser = lg.AddComponent<LineRenderer>();
            if (laserMat == null)
            {
                laserMat = new Material(Shader.Find("HDRP/Unlit")) { hideFlags = HideFlags.DontSave };
                if (laserMat.HasProperty("_UnlitColor")) laserMat.SetColor("_UnlitColor", new Color(1f, 0.1f, 0.05f) * 3f);
            }
            laser.sharedMaterial = laserMat;
            laser.startWidth = 0.03f;
            laser.endWidth = 0.03f;
            laser.useWorldSpace = true;
            laser.positionCount = 2;
            laser.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            laser.receiveShadows = false;
            laser.enabled = false;
        }

        void OnEnable()
        {
            if (State == GunnerState.Dead) return;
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
            if (State == GunnerState.Patrol && patrolWaypoints.Length > 0 && OnMesh)
                agent.SetDestination(patrolWaypoints[0]);
        }

        void OnDestroy()
        {
            if (subscribedTo != null) subscribedTo.RelayCut -= OnRelayCut;
        }

        /// <summary>alert（切断 A）：巡逻变搜索——还没察觉的离开固定路线，在自己那一片游荡。</summary>
        void OnRelayCut(string relayId)
        {
            if (relayId == "A" && isActiveAndEnabled && State == GunnerState.Patrol) Investigate(transform.position);
        }

        bool OnMesh => agent.enabled && agent.isOnNavMesh;
        Vector3 Eye => transform.position + Vector3.up * 1.6f;
        Vector3 Muzzle => transform.position + Vector3.up * 1.3f + transform.forward * 0.7f + transform.right * 0.2f;

        void Stop(bool stopped)
        {
            if (OnMesh) agent.isStopped = stopped;
        }

        void Update()
        {
            if (State == GunnerState.Dead) return;

            float dt = Time.deltaTime;
            stateTimer += dt;
            cooldownTimer -= dt;
            staggerImmunity -= dt;

            if (pendingCall)
            {
                callTimer -= dt;
                if (callTimer <= 0f)
                {
                    pendingCall = false;
                    EnemyRegistry.AlertNearby(transform.position, T.callRadius, target, "radio", this);
                }
            }

            if (IsUnaware)
            {
                TickUnaware(dt);
                UpdateVisor();
                return;
            }

            retargetTimer -= dt;
            bool committed = State == GunnerState.Aim || State == GunnerState.Burst; // 瞄准和点射途中不换目标
            if (!committed && (retargetTimer <= 0f || target == null || target.IsDead))
            {
                retargetTimer = 0.5f;
                target = PickTarget() ?? target;
            }
            if (target == null || (target.IsDead && !committed))
            {
                Stop(true); // 小队全灭：原地待着
                laser.enabled = false;
                UpdateVisor();
                return;
            }

            TrackTargetVelocity(dt);
            float dist = FlatDistance(transform.position, target.transform.position);

            switch (State)
            {
                case GunnerState.Alert:
                    Stop(true);
                    Face(target.transform.position, dt);
                    if (stateTimer > 0.3f) SetState(GunnerState.Advance);
                    break;
                case GunnerState.Advance:
                    TickAdvance(dist, dt);
                    break;
                case GunnerState.Aim:
                    TickAim(dt);
                    break;
                case GunnerState.Burst:
                    TickBurst(dt);
                    break;
                case GunnerState.Reposition:
                    Face(target.transform.position, dt);
                    if (stateTimer >= T.repositionTime ||
                        (OnMesh && !agent.pathPending && agent.remainingDistance < 0.5f))
                        SetState(GunnerState.Advance);
                    break;
                case GunnerState.Stunned:
                    if (stateTimer >= stunDuration)
                    {
                        paralyzed = false;
                        staggerImmunity = T.staggerImmunity;
                        SetState(GunnerState.Advance);
                    }
                    break;
            }

            UpdateLaser();
            UpdateVisor();
        }

        // ---------- 未察觉：巡逻 / 搜索 ----------

        void TickUnaware(float dt)
        {
            var p = new SenseParams
            {
                visionRadius = T.visionRadius, blackoutVisionRadius = T.blackoutVisionRadius, visionHalfAngle = T.visionHalfAngle,
                hearWalk = T.hearWalk, hearCrouch = T.hearCrouch, hearSprint = T.hearSprint,
                loudRadius = T.loudRadius, loudMemory = T.loudMemory,
                sightNearDistance = T.sightNearDistance, sightConfirmNear = T.sightConfirmNear, sightConfirmFar = T.sightConfirmFar,
                crouchSightMultiplier = T.crouchSightMultiplier, suspicionDecay = T.suspicionDecay,
            };
            if (sense.Tick(Eye, transform.forward, p, dt, out var found, out var reason))
            {
                BecomeAware(found, reason);
                return;
            }

            // 警觉度过半：停下来盯着看。这是给玩家的预警
            bool staring = sense.Suspect != null && sense.Suspicion >= T.stareThreshold;
            Stop(staring);
            if (staring)
            {
                Face(sense.Suspect.transform.position, dt);
                return;
            }

            if (!OnMesh) return;
            FaceVelocity(dt);
            if (State == GunnerState.Patrol)
            {
                if (patrolWaypoints.Length == 0) return;
                if (!agent.pathPending && agent.remainingDistance < 1f)
                {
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
                // 搜索：先走到出事的地点，再在附近转
                wanderTimer -= dt;
                if (!agent.pathPending && agent.remainingDistance < 2f && wanderTimer <= 0f)
                {
                    wanderTimer = 3f;
                    Vector2 r = Random.insideUnitCircle * 6f;
                    agent.SetDestination(investigatePoint + new Vector3(r.x, 0f, r.y));
                }
            }
        }

        void BecomeAware(Health who, string reason)
        {
            if (State == GunnerState.Dead || !IsUnaware) return;
            target = who != null ? who : PickTarget();
            detectReason = reason;
            sense.Confirm();
            SetState(GunnerState.Alert);

            // 只有靠自己发现目标的才呼叫；被叫来的、被警报惊动的不再往外传
            if (reason == "vision" || reason == "footsteps" || reason == "hit")
            {
                pendingCall = true;
                callTimer = T.callDelay;
            }
        }

        /// <summary>外部触发：立刻进入战斗（警报波次刷出来的、测试）。</summary>
        public void ForceAware(Health who, string reason) => BecomeAware(who, reason);

        /// <summary>外部触发：未察觉的走去某个地点搜索。搜索途中仍按正常规则侦测。</summary>
        public void Investigate(Vector3 point)
        {
            if (!IsUnaware || !OnMesh) return;
            investigatePoint = point;
            wanderTimer = 0f;
            if (State != GunnerState.Investigate) SetState(GunnerState.Investigate);
            agent.speed = T.patrolSpeed * T.searchSpeedMultiplier;
            agent.isStopped = false;
            agent.SetDestination(point);
        }

        /// <summary>最近的存活小队成员。</summary>
        Health PickTarget()
        {
            Health best = null;
            float bestDist = float.MaxValue;
            foreach (var m in SquadRegistry.Members)
            {
                if (m == null || m.IsDead) continue;
                float d = FlatDistance(transform.position, m.transform.position);
                if (d < bestDist) { bestDist = d; best = m; }
            }
            return best;
        }

        // ---------- 战斗 ----------

        /// <summary>枪口到目标之间有没有被场景挡住。子弹会穿过别的敌人，所以打到角色不算挡。</summary>
        bool HasLineOfFire(Health m) => EnemySense.CanSee(transform.position + Vector3.up * 1.3f, m);

        void TickAdvance(float dist, float dt)
        {
            agent.speed = T.moveSpeed;
            Face(target.transform.position, dt);
            bool clear = HasLineOfFire(target);

            if (dist < T.retreatDistance)
            {
                // 目标贴上来了：后退着拉开距离（退不动就原地打）
                Vector3 away = transform.position - target.transform.position;
                away.y = 0f;
                if (away.sqrMagnitude < 0.01f) away = -transform.forward;
                MoveTo(transform.position + away.normalized * 4f, dt);
                if (clear && cooldownTimer <= 0f) SetState(GunnerState.Aim);
                return;
            }

            if (dist <= T.engageRange && clear)
            {
                Stop(true);
                if (cooldownTimer <= 0f) SetState(GunnerState.Aim);
                return;
            }

            MoveTo(target.transform.position, dt);
        }

        void MoveTo(Vector3 goal, float dt)
        {
            if (!OnMesh) return;
            Stop(false);
            destTimer -= dt;
            if (destTimer > 0f) return;
            destTimer = 0.25f;
            agent.SetDestination(goal);
        }

        void TickAim(float dt)
        {
            Stop(true);
            Face(target.transform.position, dt);

            // 瞄准途中目标躲到掩体后面：等一小会儿，还看不见就放弃这一轮去找角度
            if (HasLineOfFire(target)) lostSightTime = 0f;
            else if ((lostSightTime += dt) > 0.4f)
            {
                SetState(GunnerState.Advance);
                return;
            }

            if (stateTimer < T.aimTime) return;
            shotsLeft = Mathf.Max(1, T.burstShots);
            nextShotTime = Time.time;
            SetState(GunnerState.Burst);
        }

        void TickBurst(float dt)
        {
            Stop(true);
            Face(target.transform.position, dt);

            if (shotsLeft > 0 && Time.time >= nextShotTime)
            {
                Fire();
                shotsLeft--;
                nextShotTime = Time.time + T.burstInterval;
                lastShotTime = Time.time;
            }
            if (shotsLeft > 0 || Time.time < lastShotTime + 0.15f) return;

            cooldownTimer = T.burstCooldown;
            PickSidestep();
            SetState(GunnerState.Reposition);
        }

        void Fire()
        {
            Vector3 origin = Muzzle;
            Vector3 aim = EnemySense.Center(target);
            // 只按 bulletLead 的比例预判：横着走的人，子弹落在身后
            float flight = Vector3.Distance(origin, aim) / Mathf.Max(1f, T.bulletSpeed);
            aim += targetVelocity * (flight * T.bulletLead);
            Vector3 dir = Ballistics.Deviate(aim - origin, T.aimErrorDeg);
            EnemyBullet.Spawn(origin, dir * T.bulletSpeed, T.bulletDamage, gameObject);
            ShotsFired++;
            Fired?.Invoke(this);
        }

        /// <summary>打完一轮横向挪一段：这一次往左、下一次往右，别站成靶子。</summary>
        void PickSidestep()
        {
            sidestepSign = -sidestepSign;
            Vector3 to = target.transform.position - transform.position;
            to.y = 0f;
            Vector3 side = Vector3.Cross(Vector3.up, to.sqrMagnitude > 0.01f ? to.normalized : transform.forward) * sidestepSign;
            sidestepGoal = transform.position + side * T.sidestepDistance;
            if (!OnMesh) return;
            if (NavMesh.SamplePosition(sidestepGoal, out var hit, 2f, NavMesh.AllAreas)) sidestepGoal = hit.position;
            agent.speed = T.moveSpeed;
            agent.isStopped = false;
            agent.SetDestination(sidestepGoal);
        }

        void TrackTargetVelocity(float dt)
        {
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

        void SetState(GunnerState next)
        {
            bool wasUnaware = IsUnaware;
            State = next;
            stateTimer = 0f;
            lostSightTime = 0f;

            bool nowUnaware = next == GunnerState.Patrol || next == GunnerState.Investigate;
            if (wasUnaware && !nowUnaware && next != GunnerState.Dead)
                GameState.Instance?.NotifyDetected($"{name} ({detectReason})");

            if (next == GunnerState.Stunned || next == GunnerState.Dead || next == GunnerState.Alert) Stop(true);
            if (next == GunnerState.Dead) agent.enabled = false;

            StateChanged?.Invoke(this, next);
        }

        void Face(Vector3 point, float dt)
        {
            Vector3 dir = point - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 10f * dt);
        }

        void FaceVelocity(float dt)
        {
            Vector3 v = agent.velocity;
            v.y = 0f;
            if (v.sqrMagnitude > 0.04f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(v), 6f * dt);
        }

        static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f; b.y = 0f;
            return Vector3.Distance(a, b);
        }

        // ---------- 伤害 ----------

        public float DamageMultiplierFrom(GameObject attacker) => IsUnaware ? T.assassinMultiplier : 1f;

        void OnDamaged(float dmg, float remaining)
        {
            if (State == GunnerState.Dead) return;
            // 致命一击不改状态：否则暗杀 / 处决会先把目标"打醒"一帧，误报潜行被打破
            if (remaining <= 0f) return;

            if (IsUnaware) BecomeAware(null, "hit");

            // 够疼的一枪会打断瞄准和点射；刚硬直过的短时间内打不出第二次
            if (dmg >= T.staggerDamage && State != GunnerState.Stunned && staggerImmunity <= 0f)
            {
                paralyzed = false;
                stunDuration = T.staggerTime;
                SetState(GunnerState.Stunned);
            }
        }

        /// <summary>EMP：瘫痪 empParalysis 秒，期间可处决。之前没察觉的，醒来时已经知道小队在哪。</summary>
        public void OnEmp(Vector3 center)
        {
            if (State == GunnerState.Dead) return;
            if (IsUnaware)
            {
                target = PickTarget();
                detectReason = "emp";
                sense.Confirm();
            }
            pendingCall = false;
            paralyzed = true;
            stunDuration = T.empParalysis;
            SetState(GunnerState.Stunned);
        }

        void OnDied()
        {
            All.Remove(this);
            SetState(GunnerState.Dead);
            EnemyRegistry.NotifyKilled(this);
            foreach (var col in GetComponentsInChildren<Collider>()) col.enabled = false;
            laser.enabled = false;

            // 占位的死亡表现：仰面倒下、面罩熄灭，过一会儿消失
            transform.rotation *= Quaternion.Euler(-85f, 0f, 0f);
            SetVisor(Color.black);
            Destroy(gameObject, 1.5f);
        }

        // ---------- 激光与面罩：状态提示 ----------

        void UpdateLaser()
        {
            bool on = (State == GunnerState.Aim || State == GunnerState.Burst) && target != null;
            laser.enabled = on;
            if (!on) return;
            laser.SetPosition(0, Muzzle);
            laser.SetPosition(1, EnemySense.Center(target));
        }

        static readonly int EmissiveId = Shader.PropertyToID("_EmissiveColor");
        static readonly Color IdleGlow = new Color(1f, 0.6f, 0.15f) * 0.8f;
        static readonly Color SuspectGlow = new Color(1f, 0.85f, 0.1f) * 8f;
        static readonly Color HuntGlow = new Color(1f, 0.12f, 0.08f) * 4f;
        static readonly Color AimGlow = new Color(1f, 0.25f, 0.15f);
        static readonly Color DownGlow = new Color(0.1f, 0.8f, 1f);

        void UpdateVisor()
        {
            Color c;
            switch (State)
            {
                case GunnerState.Patrol:
                case GunnerState.Investigate:
                    c = Color.Lerp(IdleGlow, SuspectGlow, sense.Suspicion);
                    break;
                case GunnerState.Aim:
                    c = AimGlow * Mathf.Lerp(8f, 40f, stateTimer / Mathf.Max(0.01f, T.aimTime)); // 越亮越接近开火
                    break;
                case GunnerState.Burst:
                    c = AimGlow * 40f;
                    break;
                case GunnerState.Stunned:
                    c = paralyzed ? DownGlow * (8f + 5f * Mathf.Sin(Time.time * 18f)) : HuntGlow * 0.5f;
                    break;
                default:
                    c = HuntGlow;
                    break;
            }
            SetVisor(c);
        }

        void SetVisor(Color emissive)
        {
            if (visorRenderer == null) return;
            visorRenderer.GetPropertyBlock(mpb);
            mpb.SetColor(EmissiveId, emissive);
            visorRenderer.SetPropertyBlock(mpb);
        }

        // ---------- 测试入口 ----------

        /// <summary>测试用：放到指定位置和朝向，并停止巡逻（原地不动，朝向不变）。</summary>
        public void DebugPlace(Vector3 position, Vector3 forward)
        {
            patrolWaypoints = new Vector3[0];
            if (OnMesh)
            {
                agent.Warp(position);
                agent.ResetPath();
            }
            else transform.position = position;
            forward.y = 0f;
            if (forward.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(forward);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, T.visionRadius);
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, T.engageRange);
        }
    }
}
