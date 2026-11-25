using UnityEngine;
using FPSGan.AI;
using FPSGan.Core;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// "最后一颗子弹"（v0.9.2，试玩反馈：boss 血量见底时，队友把最后一颗子弹托付给主角，胜负由这一枪定）。
    ///
    /// 精英的血量掉到 elite.lastBulletBelow（斩杀线：v0.9.2 是 1/4，v0.9.3 按试玩反馈改成 1/6）时开始：它踉跄 elite.lastBulletStagger 秒、散热口大开；
    /// 玩家手里的枪全部锁住，只剩一发——打中这只精英（哪里都算）它当场停机，打空（打到墙上、地上、天上）任务直接失败。
    /// 这期间别的伤害对它都不算数，队友也不再朝它开火；它缓过来之后照常攻击，那一发还在，只是更难打了。
    /// 这一发没有散布、穿过小怪和队友（只有场景几何体挡得住），所以结果只看准星有没有压在它身上。
    ///
    /// 这个类只管"现在是不是在这段剧情里、是哪只精英"；触发在 EliteAI，那一枪在 Weapon，文字在 GameHud。
    /// </summary>
    public static class LastBullet
    {
        public static bool Active { get; private set; }
        public static EliteAI Elite { get; private set; }
        public static float StartedAt { get; private set; }
        /// <summary>本局开始过几次、打中几次、打空几次（bot 的小结用）。</summary>
        public static int Starts { get; private set; }
        public static int Hits { get; private set; }
        public static int Misses { get; private set; }

        public static event System.Action<EliteAI> Started;
        /// <summary>那一枪打完了：true = 打中。</summary>
        public static event System.Action<bool> Resolved;
        /// <summary>没打就结束了（精英因为 relay C 切断退场）。</summary>
        public static event System.Action Cancelled;
        /// <summary>打空的那一发停在了什么上（碰撞体的名字和距离；什么都没碰到 = "nothing"）。只给日志用：bot 打空的时候要知道是被什么挡的。</summary>
        public static string StoppedAt { get; set; } = "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Started = null;
            Resolved = null;
            Cancelled = null;
            Reset();
        }

        /// <summary>新的一局（RuntimeServices 在每次场景加载时调用）：重开一局时静态字段不会自己清掉。</summary>
        public static void Reset()
        {
            Active = false;
            Elite = null;
            Starts = 0;
            Hits = 0;
            Misses = 0;
            StoppedAt = "";
        }

        public static void Begin(EliteAI elite)
        {
            if (Active || elite == null) return;
            var weapon = PlayerWeapon();
            if (weapon == null) return;
            Active = true;
            Elite = elite;
            StartedAt = Time.time;
            Starts++;
            weapon.LoadLastBullet();
            Debug.Log($"[LASTBULLET] started: {elite.name} hp={elite.Health.currentHP:F0}");
            Started?.Invoke(elite);
        }

        /// <summary>Weapon 打出那一发之后调用。</summary>
        public static void Resolve(bool hit)
        {
            if (!Active) return;
            var elite = Elite;
            Active = false;
            Elite = null;
            if (hit) Hits++;
            else Misses++;
            Debug.Log($"[LASTBULLET] {(hit ? "hit" : "missed")}");
            Resolved?.Invoke(hit);
            if (hit) { if (elite != null) elite.FinishOff(); }
            else GameState.Instance?.Lose("最后一颗子弹打空了");
        }

        /// <summary>精英不在了（退场）：把枪还给玩家，这段剧情作废。</summary>
        public static void Cancel()
        {
            if (!Active) return;
            Active = false;
            Elite = null;
            var weapon = PlayerWeapon();
            if (weapon != null) weapon.UnloadLastBullet();
            Debug.Log("[LASTBULLET] cancelled");
            Cancelled?.Invoke();
        }

        static Weapon PlayerWeapon()
        {
            var p = GameObject.FindGameObjectWithTag("Player");
            return p != null ? p.GetComponent<Weapon>() : null;
        }
    }
}
