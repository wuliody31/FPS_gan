using System;
using System.Collections.Generic;
using UnityEngine;

namespace FPSGan.Core
{
    /// <summary>
    /// 美术替换表（v0.9.5，美术管线）：哪个灰盒换成哪个 prefab。资产在 AssetRefs.ArtSetPath，由用户在 Inspector 里填，
    /// 或者由 AgentScripts/ArtKit.cs 按"美术作者脚本"登记。
    /// SceneBuilder 重建场景时照这张表把 prefab 实例化到对应物体的 "Visual" 下面，并把灰盒藏起来（碰撞、导航、AI 都不动）。
    /// 表是空的、或者某一项没填 prefab，那一样东西就还是灰盒——所以可以一样一样换。
    ///
    /// key 的写法：
    ///   角色 / 机关     dog / drone / gunner / elite / mate.assault / mate.support / relay / viewmodel
    ///   障碍物         obstacle.Container / obstacle.Wall / obstacle.LowCover / obstacle.Crate / obstacle.Building / obstacle.Roof /
    ///                  obstacle.Platform / obstacle.Ramp / obstacle.Rock（= LevelConfig.ObstacleKind 的名字）
    ///   单独一个障碍物  obstacle.Container:YardW1（冒号后面是 LevelConfig 里的 label；比按种类的那一项优先）
    ///   一组障碍物      obstacle.Wall:WH_*（label 以 WH_ 开头的墙；比按种类的优先，比点名的靠后）
    ///   地面            ground（整张地面的外观；灰盒的平板只留碰撞）
    ///   灯具            light.Pole / light.Wall / light.Ceiling / light.Flood / light.Beacon（= LevelConfig.LightFixture 的名字）
    ///   装饰            dressing.任意名字（不带碰撞的管线、杂物、贴花：整块实例化在世界原点，自己带好位置）
    /// 同一个 key 填多行 = 这几个外观里挑一个（按障碍物的序号定，重建场景不会变）：集装箱的几种颜色就是这么来的。
    /// 角色的 prefab 根上要有 VisualRig（isArt = true），而且填好这个角色必需的信号灯——清单见 Required()；
    /// 缺了的话 SceneBuilder 不用它（否则像"狗头闪白 = 弹反窗口"这种读招信号就没了），CheckArt.Run 会报是缺哪个。
    /// </summary>
    [CreateAssetMenu(menuName = "FPSGan/Art Set", fileName = "ArtSet")]
    public class ArtSet : ScriptableObject
    {
        public enum Fit
        {
            [Tooltip("prefab 按原尺寸放；nominalSize 填了的话，只用在尺寸对得上的障碍物上")]
            Exact,
            [Tooltip("把 prefab 拉伸到障碍物的尺寸（要填 nominalSize）")]
            Stretch,
            [Tooltip("prefab 是一段模块（nominalSize = 厚 × 高 × 一段的长度，长边沿 +Z）：沿障碍物的长边排若干段，每段略微拉伸补齐；厚和高拉伸到障碍物的尺寸。墙用这个")]
            Tile,
        }

        [Serializable]
        public class Entry
        {
            [Tooltip("换哪个：dog / drone / … / obstacle.Container / obstacle.Container:YardW1 / obstacle.Wall:WH_* / ground / light.Pole / dressing.xxx")]
            public string key;
            public GameObject prefab;
            [Tooltip("只对障碍物有用：这个 prefab 是按多大的盒子做的（宽, 高, 长，米；长边沿 +Z）。全 0 = 不管尺寸")]
            public Vector3 nominalSize;
            public Fit fit = Fit.Exact;
            [Tooltip("调试用：换上美术之后仍然显示灰盒，用来对位置")]
            public bool keepGreybox;
        }

        public Entry[] entries = new Entry[0];

        /// <summary>角色 / 机关 / 地面 / 灯具：按 key 找。没有、或者没填 prefab，返回 null。</summary>
        public Entry Find(string key)
        {
            foreach (var e in entries)
                if (e != null && e.prefab != null && e.key == key) return e;
            return null;
        }

        /// <summary>key 以 prefix 开头的所有项（装饰用：dressing.*）。</summary>
        public IEnumerable<Entry> FindAll(string prefix)
        {
            foreach (var e in entries)
                if (e != null && e.prefab != null && e.key != null && e.key.StartsWith(prefix)) yield return e;
        }

