using UnityEngine;
using UnityEngine.AI;
using FPSGan.AI;
using FPSGan.Core;
using FPSGan.Gameplay;

namespace FPSGan.Squad
{
    /// <summary>
    /// 队友「突击位」（SPEC §5.2）。数值来自 CombatConfig.mate。
    /// 目前两个状态：跟随（离队长超过 followMax 就跟上）+ 交战（射程内点射最近的已察觉敌人）。
    /// 阵亡后在下一次切断 relay 时重新部署（SPEC §5.4）；玩家开补给箱时回血。
    /// 掩护 / 扶人 / 撤退重整 / 倒地在 M2b 接入。
    ///
    /// 队友输出刻意低于玩家：点射、有瞄准误差与反应延迟，子弹也打不出硬直。
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent), typeof(Health))]
    public class SquadMate : MonoBehaviour
    {
        public enum MateState { Follow, Combat }

        [Tooltip("数值来源，由 SceneBuilder 赋值；为空时用代码默认值")]
        public CombatConfig config;
        [Tooltip("身上的手电（聚光灯），由 SceneBuilder 赋值；跟着队长的手电一起开关")]
        public Light beam;

        public static event System.Action<SquadMate> Fired;
        public static event System.Action<SquadMate> Redeployed;

        public MateState State { get; private set; } = MateState.Follow;
        public IEnemy Target { get; private set; }
        public Transform Leader { get; private set; }

        /// <summary>诊断用：开火次数、命中敌人次数、最后一次射线打到了什么。</summary>
        public int ShotsFired { get; private set; }
        public int ShotsHit { get; private set; }
        public string LastHitName { get; private set; } = "-";

        MateTuning T => config != null ? config.mate : MateTuning.Default;

        NavMeshAgent agent;
        Health health;
        float nextShotTime;
        float acquiredAt;
        float scanTimer;
        int burstShots;
        float sidestepUntil;
        float sidestepSign = 1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Fired = null;
            Redeployed = null;
        }

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            health = GetComponent<Health>();
            health.maxHP = T.maxHP;
            health.currentHP = T.maxHP;
            health.Died += Die;
            agent.baseOffset = 0.9f; // 胶囊占位高 1.8 m，中心抬到 0.9 m
        }

        void OnEnable() => SquadRegistry.Register(GetComponent<Health>());
        void OnDisable() => SquadRegistry.Unregister(GetComponent<Health>());

        void Start()
        {
            var p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) Leader = p.transform;
            agent.speed = T.moveSpeed;
            agent.stoppingDistance = 0.3f;

            // 这两个订阅不随 enabled 开关：阵亡后组件是禁用的，但还要听得到"relay 切断了"
            if (GameState.Instance != null) GameState.Instance.RelayCut += OnRelayCut;
            SupplyCrate.Opened += OnSupplyOpened;
        }

        void OnDestroy()
        {
            if (GameState.Instance != null) GameState.Instance.RelayCut -= OnRelayCut;
            SupplyCrate.Opened -= OnSupplyOpened;
        }

        /// <summary>SPEC §5.4：阵亡的队友在下一次切断 relay 时，在该 relay 旁重新部署。</summary>
        void OnRelayCut(string relayId)
        {
            if (!health.IsDead) return;

            Vector3 pos = Leader != null ? Leader.position : transform.position;
            foreach (var r in Objectives.RelayObjective.All)
                if (r != null && r.relayId == relayId) pos = r.transform.position;
            if (Leader != null)
            {
                // 落在 relay 朝队长方向 2 m 处，别和 relay 的塔身重叠
                Vector3 toLeader = Leader.position - pos;
                toLeader.y = 0f;
                if (toLeader.sqrMagnitude > 0.01f) pos += toLeader.normalized * 2f;
            }
            if (NavMesh.SamplePosition(pos, out var hit, 6f, NavMesh.AllAreas)) pos = hit.position;

            Redeploy(pos);
            Debug.Log($"[SQUAD] {name} redeployed at relay {relayId}, hp={health.currentHP:F0}");
        }

        /// <summary>把阵亡的队友在 pos 重新部署：血量为上限的 redeployHealthFraction，回到跟随状态。</summary>
        public void Redeploy(Vector3 pos)
        {
            if (!health.IsDead) return;
            transform.rotation = Quaternion.identity;
            agent.enabled = true;
            agent.Warp(pos);
            health.Revive(T.maxHP * T.redeployHealthFraction);
            Target = null;
            State = MateState.Follow;
            enabled = true; // OnEnable 会把它重新登记进小队
            Redeployed?.Invoke(this);
        }

        void OnSupplyOpened(SupplyCrate crate)
        {
            if (!health.IsDead) health.Heal(T.supplyHeal);
        }

        bool OnMesh => agent.enabled && agent.isOnNavMesh;

        void Update()
        {
            // 手电跟着队长开关（SPEC §5.2：队友使用手电，灯光计入暴露规则）
            if (beam != null) beam.enabled = SquadLight.FlashlightOn && !health.IsDead;

            if (health.IsDead || Leader == null || !OnMesh) return;

            scanTimer -= Time.deltaTime;
            if (scanTimer <= 0f || Gone(Target))
            {
                scanTimer = 0.3f;
                var next = FindNearestEnemy();
                if (next != Target) acquiredAt = Time.time; // 换目标要重新反应
                Target = next;
            }

            float leaderDist = Vector3.Distance(transform.position, Leader.position);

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

            if (!Gone(Target))
            {
                State = MateState.Combat;
                TickCombat(leaderDist > T.followMax + 6f);
            }
            else
            {
                State = MateState.Follow;
                TickFollow(leaderDist);
            }
        }

        void TickFollow(float leaderDist)
        {
            if (leaderDist <= T.followMax)
            {
                agent.isStopped = true;
                return;
            }
            agent.isStopped = false;
            agent.SetDestination(Leader.position);
        }

        void TickCombat(bool tooFarFromLeader)
        {
            // 离队长太远就先回到队形
            if (tooFarFromLeader)
            {
                agent.isStopped = false;
                agent.SetDestination(Leader.position);
                return;
            }

            Vector3 toTarget = Target.AimPoint - transform.position;
            float dist = toTarget.magnitude;
            FaceTarget(toTarget);

            if (Time.time < sidestepUntil)
            {
                // 射界被队友挡住：横向挪两步再打
                agent.isStopped = false;
            }
            else if (dist > T.engageRange * 0.7f)
            {
                // 目标可能在天上（无人机）：只取它的水平位置
                Vector3 under = Target.transform.position;
                under.y = transform.position.y;
                agent.isStopped = false;
                agent.SetDestination(under);
            }
            else agent.isStopped = true;

            if (Time.time < acquiredAt + T.reactionDelay) return;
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

            if (!Physics.Raycast(origin, dir, out var hit, T.engageRange + 5f, ~0, QueryTriggerInteraction.Ignore))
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
                burstShots = 0;
                nextShotTime = Time.time + T.burstPause;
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

        IEnemy FindNearestEnemy()
        {
            IEnemy best = null, elite = null;
            float bestDist = T.engageRange, eliteDist = T.engageRange;
            foreach (var e in EnemyRegistry.All)
            {
                if (Gone(e)) continue;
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
            transform.rotation *= Quaternion.Euler(90f, 0f, 0f); // 占位：倒下
            Debug.Log($"[SQUAD] {name} down — redeploys when the next relay is cut (downed / revive arrive in M2b)");
        }
    }
}
