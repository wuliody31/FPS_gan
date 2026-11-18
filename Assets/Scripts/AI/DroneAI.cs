using System.Collections.Generic;
using UnityEngine;
using FPSGan.Core;
using FPSGan.Gameplay;
using FPSGan.Objectives;

namespace FPSGan.AI
{
    /// <summary>
    /// 无人机（SPEC §7.2、§7.4）。数值全部来自 CombatConfig.drone。
    ///
    /// 状态机：悬停巡逻 / 搜索（未察觉）→ 盘旋 → 预警（红光，悬停）→ 俯冲点射 → 拉升 → 盘旋…；被击落或被 EMP 命中 → 坠毁。
    ///
    /// 不走 NavMesh：纯运动学飞行，始终高于 minAltitude（比最高的掩体高），前方有障碍物就贴着表面滑过去并抬高。
    /// 侦测和狗是同一套三条通道（视觉带警觉度 / 脚步 / 枪声），只是看得更远；自己发现目标后会叫醒附近的敌人。
    /// 目标：正在读 relay 的人优先，其次最近的小队成员。
    /// 子弹只做一半预判：横着跑的人打不中，站着读条的人躲不掉——所以读条时得有人把它打下来。
    /// 预警的 0.6 s 里它悬停不动，是最好打的时候。
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class DroneAI : MonoBehaviour, IEnemy, IEmpTarget, IDamageModifier
    {
        public enum DroneState { Patrol, Search, Orbit, Warn, Strafe, Climb, Crashing, Dead }

        [Tooltip("数值来源，由 SceneBuilder / 刷怪方赋值；为空时用代码默认值")]
        public CombatConfig config;
        [Tooltip("悬停巡逻的路点（只用 x / z，高度取 drone.patrolHeight）。为空则原地悬停、慢慢转头")]
        public Vector3[] patrolWaypoints = new Vector3[0];

        /// <summary>场上所有还在飞的无人机。</summary>
        public static readonly List<DroneAI> All = new List<DroneAI>();
        public static event System.Action<DroneAI, DroneState> StateChanged;
        /// <summary>打出一发子弹。</summary>
        public static event System.Action<DroneAI> Fired;
        /// <summary>坠毁落地：(落点)。</summary>
        public static event System.Action<Vector3> Crashed;

        public DroneState State { get; private set; } = DroneState.Patrol;
        public Health Target => target;
        public int ShotsFired { get; private set; }
        /// <summary>是怎么发现目标的：vision / footsteps / loud / hit / pack / drone / alarm。</summary>
        public string DetectReason => detectReason;

        // ---- IEnemy ----
        public Health Health => health;
        public string Kind => "drone";
        public bool IsAlive => State != DroneState.Crashing && State != DroneState.Dead;
        public bool IsUnaware => State == DroneState.Patrol || State == DroneState.Search;
        public float Suspicion { get; private set; }
        public int ThreatPoints => config != null ? config.alarm.droneThreat : AlarmTuning.Default.droneThreat;
        public Vector3 AimPoint => transform.position;
        public void Alert(Health who, string reason) => BecomeAware(who, reason);

        DroneTuning T => config != null ? config.drone : DroneTuning.Default;

        Health health;
        Renderer eyeRenderer;
        MaterialPropertyBlock mpb;
        GameState subscribedTo;

        Health target;
        Health suspect;
        string detectReason = "unknown";
        Vector3 velocity;
        float stateTimer;
        float retargetTimer;

        int patrolIndex;
        float patrolWait;
        Vector3 searchAnchor;
        Vector3 searchGoal;
        float wanderTimer;

        float orbitRadius, orbitHeight, orbitDir = 1f;
        float nextAttackTime;
        Vector3 diveGoal;
        int shotsLeft;
        float nextShotTime;
        float burstEndTime;

        bool pendingCall;
        float callTimer;
        bool holdFacing;

        Vector3 lastTargetPos;
        Health lastTarget;
        Vector3 targetVelocity;
        Vector3 spin;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            All.Clear();
            StateChanged = null;
            Fired = null;
            Crashed = null;
        }