        /// <summary>
        /// 障碍物：先找点名的 "obstacle.种类:标签"，再找通配的 "obstacle.种类:前缀*"，最后找 "obstacle.种类"。
        /// Exact 而且填了尺寸的，尺寸要对得上（每边差 5 cm 以内）；障碍物的长边在 X 上、prefab 是按长边在 Z 上做的也算对得上，
        /// 这时 swapped = true，放的时候要转 90°。同一档里有好几项对得上，就按 seed 挑一个。
        /// </summary>
        public Entry FindObstacle(string kind, string label, Vector3 size, int seed, out bool swapped) =>
            FindObstacle(kind, label, size, seed, out swapped, null);

        /// <summary>同上；variants 不为空时，把同一档里对得上的所有项都放进去（墙板一段一段排的时候，每段从里面各挑一个）。</summary>
        public Entry FindObstacle(string kind, string label, Vector3 size, int seed, out bool swapped, List<Entry> variants)
        {
            swapped = false;
            string exact = $"obstacle.{kind}:{label}", byKind = $"obstacle.{kind}", wildcard = $"obstacle.{kind}:";
            for (int tier = 0; tier < 3; tier++)
            {
                var hits = new List<Entry>();
                var swaps = new List<bool>();
                foreach (var e in entries)
                {
                    if (e == null || e.prefab == null || e.key == null) continue;
                    bool keyOk = tier == 0 ? !string.IsNullOrEmpty(label) && e.key == exact
                        : tier == 1 ? e.key.EndsWith("*") && e.key.StartsWith(wildcard) && !string.IsNullOrEmpty(label) &&
                                      label.StartsWith(e.key.Substring(wildcard.Length, e.key.Length - wildcard.Length - 1))
                        : e.key == byKind;
                    if (!keyOk || !Fits(e, size, out bool s)) continue;
                    hits.Add(e);
                    swaps.Add(s);
                }
                if (hits.Count == 0) continue;
                int pick = (int)((uint)(seed * 7919 + 13) % (uint)hits.Count);
                swapped = swaps[pick];
                if (variants != null) variants.AddRange(hits);
                return hits[pick];
            }
            return null;
        }

        /// <summary>这一项能不能用在这么大的盒子上；swapped = 要把盒子的 X / Z 对调（转 90°）才对得上。</summary>
        public static bool Fits(Entry e, Vector3 size, out bool swapped)
        {
            bool longOnX = size.x > size.z + 0.01f;
            if (e.fit == Fit.Tile)
            {
                // 模块只往长边排：高和厚要和模块差不多（拉伸不超过四分之一 / 六成），不然一根 12 m 的柱子也会被当成墙
                swapped = longOnX;
                Vector3 n = e.nominalSize;
                if (n.x <= 0f || n.y <= 0f || n.z <= 0f) return false;
                float thick = Mathf.Min(size.x, size.z) / n.x, tall = size.y / n.y, len = Mathf.Max(size.x, size.z) / n.z;
                return tall >= 0.75f && tall <= 1.25f && thick >= 0.6f && thick <= 1.6f && len >= 0.6f;
            }
            if (e.nominalSize == Vector3.zero) { swapped = false; return true; }
            bool nominalLongOnX = e.nominalSize.x > e.nominalSize.z + 0.01f;
            swapped = longOnX != nominalLongOnX;
            if (e.fit == Fit.Stretch) return true;
            Vector3 s = swapped ? new Vector3(size.z, size.y, size.x) : size;
            return Mathf.Abs(e.nominalSize.x - s.x) <= 0.05f && Mathf.Abs(e.nominalSize.y - s.y) <= 0.05f && Mathf.Abs(e.nominalSize.z - s.z) <= 0.05f;
        }

        /// <summary>每种角色的美术 prefab 必须提供的信号灯（VisualIds）。玩法靠它们给玩家预警，少一个都不能换。</summary>
        public static string[] Required(string key)
        {
            switch (key)
            {
                case "dog": return new[] { VisualIds.Head };              // 头灯：警觉变色、弹反窗口闪白
                case "drone": return new[] { VisualIds.Eye };             // 眼灯：俯冲前变红
                case "gunner": return new[] { VisualIds.Head };           // 面罩
                case "elite": return new[] { VisualIds.Eye, VisualIds.Vent }; // 头灯；散热口暴露时发亮 = "打这里"
                case "relay": return new[] { VisualIds.Lamp };            // 顶灯。光柱是玩法的路标，由 SceneBuilder 自己的那根圆柱显示，不归美术
                case "viewmodel": return new[] { VisualIds.Body };
                default: return new string[0];                            // 队友、障碍物没有必需的信号灯
            }
        }
    }
}
