using UnityEngine;
using UnityEngine.AI;
using FPSGan.Gameplay;

namespace FPSGan.Squad
{
    /// <summary>
    /// 队友「突击位」（SPEC §5.2）：HP 120，步枪 16 伤害 / 500 RPM / 瞄准误差 3.5°。
    /// M1 只做两个状态：跟随（保持距玩家 4–8 m 的编队点）+ 交战（射程内找最近敌人射击）。
    /// 后续状态（掩护 / 扶人 / 撤退重整 / 倒地）在 M2b 接入。
    ///
    /// 队友输出刻意低于玩家：名义 DPS 约 63%，再叠加瞄准误差与 0.3–0.6 s 反应延迟。
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent), typeof(Health))]
    public class SquadMate : MonoBehaviour
    {
        public enum MateState { Follow, Combat }

        [Header("数值（SPEC §5.2）")]
        public float maxHP = 120f;
        public float damage = 16f;
        public float roundsPerMinute = 500f;
        public float aimErrorDeg = 3.5f;
        public float reactionDelay = 0.35f;
        public float engageRange = 25f;
        public float followMin = 4f;
        public float followMax = 8f;
        public float moveSpeed = 5.5f;

        public MateState State { get; private set; } = MateState.Follow;
        public Transform Target { get; private set; }
        public Transform Leader { get; private set; }

        /// <summary>诊断用：开火次数与最后一次射线命中物。</summary>
        public int ShotsFired { get; private set; }
        public string LastHitName { get; private set; } = "-";

        NavMeshAgent agent;
        Health health;
        float nextShotTime;
        float acquiredAt;
        float scanTimer;

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            health = GetComponent<Health>();
            health.maxHP = maxHP;
            health.currentHP = maxHP;
            health.Died += Die;
            agent.baseOffset = 0.9f; // 胶囊占位高 1.8 m，中心抬到 0.9 m
        }

        void OnEnable() => SquadRegistry.Register(GetComponent<Health>());
        void OnDisable() => SquadRegistry.Unregister(GetComponent<Health>());

        void Start()
        {
            var p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) Leader = p.transform;
            agent.speed = moveSpeed;
            agent.stoppingDistance = 0.3f;
        }

        void Update()
        {
            if (health.IsDead || Leader == null) return;

            scanTimer -= Time.deltaTime;
            if (scanTimer <= 0f)
            {
                scanTimer = 0.5f;
                Target = FindNearestEnemy();
            }

            float dist = Leader != null ? Vector3.Distance(transform.position, Leader.position) : 0f;

            if (Target != null && Vector3.Distance(transform.position, Target.position) <= engageRange)
            {
                if (State != MateState.Combat)
                {
                    State = MateState.Combat;
                    acquiredAt = Time.time;
                }
                TickCombat(Leader != null && dist > followMax + 6f);
            }
            else
            {
                State = MateState.Follow;
                TickFollow(Leader.position, dist);
            }
        }

        void TickFollow(Vector3 leaderPos, float dist)
        {
            if (dist <= followMax)
            {
                agent.isStopped = true;
                return;
            }
            agent.isStopped = false;
            agent.SetDestination(leaderPos);
        }

        void TickCombat(bool tooFarFromLeader)
        {
            // 站位：靠近目标但保持中距离；离队长太远就先回到队形
            if (tooFarFromLeader)
            {
                agent.isStopped = false;
                agent.SetDestination(Leader.position);
                return;
            }

            Vector3 toTarget = Target.position - transform.position;
            float dist = toTarget.magnitude;
            if (dist > engageRange * 0.7f)
            {
                agent.isStopped = false;
                agent.SetDestination(Target.position);
            }
            else
            {
                agent.isStopped = true;
                FaceTarget(toTarget);
            }

            if (Time.time < acquiredAt + reactionDelay) return;
            if (Time.time < nextShotTime) return;
            if (dist > engageRange) return;

            // 瞄准点取目标碰撞体中心：瞄脚下会先打中地面
            var col = Target.GetComponent<Collider>();
            Shoot(col != null ? col.bounds.center : Target.position);
        }

        void Shoot(Vector3 aimPoint)
        {
            nextShotTime = Time.time + 60f / roundsPerMinute;
            ShotsFired++;

            // 枪口在胸口高度、右侧偏 0.5 m（transform 在胶囊中心 0.9 m 处，再抬 0.5 m）
            Vector3 origin = transform.position + Vector3.up * 0.5f + transform.right * 0.5f;
            Vector3 dir = aimPoint - origin;

            // 瞄准误差：在射击瞬间随机偏 3.5°
            dir = Quaternion.Euler(
                Random.Range(-aimErrorDeg, aimErrorDeg),
                Random.Range(-aimErrorDeg, aimErrorDeg),
                0f) * dir;

            SquadNoise.ReportLoud(transform.position);

            if (Physics.Raycast(origin, dir.normalized, out var hit, engageRange + 5f, ~0, QueryTriggerInteraction.Ignore))
            {
                LastHitName = hit.collider.name;
                var dmg = hit.collider.GetComponentInParent<IDamageable>();
                if (SquadRegistry.IsMember(dmg as Health)) return; // 小队成员挡线：不打，避免友伤
                if (dmg != null && !dmg.IsDead)
                {
                    float mult = hit.collider.GetComponentInParent<IDamageModifier>()?.DamageMultiplierFrom(gameObject) ?? 1f;
                    dmg.TakeDamage(damage * mult, hit.point, hit.normal, gameObject);
                }
            }
            else LastHitName = "MISS";
        }

        void FaceTarget(Vector3 toTarget)
        {
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude < 0.001f) return;
            transform.rotation = Quaternion.Slerp(transform.rotation,
                Quaternion.LookRotation(toTarget), 8f * Time.deltaTime);
        }

        Transform FindNearestEnemy()
        {
            Transform best = null;
            float bestDist = engageRange;
            foreach (var dog in FindObjectsByType<FPSGan.AI.DogAI>(FindObjectsSortMode.None))
            {
                var oh = dog.GetComponent<Health>();
                if (oh == null || oh.IsDead) continue;
                // 不打还没发现小队的敌人：潜行时由队长决定什么时候开第一枪
                if (dog.IsUnaware) continue;
                float d = Vector3.Distance(transform.position, dog.transform.position);
                if (d < bestDist) { bestDist = d; best = dog.transform; }
            }
            return best;
        }

        /// <summary>测试用：把队友瞬移到指定位置。</summary>
        public void DebugPlace(Vector3 position)
        {
            if (agent.enabled && agent.isOnNavMesh)
            {
                agent.Warp(position);
                agent.ResetPath();
            }
            else transform.position = position + Vector3.up * agent.baseOffset;
        }

        void Die()
        {
            agent.isStopped = true;
            agent.enabled = false;
            enabled = false;
            Debug.Log("[SQUAD] 突击位阵亡（M2b 才会接入倒地 / 重新部署）");
        }
    }
}