        void Awake()
        {
            health = GetComponent<Health>();
            health.maxHP = T.maxHP;
            health.currentHP = T.maxHP;
            health.Damaged += OnDamaged;
            health.Died += OnDied;

            var eye = transform.Find("Eye");
            if (eye != null) eyeRenderer = eye.GetComponent<Renderer>();
            mpb = new MaterialPropertyBlock();
            orbitDir = Random.value < 0.5f ? -1f : 1f;
            PickOrbit();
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

        /// <summary>alert（切断 A）：巡逻变搜索——还没察觉的无人机离开固定路线，在自己那一片游荡。</summary>
        void OnRelayCut(string relayId)
        {
            if (relayId == "A" && isActiveAndEnabled && State == DroneState.Patrol) Investigate(transform.position);
        }

        void Update()
        {
            if (State == DroneState.Dead) return;
            float dt = Time.deltaTime;
            stateTimer += dt;

            if (State == DroneState.Crashing)
            {
                TickCrash(dt);
                return;
            }

            if (pendingCall)
            {
                callTimer -= dt;
                if (callTimer <= 0f)
                {
                    pendingCall = false;
                    EnemyRegistry.AlertNearby(transform.position, T.callRadius, target, "drone", this);
                }
            }

            if (IsUnaware)
            {
                TickUnaware(dt);
                UpdateEye();
                return;
            }

            retargetTimer -= dt;
            bool committed = State == DroneState.Warn || State == DroneState.Strafe; // 预警和俯冲途中不换目标
            if (!committed && (retargetTimer <= 0f || target == null || target.IsDead))
            {
                retargetTimer = 0.5f;
                target = PickTarget() ?? target;
            }
            if (target == null || (target.IsDead && !committed))
            {
                Fly(transform.position, 0f, dt); // 小队全灭：原地悬停
                UpdateEye();
                return;
            }

            TrackTargetVelocity(dt);
            switch (State)
            {
                case DroneState.Orbit: TickOrbit(dt); break;
                case DroneState.Warn: TickWarn(dt); break;
                case DroneState.Strafe: TickStrafe(dt); break;
                case DroneState.Climb: TickClimb(dt); break;
            }
            UpdateEye();
        }

        // ---------- 未察觉：悬停巡逻 / 搜索 ----------

        void TickUnaware(float dt)
        {
            if (Sense(dt, out var found, out var reason))
            {
                BecomeAware(found, reason);
                return;
            }

            // 警觉度过半：停下来盯着看（灯变黄）。这是给玩家的预警
            if (suspect != null && Suspicion >= 0.5f)
            {
                Fly(transform.position, 0f, dt);
                Face(suspect.transform.position, dt);
                return;
            }

            if (State == DroneState.Patrol)
            {
                if (patrolWaypoints.Length == 0)
                {
                    Fly(Air(transform.position, T.patrolHeight), T.patrolSpeed, dt);
                    if (!holdFacing) transform.Rotate(0f, 20f * dt, 0f, Space.World); // 原地悬停：慢慢转头扫视
                    return;
                }

                Vector3 goal = Air(patrolWaypoints[patrolIndex], T.patrolHeight);
                if (FlatDistance(transform.position, goal) < 0.8f)
                {
                    Fly(goal, T.patrolSpeed, dt);
                    patrolWait += dt;
                    if (patrolWait >= T.patrolPause)
                    {
                        patrolWait = 0f;
                        patrolIndex = (patrolIndex + 1) % patrolWaypoints.Length;
                    }
                }
                else
                {
                    Fly(goal, T.patrolSpeed, dt);
                    FaceVelocity(dt);
                }
            }
            else
            {
                // 搜索：先飞到出事的地点，再在附近转
                wanderTimer -= dt;
                if (wanderTimer <= 0f)
                {
                    wanderTimer = Random.Range(3f, 5f);
                    Vector2 r = Random.insideUnitCircle * T.searchRadius;
                    searchGoal = Air(searchAnchor + new Vector3(r.x, 0f, r.y), T.patrolHeight);
                }
                Fly(searchGoal, T.searchSpeed, dt);
                FaceVelocity(dt);
            }
        }

        /// <summary>感官判定（和狗同一套规则，距离不同）。返回 true 表示已确认目标。</summary>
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
                if (m == null || m.IsDead) continue;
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
            if (SquadNoise.LoudHeardAt(transform.position, T.loudRadius, T.loudMemory))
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
            SquadLight.IsLit(m.transform.position) ? T.visionRadius : T.blackoutVisionRadius;

        bool HasLineOfSight(Health m)
        {
            if (!Physics.Linecast(transform.position, Center(m), out var hit, ~0, QueryTriggerInteraction.Ignore)) return true;
            // 只有场景几何体挡视线；打到角色不算遮挡
            return hit.collider.GetComponentInParent<Health>() != null;
        }

        // ---------- 确认目标、外部触发 ----------

        void BecomeAware(Health who, string reason)
        {
            if (!IsUnaware) return;
            target = who != null ? who : PickTarget();
            detectReason = reason;
            Suspicion = 1f;
            nextAttackTime = Time.time + T.firstAttackDelay;
            PickOrbit();
            SetState(DroneState.Orbit);

            // 只有靠自己发现目标的才报点；被叫来的、被警报惊动的不再往外传
            if (reason == "vision" || reason == "footsteps" || reason == "hit")
            {
                pendingCall = true;
                callTimer = 0.5f;
            }
        }

        /// <summary>外部触发：立刻进入战斗（警报波次刷出来的、测试）。</summary>
        public void ForceAware(Health who, string reason) => BecomeAware(who, reason);

        /// <summary>外部触发：未察觉的无人机飞去某个地点上空搜索。搜索途中仍按正常规则侦测。</summary>
        public void Investigate(Vector3 point)
        {
            if (!IsUnaware) return;
            searchAnchor = point;
            searchAnchor.y = 0f;
            searchGoal = Air(searchAnchor, T.patrolHeight);
            wanderTimer = FlatDistance(transform.position, searchAnchor) / Mathf.Max(1f, T.searchSpeed) + 1f;
            if (State != DroneState.Search) SetState(DroneState.Search);
        }

        /// <summary>正在读 relay 的人优先（SPEC §7.2），其次最近的小队成员。</summary>
        Health PickTarget()
        {
            bool reading = false;
            foreach (var r in RelayObjective.All)
                if (r != null && r.IsInteracting) { reading = true; break; }

            Health best = null;
            float bestDist = float.MaxValue;
            foreach (var m in SquadRegistry.Members)
            {
                if (m == null || m.IsDead) continue;
                if (reading && m.CompareTag("Player")) return m; // 读条的只能是玩家
                float d = FlatDistance(transform.position, m.transform.position);
                if (d < bestDist) { bestDist = d; best = m; }
            }
            return best;
        }

        // ---------- 战斗 ----------

        void PickOrbit()
        {
            orbitRadius = Random.Range(T.orbitRadiusMin, T.orbitRadiusMax);
            orbitHeight = Mathf.Max(T.minAltitude, Random.Range(T.orbitHeightMin, T.orbitHeightMax));
        }

        /// <summary>盘旋圈上、当前位置前方一小段弧的那个点。朝它飞就会一边绕一边收敛到圈上。</summary>
        Vector3 OrbitGoal()
        {
            Vector3 tp = target.transform.position;
            Vector3 rel = transform.position - tp;
            float ang = new Vector2(rel.x, rel.z).sqrMagnitude > 0.01f ? Mathf.Atan2(rel.z, rel.x) : 0f;
            ang += orbitDir * Mathf.Clamp(T.orbitSpeed / Mathf.Max(1f, orbitRadius), 0.2f, 1.2f);
            return new Vector3(tp.x + Mathf.Cos(ang) * orbitRadius, orbitHeight, tp.z + Mathf.Sin(ang) * orbitRadius);
        }

        void TickOrbit(float dt)
        {
            Vector3 goal = OrbitGoal();
            // 离盘旋圈还远（刚刷出来 / 目标跑开了）：加速赶过去
            bool far = FlatDistance(transform.position, target.transform.position) > orbitRadius + 8f;
            Fly(goal, far ? T.diveSpeed : T.orbitSpeed, dt, arrive: false);
            Face(target.transform.position, dt);

            if (Time.time >= nextAttackTime && !far && HasLineOfSight(target))
                SetState(DroneState.Warn);
        }

        void TickWarn(float dt)
        {
            Fly(transform.position, 0f, dt); // 悬停
            Face(target.transform.position, dt);
            if (stateTimer < T.warnTime) return;

            Vector3 tp = target.transform.position;
            Vector3 from = transform.position - tp;
            from.y = 0f;
            float d = from.magnitude;
            Vector3 outward = d > 0.1f ? from / d : -transform.forward;
            diveGoal = new Vector3(tp.x, 0f, tp.z) + outward * Mathf.Min(d, T.strafeStopDistance)
                       + Vector3.up * Mathf.Max(T.minAltitude, T.strafeAltitude);
            shotsLeft = Mathf.Max(1, T.burstShots);
            nextShotTime = Time.time + 0.12f;
            SetState(DroneState.Strafe);
        }

        void TickStrafe(float dt)
        {
            Fly(diveGoal, T.diveSpeed, dt, arrive: true, accelScale: 2.5f);
            Face(target.transform.position, dt);

            if (shotsLeft > 0 && Time.time >= nextShotTime)
            {
                Fire();
                shotsLeft--;
                nextShotTime = Time.time + T.burstInterval;
                if (shotsLeft == 0) burstEndTime = Time.time;
            }
            if (shotsLeft <= 0 && Time.time >= burstEndTime + 0.25f)
            {
                nextAttackTime = Time.time + T.cooldown;
                PickOrbit();
                SetState(DroneState.Climb);
            }
        }

        void TickClimb(float dt)
        {
            Fly(OrbitGoal(), T.orbitSpeed * 1.5f, dt, arrive: false);
            Face(target.transform.position, dt);
            if (transform.position.y >= orbitHeight - 0.7f || stateTimer > 1.5f) SetState(DroneState.Orbit);
        }

        void Fire()
        {
            Vector3 origin = transform.position + Vector3.down * 0.25f;
            Vector3 aim = Center(target);
            // 只按 bulletLead 的比例预判：目标横着跑，子弹落在它身后
            float flight = Vector3.Distance(origin, aim) / Mathf.Max(1f, T.bulletSpeed);
            aim += targetVelocity * (flight * T.bulletLead);
            Vector3 dir = Ballistics.Deviate(aim - origin, T.aimErrorDeg);
            EnemyBullet.Spawn(origin, dir * T.bulletSpeed, T.bulletDamage, gameObject);
            ShotsFired++;
            Fired?.Invoke(this);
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

        // ---------- 飞行 ----------

        /// <summary>朝 goal 飞。arrive = 快到时减速停住；否则保持速度（盘旋时目标点一直在前面）。</summary>
        void Fly(Vector3 goal, float speed, float dt, bool arrive = true, float accelScale = 1f)
        {
            Vector3 to = goal - transform.position;
            float dist = to.magnitude;
            Vector3 desired = dist > 0.05f ? to / dist * speed : Vector3.zero;
            if (arrive) desired *= Mathf.Clamp01(dist / 3f);
            velocity = Vector3.MoveTowards(velocity, desired, T.acceleration * accelScale * dt);
            Avoid();

            Vector3 p = transform.position + velocity * dt;
            if (p.y < T.minAltitude)
            {
                p.y = T.minAltitude;
                velocity.y = Mathf.Max(0f, velocity.y);
            }
            transform.position = p;
        }

        /// <summary>前方有场景几何体（比它飞得还高的东西：通信塔）：贴着表面滑过去，并且往上抬。</summary>
        void Avoid()
        {
            float speed = velocity.magnitude;
            if (speed < 0.5f) return;
            float look = Mathf.Max(2f, speed * 0.5f);
            if (!Physics.SphereCast(transform.position, 0.7f, velocity / speed, out var hit, look, ~0, QueryTriggerInteraction.Ignore)) return;
            if (hit.normal.y > 0.7f) return;                                    // 地面：由最低高度管
            if (hit.collider.GetComponentInParent<Health>() != null) return;    // 角色不算障碍
            velocity = Vector3.ProjectOnPlane(velocity, hit.normal) + (hit.normal + Vector3.up).normalized * (speed * 0.6f);
        }

        void Face(Vector3 point, float dt)
        {
            Vector3 dir = point - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 6f * dt);
        }

        void FaceVelocity(float dt)
        {
            Vector3 v = velocity;
            v.y = 0f;
            if (v.sqrMagnitude > 0.25f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(v), 4f * dt);
        }

        static Vector3 Air(Vector3 groundPoint, float height) => new Vector3(groundPoint.x, height, groundPoint.z);

        static Vector3 Center(Health m)
        {
            var col = m.GetComponent<Collider>();
            return col != null ? col.bounds.center : m.transform.position + Vector3.up;
        }

        static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f; b.y = 0f;
            return Vector3.Distance(a, b);
        }

