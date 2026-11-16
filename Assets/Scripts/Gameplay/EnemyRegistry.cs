using System.Collections.Generic;
using UnityEngine;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// 所有敌人的统一接口。队友、bot、HUD、音效、警报上限都只认它，不认具体类型（狗 / 无人机 / 精英）。
    /// 实现者是 MonoBehaviour，transform / gameObject 由基类提供。
    /// </summary>
    public interface IEnemy
    {
        Transform transform { get; }
        GameObject gameObject { get; }
        Health Health { get; }
        /// <summary>"dog" / "drone" / "elite"。日志和统计用。</summary>
        string Kind { get; }
        bool IsAlive { get; }
        /// <summary>还没发现小队。未察觉的敌人队友不打、不计入威胁点上限。</summary>
        bool IsUnaware { get; }
        /// <summary>视觉警觉度 0–1（HUD 的警觉弧条用）；已察觉为 1。</summary>
        float Suspicion { get; }
        /// <summary>占多少威胁点（SPEC §6.3：狗 2、无人机 3；精英是脚本事件，0）。</summary>
        int ThreatPoints { get; }
        /// <summary>朝哪里开枪。</summary>
        Vector3 AimPoint { get; }
        /// <summary>被同伴叫醒 / 被警报惊动：立刻进入战斗。未察觉时才有效。</summary>
        void Alert(Health target, string reason);
        /// <summary>警报响了：还没察觉的话，离开巡逻路线去 point 附近搜索（途中照常侦测）。不会动的敌人留空。</summary>
        void Investigate(Vector3 point);
    }

    /// <summary>会被 EMP 影响的东西（SPEC §7.6）。</summary>
    public interface IEmpTarget
    {
        void OnEmp(Vector3 center);
    }

    public static class EnemyRegistry
    {
        public static readonly List<IEnemy> All = new List<IEnemy>();
        /// <summary>有敌人被消灭（不含精英退场这类"离开"）。</summary>
        public static event System.Action<IEnemy> Killed;

        public static void Register(IEnemy e)
        {
            if (e != null && !All.Contains(e)) All.Add(e);
        }

        public static void Unregister(IEnemy e) => All.Remove(e);

        public static void NotifyKilled(IEnemy e)
        {
            All.Remove(e);
            Killed?.Invoke(e);
        }

        /// <summary>已察觉的敌人合计占多少威胁点。</summary>
        public static int AwareThreatPoints()
        {
            int sum = 0;
            foreach (var e in All)
                if (e != null && e.IsAlive && !e.IsUnaware) sum += e.ThreatPoints;
            return sum;
        }

        public static int AwareCount()
        {
            int n = 0;
            foreach (var e in All)
                if (e != null && e.IsAlive && !e.IsUnaware) n++;
            return n;
        }

        /// <summary>叫醒 center 周围 radius 内所有还没察觉的敌人（嚎叫、无人机报点）。返回叫醒了几个。</summary>
        public static int AlertNearby(Vector3 center, float radius, Health target, string reason, IEnemy except = null)
        {
            int n = 0;
            for (int i = All.Count - 1; i >= 0; i--)
            {
                var e = All[i];
                if (e == null || e == except || !e.IsAlive || !e.IsUnaware) continue;
                Vector3 d = e.transform.position - center;
                d.y = 0f;
                if (d.magnitude > radius) continue;
                e.Alert(target, reason);
                n++;
            }
            return n;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnLoad()
        {
            All.Clear();
            Killed = null;
        }
    }
}
