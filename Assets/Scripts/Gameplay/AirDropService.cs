using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using FPSGan.Core;
using FPSGan.Objectives;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// 空投的调度（SPEC §5.6，v0.9.2）。运行时服务，由 RuntimeServices 在每次场景加载时创建。
    /// 规则：每切断一个 relay，过 airdrop.delayAfterCut 秒，在它附近投一个箱子；里面的武器按 airdrop.weapons 的顺序轮着给。
    /// 落点不是关卡数据，是现找的：relay 周围一圈里露天、能走、从玩家那里走得到的位置，取离玩家最近的——
    /// 配电室这种屋里的 relay，箱子会落在屋外。
    /// 自检开着的时候不自动投（探针里到处切 relay，箱子会被顺路捡走、把后面的武器数值弄乱）；探针用 DropAt 自己投。
    /// </summary>
    public class AirDropService : MonoBehaviour
    {
        public static AirDropService Instance { get; private set; }

        /// <summary>这一局已经投了几个。</summary>
        public int Dropped { get; private set; }

        GameState subscribedTo;
        Weapon weapon;

        AirdropTuning A => weapon != null && weapon.config != null ? weapon.config.airdrop : AirdropTuning.Default;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        void Awake() => Instance = this;

        void OnDestroy()
        {
            if (subscribedTo != null) subscribedTo.RelayCut -= OnRelayCut;
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            // GameState 和玩家可能比本组件晚出现
            if (subscribedTo == null && GameState.Instance != null)
            {
                subscribedTo = GameState.Instance;
                subscribedTo.RelayCut += OnRelayCut;
            }
            if (weapon == null)
            {
                var p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) weapon = p.GetComponent<Weapon>();
            }
        }

        void OnRelayCut(string relayId)
        {
            if (DevFlags.SelfTest) return;
            StartCoroutine(DropAfterCut(relayId));
        }

        IEnumerator DropAfterCut(string relayId)
        {
            yield return new WaitForSeconds(A.delayAfterCut);
            var gs = GameState.Instance;
            if (gs == null || gs.CurrentPhase == GameState.Phase.Lost || gs.CurrentPhase == GameState.Phase.Won) yield break;
            foreach (var r in RelayObjective.All)
            {
                if (r == null || r.relayId != relayId) continue;
                var drop = DropNear(r.transform.position);
                Debug.Log($"[AIRDROP] relay {relayId} cut -> {(drop != null ? $"{drop.Payload.id} falling {Flat(drop.GroundPoint, r.transform.position):F0} m from the relay" : "nothing to drop")}");
                yield break;
            }
        }

        /// <summary>在 around 附近找一个落点投下去。找不到露天的位置就投在 around 旁边最近的能走的地方。</summary>
        public AirDrop DropNear(Vector3 around)
        {
            if (!TryFindDropPoint(around, out var point))
                point = NavMesh.SamplePosition(around, out var hit, 6f, NavMesh.AllAreas) ? hit.position : around;
            return DropAt(point);
        }

        /// <summary>在指定的地面位置投下一个箱子（自检也用它）。武器按顺序轮着给。</summary>
        public AirDrop DropAt(Vector3 groundPoint)
        {
            var list = A.weapons;
            if (list == null || list.Length == 0) return null;
            var w = list[Dropped % list.Length];
            Dropped++;
            return AirDrop.Spawn(groundPoint, w, A.fallSeconds, A.pickupRadius);
        }

        /// <summary>
        /// around 周围 dropMinDistance–dropMaxDistance 的三圈上各取 16 个点：要在能走的地面上、头顶没有东西（露天）、
        /// 身边 1 m 内没有墙和箱子、从玩家那里走得到。取离玩家最近的一个。
        /// </summary>
        public bool TryFindDropPoint(Vector3 around, out Vector3 point)
        {
            point = around;
            var player = weapon != null ? weapon.transform : null;
            Vector3 from = player != null ? player.position : around;
            bool haveFrom = NavMesh.SamplePosition(from, out var fromHit, 3f, NavMesh.AllAreas);
            var path = new NavMeshPath();
            float best = float.MaxValue;
            bool found = false;
            for (int ring = 0; ring < 3; ring++)
            {
                float radius = Mathf.Lerp(A.dropMinDistance, A.dropMaxDistance, ring / 2f);
                for (int i = 0; i < 16; i++)
                {
                    float angle = i * 22.5f * Mathf.Deg2Rad;
                    Vector3 candidate = around + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * radius;
                    if (!NavMesh.SamplePosition(candidate, out var hit, 1.5f, NavMesh.AllAreas)) continue;
                    Vector3 p = hit.position;
                    if (Physics.Raycast(p + Vector3.up * 0.3f, Vector3.up, 60f, ~0, QueryTriggerInteraction.Ignore)) continue; // 头顶有屋顶
                    if (Physics.CheckSphere(p + Vector3.up * 1.3f, 1f, ~0, QueryTriggerInteraction.Ignore)) continue;         // 贴着墙 / 箱子
                    if (haveFrom && (!NavMesh.CalculatePath(fromHit.position, p, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)) continue;
                    float d = Flat(p, from);
                    if (d >= best) continue;
                    best = d;
                    point = p;
                    found = true;
                }
            }
            return found;
        }

        static float Flat(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }
    }
}