        void SetState(DroneState next)
        {
            bool wasUnaware = IsUnaware;
            State = next;
            stateTimer = 0f;

            bool nowUnaware = next == DroneState.Patrol || next == DroneState.Search;
            if (wasUnaware && !nowUnaware && next != DroneState.Crashing && next != DroneState.Dead)
                GameState.Instance?.NotifyDetected($"{name} ({detectReason})");

            StateChanged?.Invoke(this, next);
        }

        // ---------- 伤害、EMP、坠毁 ----------

        public float DamageMultiplierFrom(GameObject attacker) => IsUnaware ? T.assassinMultiplier : 1f;

        void OnDamaged(float dmg, float remaining)
        {
            if (!IsAlive || remaining <= 0f) return; // 致命一击不改状态，免得暗杀时误报"被发现"
            if (IsUnaware) BecomeAware(null, "hit");
        }

        /// <summary>EMP：立即失控坠毁（SPEC §7.6）。</summary>
        public void OnEmp(Vector3 center)
        {
            if (!IsAlive) return;
            health.TakeDamage(9999f, transform.position, Vector3.up, null);
        }

        void OnDied()
        {
            if (!IsAlive) return;
            All.Remove(this);
            SetState(DroneState.Crashing);
            EnemyRegistry.NotifyKilled(this);
            foreach (var col in GetComponentsInChildren<Collider>()) col.enabled = false;
            SetEye(Color.black);
            velocity.y = Mathf.Min(velocity.y, 0f);
            spin = Random.onUnitSphere * 360f;
        }

