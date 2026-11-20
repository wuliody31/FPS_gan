using System;
using UnityEngine;

namespace FPSGan.Core
{
    /// <summary>
    /// 美术替换表（v0.9.5，美术管线）：哪个灰盒换成哪个 prefab。资产在 AssetRefs.ArtSetPath，由用户在 Inspector 里填。
    /// SceneBuilder 重建场景时照这张表把 prefab 实例化到对应物体的 "Visual" 下面，并把灰盒藏起来（碰撞、导航、AI 都不动）。
    /// 表是空的、或者某一项没填 prefab，那一样东西就还是灰盒——所以可以一样一样换。
    ///
    /// key 的写法：
    ///   角色 / 机关     dog / drone / gunner / elite / mate.assault / mate.support / relay / viewmodel
    ///   障碍物         obstacle.Container / obstacle.Wall / obstacle.LowCover / obstacle.Crate / obstacle.Building / obstacle.Roof /
    ///                  obstacle.Platform / obstacle.Ramp / obstacle.Rock（= LevelConfig.ObstacleKind 的名字）
    ///   单独一个障碍物  obstacle.Container:YardW1（冒号后面是 LevelConfig 里的 label；比按种类的那一项优先）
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
            [Tooltip("把 prefab 拉伸到障碍物的尺寸（要填 nominalSize）。墙这类长度不一的东西先用它顶着")]
            Stretch,
        }

        [Serializable]
        public class Entry
        {
            [Tooltip("换哪个：dog / drone / … / obstacle.Container / obstacle.Container:YardW1")]
            public string key;
            public GameObject prefab;
            [Tooltip("只对障碍物有用：这个 prefab 是按多大的盒子做的（宽, 高, 长，米）。全 0 = 不管尺寸")]
            public Vector3 nominalSize;
            public Fit fit = Fit.Exact;
            [Tooltip("调试用：换上美术之后仍然显示灰盒，用来对位置")]
            public bool keepGreybox;
        }

        public Entry[] entries = new Entry[0];

        /// <summary>角色 / 机关：按 key 找。没有、或者没填 prefab，返回 null。</summary>
        public Entry Find(string key)
        {
            foreach (var e in entries)
                if (e != null && e.prefab != null && e.key == key) return e;
            return null;
        }

        /// <summary>障碍物：先找 "obstacle.种类:标签"，再找 "obstacle.种类"；Exact 而且填了尺寸的，尺寸要对得上（每边差 5 cm 以内）。</summary>
        public Entry FindObstacle(string kind, string label, Vector3 size)
        {
            Entry byKind = null;
            foreach (var e in entries)
            {
                if (e == null || e.prefab == null) continue;
                if (e.key == $"obstacle.{kind}:{label}") return e;
                if (e.key != $"obstacle.{kind}" || byKind != null) continue;
                bool anySize = e.nominalSize == Vector3.zero || e.fit == Fit.Stretch;
                if (anySize || (Mathf.Abs(e.nominalSize.x - size.x) <= 0.05f && Mathf.Abs(e.nominalSize.y - size.y) <= 0.05f &&
                                Mathf.Abs(e.nominalSize.z - size.z) <= 0.05f)) byKind = e;
            }
            return byKind;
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
                case "relay": return new[] { VisualIds.Lamp, VisualIds.Beam };
                case "viewmodel": return new[] { VisualIds.Body };
                default: return new string[0];                            // 队友、障碍物没有必需的信号灯
            }
        }
    }
}
