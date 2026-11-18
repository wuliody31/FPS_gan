using System.Collections.Generic;
using UnityEngine;

namespace FPSGan.Squad
{
    /// <summary>
    /// 掩护位（SPEC §5.3）：队友"坚守"和读条时"掩护"站的位置。数据来自 LevelConfig.coverPoints，由 SceneBuilder 赋值。
    /// 挂在场景里的 Squad 物体上（存进场景，所以一个类一个文件）。
    /// </summary>
    public class CoverPoints : MonoBehaviour
    {
        [Tooltip("掩护位的世界坐标（来自 LevelConfig.coverPoints）")]
        public Vector3[] points = new Vector3[0];

        public static CoverPoints Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        void OnEnable() => Instance = this;

        void OnDisable()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>
        /// 给第 slot 名队友在 center 周围 radius 内挑一个掩护位，每人一个，不会站到同一个位子上：
        /// 第 0 个人取离 center 最近的；后面的人每次取离"已经分出去的位子"最远的——两个人就会分守两侧，而不是挤在同一边。
        /// 不够分（没有掩护位，或者 slot 比找到的数量大）返回 false。
        /// </summary>
        public static bool TryPick(Vector3 center, float radius, int slot, out Vector3 point)
        {
            point = center;
            if (Instance == null || Instance.points == null || slot < 0) return false;

            var near = new List<Vector3>();
            foreach (var p in Instance.points)
                if (Flat(p, center) <= radius) near.Add(p);
            if (slot >= near.Count) return false;

            near.Sort((a, b) => Flat(a, center).CompareTo(Flat(b, center)));
            var taken = new List<Vector3> { near[0] };
            near.RemoveAt(0);
            for (int i = 0; i < slot; i++)
            {
                int best = 0;
                float bestGap = -1f;
                for (int j = 0; j < near.Count; j++)
                {
                    float gap = float.MaxValue; // 离已分出去的位子里最近的那个有多远
                    foreach (var t in taken) gap = Mathf.Min(gap, Flat(near[j], t));
                    if (gap > bestGap) { bestGap = gap; best = j; }
                }
                taken.Add(near[best]);
                near.RemoveAt(best);
            }
            point = taken[slot];
            return true;
        }

        static float Flat(Vector3 a, Vector3 b)
        {
            a.y = 0f; b.y = 0f;
            return Vector3.Distance(a, b);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.3f, 0.9f, 1f, 0.9f);
            foreach (var p in points) Gizmos.DrawWireCube(p + Vector3.up * 0.5f, new Vector3(0.6f, 1f, 0.6f));
        }
    }
}