        void TickCrash(float dt)
        {
            velocity += Vector3.down * (20f * dt);
            transform.Rotate(spin * dt, Space.World);

            Vector3 step = velocity * dt;
            float dist = step.magnitude;
            if (dist > 0.0001f &&
                Physics.Raycast(transform.position, step / dist, out var hit, dist + 0.3f, ~0, QueryTriggerInteraction.Ignore) &&
                hit.collider.GetComponentInParent<Health>() == null)
            {
                transform.position = hit.point + hit.normal * 0.2f;
                Impact();
                return;
            }
            transform.position += step;
            if (transform.position.y <= 0.2f || stateTimer > 5f) Impact();
        }

        /// <summary>落地：砸伤落点附近的敌人（不伤小队），留一会儿残骸。</summary>
        void Impact()
        {
            SetState(DroneState.Dead);
            Vector3 c = transform.position;
            foreach (var e in EnemyRegistry.All.ToArray()) // 先拷贝：被砸死的会从登记表里消失
            {
                if (e == null || (e as Object) == null || !e.IsAlive || e.Health == null) continue;
                if (Vector3.Distance(e.AimPoint, c) > T.crashRadius) continue;
                e.Health.TakeDamage(T.crashDamage, e.AimPoint, Vector3.up, gameObject);
            }
            ExplosionFlash.Spawn(c, T.crashRadius * 0.8f, new Color(8f, 4f, 1f), 0.25f);
            Crashed?.Invoke(c);
            Destroy(gameObject, 2f);
        }

