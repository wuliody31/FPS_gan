using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using FPSGan.Gameplay;

namespace FPSGan.AI
{
    /// <summary>
    /// 机器狗（SPEC §7.1）：60 HP，7 m/s，扑咬 20。
    /// 状态机：巡逻 → 索敌 → 追击 → 绕侧 → 扑咬 → 受击硬直 → 死亡。
    ///
    /// 扑咬前摇 0.4 s（可闪避/弹反），冷却 1.2 s；
    /// 后 0.2 s 是完美猛击窗口（IParryTarget.IsParryWindow）。
    /// 暗杀：未察觉状态（巡逻 / 绕侧前的追击未发现期）受伤 ×3（SPEC §7.4）。
    /// 绕侧：距目标 8–14 m 且同组 ≥ 2 只时，一只正面、一只走 ±60° 弧线。
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent), typeof(Health))]
    public class DogAI : MonoBehaviour, IDamageModifier, IParryTarget, IExecutable
    {
        public enum DogState { Patrol, Alert, Chase, Flank, Windup, Pounce, Recover, Stunned, Dead }

        [Header("数值（SPEC §7.1）")]
        public float maxHP = 60f;
        public float patrolSpeed = 2.5f;
        public float chaseSpeed = 7f;
        public float pounceRange = 3f;
        public float pounceWindup = 0.4f;
        public float parryWindowLast = 0.2f;
        public float pounceDamage = 20f;
        public float pounceLungeSpeed = 11f;
        public float cooldown = 1.2f;

        [Header("侦测（SPEC §7.4）")]
        [Tooltip("视觉距离（灯亮）；枪声也按这个半径传播")]
        public float detectionRadius = 25f;
        [Tooltip("断电且目标无光时的视觉距离")]
        public float blackoutVisionRadius = 10f;
        [Tooltip("视锥半角（度）")]
        public float visionHalfAngle = 55f;
        [Tooltip("脚步声半径：走 / 蹲 / 跑。蹲行半径必须小于处决距离 1.6 m，否则摸不到背后")]
        public float hearWalk = 5f;
        public float hearCrouch = 1.5f;
        public float hearSprint = 10f;
        [Tooltip("枪声 / 爆炸在多少秒内仍然能引来敌人")]
        public float loudMemory = 3f;

        [Header("绕侧")]
        public float flankMinDist = 8f;
        public float flankMaxDist = 14f;
        public float flankAngle = 60f;

        [Header("巡逻")]
        public Vector3[] patrolWaypoints = new Vector3[0];
        public Transform chaseTarget;

        public DogState State { get; private set; } = DogState.Patrol;
        public bool IsParryWindow { get; private set; }
        /// <summary>只有"打翻"和"未察觉"可处决；普通受击硬直（0.3 s）不算。</summary>
        public bool CanBeExecuted => (State == DogState.Stunned && knockedDown) || State == DogState.Patrol;

        /// <summary>同组狗（绕侧判定用），由 SceneBuilder / 刷怪方设置。必须是序列化字段，否则存进场景后会丢。</summary>
        public int groupSize = 1;
        public int groupIndex;
        public bool IsUnaware => State == DogState.Patrol;

        NavMeshAgent agent;
        Health health;
        float stateTimer;
        int patrolIndex;
        float cooldownTimer;
        Vector3 pounceDir;
        bool pounceHit;
        float retargetTimer;
        string detectReason = "unknown";
        float flankSign;
        bool knockedDown;

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            health = GetComponent<Health>();
            health.maxHP = maxHP;
            health.currentHP = maxHP;
            health.Damaged += OnDamaged;
            health.Died += OnDied;

            agent.speed = patrolSpeed;
            agent.stoppingDistance = 0.5f;
            agent.baseOffset = 0.5f; // 胶囊占位高 1 m，中心抬到 0.5 m 才不会半截埋在地里
        }

        void Start()
        {
            Retarget();
            flankSign = groupIndex % 4 == 1 ? 1f : -1f;
            if (patrolWaypoints.Length > 0) agent.SetDestination(patrolWaypoints[0]);
        }

        /// <summary>目标选择：距离最近的存活小队成员（SPEC §7.1）。</summary>
        void Retarget()
        {
            Transform best = null;
            float bestDist = float.MaxValue;
            foreach (var m in SquadRegistry.Members)
            {
                if (m == null || m.IsDead) continue;
                float d = FlatDistance(transform.position, m.transform.position);
                if (d < bestDist) { bestDist = d; best = m.transform; }
            }
            if (best != null) chaseTarget = best;
        }

        static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f; b.y = 0f;
            return Vector3.Distance(a, b);
        }

        void Update()
        {
            if (State == DogState.Dead) return;

            retargetTimer -= Time.deltaTime;
            if (retargetTimer <= 0f || chaseTarget == null)
            {
                retargetTimer = 0.5f;
                // 前摇和扑咬途中不换目标，避免空中转向
                if (State != DogState.Windup && State != DogState.Pounce) Retarget();
            }
            if (chaseTarget == null) return;

            cooldownTimer -= Time.deltaTime;
            stateTimer += Time.deltaTime;

            float dist = FlatDistance(transform.position, chaseTarget.position);

            switch (State)
            {
                case DogState.Patrol:
                    TickPatrol(dist);
                    break;
                case DogState.Alert:
                    if (stateTimer > 0.3f) EnterChase();
                    break;
                case DogState.Chase:
                    TickChase(dist);
                    break;
                case DogState.Flank:
                    TickFlank(dist);
                    break;
                case DogState.Windup:
                    TickWindup();
                    break;
                case DogState.Pounce:
                    TickPounce(dist);
                    break;
                case DogState.Recover:
                    if (stateTimer >= cooldown) EnterChase();
                    break;
                case DogState.Stunned:
                    if (stateTimer >= 1.5f) { knockedDown = false; EnterChase(); }
                    break;
            }
        }

        void TickPatrol(float dist)
        {
            var sensed = DetectAny();
            if (sensed != null)
            {
                chaseTarget = sensed.transform;
                SetState(DogState.Alert);
                return;
            }

            if (patrolWaypoints.Length == 0) return;
            if (!agent.pathPending && agent.remainingDistance < 1f)
            {
                patrolIndex = (patrolIndex + 1) % patrolWaypoints.Length;
                agent.SetDestination(patrolWaypoints[patrolIndex]);
            }
        }

        // ---------- 侦测 ----------
        // 三条通道，任意一条成立就算被发现：
        //   视觉：视觉距离内 + 视锥内 + 视线没被场景挡住
        //   脚步：很近的全向半径，蹲行最小
        //   枪声 / 爆炸：loudMemory 秒内、声源在 detectionRadius 内，不看朝向

        Health DetectAny()
        {
            bool heardLoud = SquadNoise.LoudHeardAt(transform.position, detectionRadius, loudMemory);
            if (heardLoud) detectReason = "loud";

            Health best = null;
            float bestDist = float.MaxValue;
            foreach (var m in SquadRegistry.Members)
            {
                if (m == null || m.IsDead) continue;
                float d = FlatDistance(transform.position, m.transform.position);
                if (!heardLoud && !CanSense(m, d)) continue;
                if (d < bestDist) { bestDist = d; best = m; }
            }
            return best;
        }

        bool CanSense(Health m, float dist)
        {
            if (dist <= FootstepRadius()) { detectReason = "footsteps"; return true; }
            if (dist > VisionRadius()) return false;

            Vector3 to = m.transform.position - transform.position;
            to.y = 0f;
            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            if (Vector3.Angle(fwd, to) > visionHalfAngle) return false;

            if (!HasLineOfSight(m)) return false;
            detectReason = "vision";
            return true;
        }

        float FootstepRadius()
        {
            switch (SquadNoise.CurrentStance)
            {
                case SquadNoise.Stance.Crouch: return hearCrouch;
                case SquadNoise.Stance.Sprint: return hearSprint;
                default: return hearWalk;
            }
        }

        /// <summary>断电后视觉距离缩短（SPEC §7.4）。手电在 M2b 接入，目前断电一律按"目标无光"算。</summary>
        float VisionRadius()
        {
            var gs = Core.GameState.Instance;
            return gs != null && gs.Blackout ? blackoutVisionRadius : detectionRadius;
        }

        bool HasLineOfSight(Health m)
        {
            var col = m.GetComponent<Collider>();
            Vector3 eye = transform.position + Vector3.up * 0.3f;
            Vector3 point = col != null ? col.bounds.center : m.transform.position + Vector3.up;
            if (!Physics.Linecast(eye, point, out var hit, ~0, QueryTriggerInteraction.Ignore)) return true;
            // 只有场景几何体挡视线；打到角色（目标本人、别的狗、别的队员）不算遮挡
            return hit.collider.GetComponentInParent<Health>() != null;
        }

        void TickChase(float dist)
        {
            agent.speed = chaseSpeed;
            agent.SetDestination(chaseTarget.position);

            if (dist <= pounceRange && cooldownTimer <= 0f) { SetState(DogState.Windup); return; }

            if (groupSize >= 2 && groupIndex % 2 == 1 &&
                dist > flankMinDist && dist < flankMaxDist)
            {
                SetState(DogState.Flank);
            }
        }

        void TickFlank(float dist)
        {
            agent.speed = chaseSpeed;
            var toTarget = (chaseTarget.position - transform.position).normalized;
            var side = Quaternion.Euler(0f, flankAngle * flankSign, 0f) * toTarget;
            agent.SetDestination(transform.position + side * 6f);

            if (dist <= pounceRange && cooldownTimer <= 0f) { SetState(DogState.Windup); return; }
            if (dist > flankMaxDist || stateTimer > 3f) EnterChase();
        }

        void TickWindup()
        {
            agent.isStopped = true;
            Face(chaseTarget.position);

            float remaining = pounceWindup - stateTimer;
            IsParryWindow = remaining <= parryWindowLast && remaining > 0f;

            if (remaining <= 0f)
            {
                IsParryWindow = false;
                pounceDir = (chaseTarget.position - transform.position);
                pounceDir.y = 0f;
                pounceDir.Normalize();
                pounceHit = false;
                SetState(DogState.Pounce);
            }
        }

        void TickPounce(float dist)
        {
            // 0.35 s 冲刺；命中判定整次冲刺只结算一次，否则每帧 20 伤害会瞬间打死人
            transform.position += pounceDir * (pounceLungeSpeed * Time.deltaTime);

            if (!pounceHit && stateTimer > 0.05f)
            {
                foreach (var m in SquadRegistry.Members)
                {
                    if (m == null || m.IsDead) continue;
                    if (FlatDistance(transform.position, m.transform.position) > 1.5f) continue;
                    m.TakeDamage(pounceDamage, m.transform.position, pounceDir, gameObject);
                    pounceHit = true;
                    break;
                }
            }

            if (stateTimer > 0.35f)
            {
                cooldownTimer = cooldown;
                SetState(DogState.Recover);
            }
        }

        void EnterChase()
        {
            agent.isStopped = false;
            agent.speed = chaseSpeed;
            SetState(DogState.Chase);
        }

        void SetState(DogState next)
        {
            bool wasUnaware = State == DogState.Patrol;
            State = next;
            stateTimer = 0f;
            if (wasUnaware && next != DogState.Patrol && next != DogState.Dead)
                Core.GameState.Instance?.NotifyDetected($"{name} ({detectReason})");
            if (next != DogState.Windup && next != DogState.Pounce && next != DogState.Stunned)
            {
                IsParryWindow = false;
                agent.isStopped = false;
            }
            if (next == DogState.Dead)
            {
                agent.isStopped = true;
                agent.enabled = false;
            }
        }

        void Face(Vector3 target)
        {
            var dir = target - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.Slerp(transform.rotation,
                    Quaternion.LookRotation(dir), 10f * Time.deltaTime);
        }

        // ---------- 伤害 ----------

        public float DamageMultiplierFrom(GameObject attacker)
        {
            if (State == DogState.Patrol) return 3f;      // 暗杀
            if (knockedDown) return 1.5f;                  // 打翻期间
            return 1f;
        }

        void OnDamaged(float dmg, float remaining)
        {
            if (State == DogState.Dead) return;
            // 致命一击不进硬直：否则暗杀 / 处决会先把目标"打醒"一帧，误报潜行被打破
            if (remaining <= 0f) return;
            if (State == DogState.Patrol) detectReason = "hit";
            // 单次 ≥ 15 硬直 0.3 s（扑咬前摇中受击也打断）
            if (dmg >= 15f && State != DogState.Stunned)
            {
                agent.isStopped = false;
                IsParryWindow = false;
                SetState(DogState.Stunned);
                stateTimer = 1.2f; // 硬直 0.3 s 不是 1.5 s：提前进入恢复
            }
        }

        public void OnParried()
        {
            if (State == DogState.Dead) return;
            knockedDown = true;
            agent.isStopped = false;
            SetState(DogState.Stunned);
            stateTimer = 0f; // 完整 1.5 s 打翻
        }

        void OnDied()
        {
            SetState(DogState.Dead);
            var col = GetComponent<Collider>();
            if (col != null) col.enabled = false;
            Destroy(gameObject, 0.1f);
        }

        /// <summary>测试用：把狗放到指定位置和朝向，并停止巡逻（原地不动，朝向不变）。</summary>
        public void DebugPlace(Vector3 position, Vector3 forward)
        {
            patrolWaypoints = new Vector3[0];
            if (agent.enabled && agent.isOnNavMesh)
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
            Gizmos.DrawWireSphere(transform.position, detectionRadius);
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, pounceRange);
        }
    }
}
