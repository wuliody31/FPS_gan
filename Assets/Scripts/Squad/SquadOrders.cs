using UnityEngine;
using FPSGan.Gameplay;
using FPSGan.Objectives;

namespace FPSGan.Squad
{
    /// <summary>玩家给小队下的指令（SPEC §5.3）。</summary>
    public enum SquadOrder { Follow, Hold, Focus, Assist }

    /// <summary>
    /// 小队当前的指令。全队共用一条：轮盘（CommandWheel）、bot、自检都往这里写，队友（SquadMate）每帧读。
    ///   跟随   默认。
    ///   坚守   守在一个点附近的掩护位，追击不离开太远。
    ///   集火   优先打指定的敌人（还没察觉的也打——这一枪是队长下令开的），到时间或目标没了就回到上一条指令。
    ///   协助   到 relay 旁边帮忙读条，期间不开火；relay 切断后自动回到跟随。
    /// "掩护"不是指令：玩家读条而且没下"协助"时，队友自己占住 relay 周围的掩护位（见 SquadMate）。
    /// </summary>
    public static class SquadOrders
    {
        public static SquadOrder Current { get; private set; } = SquadOrder.Follow;
        public static Vector3 HoldPoint { get; private set; }
        public static IEnemy FocusTarget { get; private set; }
        public static float FocusUntil { get; private set; }
        public static RelayObjective AssistRelay { get; private set; }
        /// <summary>本局下过几次指令（不含自动回退）。</summary>
        public static int Issued { get; private set; }
        public static event System.Action<SquadOrder> Changed;

        static SquadOrder beforeFocus = SquadOrder.Follow;

        /// <summary>队友该站在哪：集火只改"打谁"，站位还是按集火之前的那条指令。</summary>
        public static SquadOrder Positioning => Current == SquadOrder.Focus ? beforeFocus : Current;
        public static float FocusRemaining => Current == SquadOrder.Focus ? Mathf.Max(0f, FocusUntil - Time.time) : 0f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Changed = null;
            Reset();
        }

        /// <summary>新的一局：回到跟随。由 CommandWheel.Awake 调用（重开一局时静态字段不会自己清掉）。</summary>
        public static void Reset()
        {
            Current = SquadOrder.Follow;
            beforeFocus = SquadOrder.Follow;
            FocusTarget = null;
            AssistRelay = null;
            FocusUntil = 0f;
            Issued = 0;
        }

        public static void Follow() => Set(SquadOrder.Follow, true);

        /// <summary>不是玩家下的：游戏自己把指令收回到"跟随"（登船窗口打开时，坚守 / 协助的队友得跟着走）。</summary>
        public static void ReturnToFollow()
        {
            FocusTarget = null;
            AssistRelay = null;
            beforeFocus = SquadOrder.Follow;
            if (Current != SquadOrder.Follow) Set(SquadOrder.Follow, false);
        }

        public static void Hold(Vector3 point)
        {
            HoldPoint = point;
            Set(SquadOrder.Hold, true);
        }

        /// <summary>集火 seconds 秒。目标已经没了返回 false。</summary>
        public static bool Focus(IEnemy enemy, float seconds)
        {
            if (Gone(enemy)) return false;
            // 协助的人不能开火，所以集火会把协助顶掉；其余的指令集火结束后原样恢复
            if (Current != SquadOrder.Focus) beforeFocus = Current == SquadOrder.Assist ? SquadOrder.Follow : Current;
            FocusTarget = enemy;
            FocusUntil = Time.time + Mathf.Max(0.5f, seconds);
            Set(SquadOrder.Focus, true);
            return true;
        }

        /// <summary>协助读这个 relay。已经切断 / 还锁着的返回 false。</summary>
        public static bool Assist(RelayObjective relay)
        {
            if (relay == null || relay.IsCut || relay.IsLocked) return false;
            AssistRelay = relay;
            Set(SquadOrder.Assist, true);
            return true;
        }

        /// <summary>到期的指令自动回退。队友每帧调用，多调几次没有副作用。</summary>
        public static void Tick()
        {
            if (Current == SquadOrder.Focus && (Time.time >= FocusUntil || Gone(FocusTarget)))
            {
                FocusTarget = null;
                Set(beforeFocus, false);
            }
            if (Current == SquadOrder.Assist && (AssistRelay == null || AssistRelay.IsCut))
            {
                AssistRelay = null;
                Set(SquadOrder.Follow, false);
            }
        }

        /// <summary>有几名队友正在 relay 旁边帮忙读条（SPEC §4.1：每人缩短读条时间）。</summary>
        public static int AssistingCount(RelayObjective relay)
        {
            if (relay == null || Current != SquadOrder.Assist || AssistRelay != relay) return 0;
            int n = 0;
            foreach (var m in SquadMate.All)
                if (m != null && m.IsAssisting(relay)) n++;
            return n;
        }

        static void Set(SquadOrder order, bool byPlayer)
        {
            bool changed = order != Current;
            Current = order;
            if (byPlayer) Issued++;
            if (!changed && !byPlayer) return;
            Debug.Log($"[SQUAD] order -> {order}{(byPlayer ? "" : " (automatic)")}");
            Changed?.Invoke(order);
        }

        /// <summary>目标没了：被销毁（接口引用不会自动变 null）或者已经死了。</summary>
        static bool Gone(IEnemy e) => e == null || (e as Object) == null || !e.IsAlive;
    }
}