        // ---------- 眼灯：状态提示 ----------

        static readonly int EmissiveId = Shader.PropertyToID("_EmissiveColor");
        static readonly Color IdleGlow = new Color(0.2f, 0.7f, 1f) * 1.5f;
        static readonly Color SuspectGlow = new Color(1f, 0.85f, 0.1f) * 10f;
        static readonly Color HuntGlow = new Color(1f, 0.12f, 0.08f) * 5f;
        static readonly Color WarnGlow = new Color(1f, 0.05f, 0.02f);

        void UpdateEye()
        {
            Color c;
            switch (State)
            {
                case DroneState.Patrol:
                case DroneState.Search:
                    c = Color.Lerp(IdleGlow, SuspectGlow, Suspicion);
                    break;
                case DroneState.Warn:
                    c = WarnGlow * (40f + 30f * Mathf.Sin(Time.time * 40f)); // 俯冲预警：高亮快闪
                    break;
                case DroneState.Strafe:
                    c = WarnGlow * 60f;
                    break;
                default:
                    c = HuntGlow;
                    break;
            }
            SetEye(c);
        }

        void SetEye(Color emissive)
        {
            if (eyeRenderer == null) return;
            eyeRenderer.GetPropertyBlock(mpb);
            mpb.SetColor(EmissiveId, emissive);
            eyeRenderer.SetPropertyBlock(mpb);
        }

        // ---------- 测试入口 ----------

        /// <summary>测试用：放到指定位置和朝向，并停止巡逻（原地悬停）。</summary>
        public void DebugPlace(Vector3 position, Vector3 forward)
        {
            patrolWaypoints = new Vector3[0];
            holdFacing = true;
            transform.position = position;
            velocity = Vector3.zero;
            forward.y = 0f;
            if (forward.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(forward);
        }

        /// <summary>测试用：跳过冷却，下一帧就可以开始预警。</summary>
        public void DebugAttackNow() => nextAttackTime = Time.time;

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, T.visionRadius);
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(transform.position, T.callRadius);
        }
    }
}
