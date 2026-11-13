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
        public float detectionRadius = 25f;
        public float pounceRange = 3f;
        public float pounceWindup = 0.4f;
        public float parryWindowLast = 0.2f;
        public float pounceDamage = 20f;
        public float pounceLungeSpeed = 11f;
        public float cooldown = 1.2f;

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

        /// <summary>同组狗（绕侧判定用）。由生成方设置。</summary>
        public int GroupSize { get; set; } = 1;
        public int GroupIndex { get; set; }
        public bool IsUnaware => State == DogState.Patrol;

        NavMeshAgent agent;
        Health health;
        float stateTimer;
        int patrolIndex;
        float cooldownTimer;
        Vector3 pounceDir;
        bool pounceHit;
        float retargetTimer;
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
            flankSign = GroupIndex % 2 == 0 ? 1f : -1f;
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
            if (dist <= DetectionRadius()) { SetState(DogState.Alert); return; }
            if (patrolWaypoints.Length == 0) return;
            if (!agent.pathPending && agent.remainingDistance < 1f)
            {
                patrolIndex = (patrolIndex + 1) % patrolWaypoints.Length;
                agent.SetDestination(patrolWaypoints[patrolIndex]);
            }
        }

        /// <summary>断电后侦测半径缩短（SPEC §7.4），由 Core.GameState 的状态驱动。</summary>
        float DetectionRadius()
        {
            var gs = Core.GameState.Instance;
            bool dark = gs != null && gs.Blackout;
            float r = dark ? 10f : detectionRadius;
            // 玩家开火后 3 s 内按灯亮数值（简化：武器 Fired 事件写静态时间戳）
            if (dark && PlayerNoise.LastFireTime > 0f &&
                Time.time - PlayerNoise.LastFireTime < 3f)
                r = detectionRadius;
            return r;
        }

        void TickChase(float dist)
        {
            agent.speed = chaseSpeed;
            agent.SetDestination(chaseTarget.position);

            if (dist <= pounceRange && cooldownTimer <= 0f) { SetState(DogState.Windup); return; }

            if (GroupSize >= 2 && GroupIndex % 2 == 1 &&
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
            State = next;
            stateTimer = 0f;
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

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, detectionRadius);
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, pounceRange);
        }
    }

    /// <summary>玩家暴露时间戳（开火 / 灯光）。敌人侦测规则读这里。</summary>
    public static class PlayerNoise
    {
        public static float LastFireTime;
    }
}
