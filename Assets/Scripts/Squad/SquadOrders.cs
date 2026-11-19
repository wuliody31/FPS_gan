using UnityEngine;
using FPSGan.Gameplay;
using FPSGan.Objectives;

namespace FPSGan.Squad
{
    /// <summary>玩家给小队下的指令（SPEC §5.3）。</summary>
    public enum SquadOrder { Follow, Hold, Focus, Assist, Protect }

    /// <summary>
    /// 小队当前的指令。全队共用一条：轮盘 / Z X C V B（CommandWheel）、bot、自检都往这里写，队友（SquadMate）每帧读。
    ///
    /// 五个模式的规则（v0.9.1 写明，v0.9.2 按试玩反馈改了跟随、加了保护；数值在 CombatConfig.squad / .mate，HUD 的轮盘上写的是同一套）：
    ///   跟随 [Z]  默认。待在队长身边 followRadius 的圈里：出了圈马上回来（边走边打）；有已察觉的敌人就打，
    ///             够不着的挪到圈边上打，不出圈、不往前压。没目标时站在队长身后两侧。不打没察觉的敌人。
    ///             玩家读 relay 时自己去占掩护位（"掩护"不是指令），读完回来。一直有效，直到下别的指令。
    ///   保护 [V]  圈大一些（protectRadius）。只清小怪：射程内已察觉的狗 / 无人机 / 枪兵里，离队长最近的那个先打；
    ///             不打精英（集火点名的除外），没有小怪就不开火。玩家读 relay 时不去占掩护位，圈跟着队长。一直有效。
    ///   坚守 [X]  先走到准星指的位置旁边的掩护位（coverSearchRadius 内找，没有就站在点的两侧），路上只打射程内的；
    ///             到位之后才追击，而且不离开坚守点 holdLeash。队长走远了也不跟。一直有效；登船窗口打开时游戏把它收回到跟随。
    ///   集火 [C]  两个人优先打点名的敌人（还没察觉的也打——这一枪是队长下令开的），orderReaction 后开第一枪。
    ///             只改"打谁"，不改"站哪"：站位还是集火之前的那条指令。目标在 射程 × 1.3 之外的人够不着，照常打身边的。
    ///             focusSeconds 到了或者目标没了，自动回到上一条指令。
    ///   协助 [B]  要站在一个没切断、没锁着的 relay 旁边才能下。两个人走到 relay 旁（assistRadius 内）帮忙读条，
    ///             期间不开火、也不占掩护位。relay 切断后自动回到跟随；这时下集火会把协助顶掉（集火结束后是跟随）。
    /// 不管哪个模式：先躲迫击炮红圈、精英的冲撞通道和机炮；离已经启动的精英不到 eliteKeepAway 就往外退（不出当前指令的范围）；
    /// 有人倒地时离他最近的那名队友去扶；自己倒地了什么指令都不执行。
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
        /// <summary>
        /// 每来一条"要马上照办"的指令加一：玩家下的每一条（重复下同一条也算），和游戏收回到跟随的那一次。
        /// 队友看到这个数变了，就立刻重新决定去哪、打谁，不等下一次例行扫描。到期的自动回退不算。
        /// </summary>
        public static int Serial { get; private set; }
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
            if (Current == SquadOrder.Follow) return;
            Set(SquadOrder.Follow, false);
            Serial++; // 和玩家下的"跟随"一样：守着点的人马上往队长那边赶
        }

        public static void Protect() => Set(SquadOrder.Protect, true);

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
            if (byPlayer)
            {
                Issued++;
                Serial++;
            }
            if (!changed && !byPlayer) return;
            Debug.Log($"[SQUAD] order -> {order}{(byPlayer ? "" : " (automatic)")}");
            Changed?.Invoke(order);
        }

        /// <summary>目标没了：被销毁（接口引用不会自动变 null）或者已经死了。</summary>
        static bool Gone(IEnemy e) => e == null || (e as Object) == null || !e.IsAlive;
    }
}
