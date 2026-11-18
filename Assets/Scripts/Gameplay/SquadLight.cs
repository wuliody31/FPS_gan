using System.Collections.Generic;
using UnityEngine;
using FPSGan.Core;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// 小队身上有没有光（SPEC §7.4）。敌人的视觉距离看这里：
    ///   没断电：一律按"灯亮"的距离；
    ///   断电后：开着手电、或者站在常亮的光圈（撤离信标）里的人按"灯亮"的距离，否则按"断电且目标无光"的短距离。
    /// 手电是全队一起开关的（队友跟着队长，和姿态一样）。脚步声和枪声不归这里管，摸黑开枪照样暴露。
    /// </summary>
    public static class SquadLight
    {
        /// <summary>队长的手电开着没有。由 Flashlight 写入。</summary>
        public static bool FlashlightOn;

        static readonly List<LightZone> Zones = new List<LightZone>();

        public static void Register(LightZone zone)
        {
            if (zone != null && !Zones.Contains(zone)) Zones.Add(zone);
        }

        public static void Unregister(LightZone zone) => Zones.Remove(zone);

        /// <summary>position 是不是站在某个常亮的光圈里。</summary>
        public static bool InZone(Vector3 position)
        {
            foreach (var z in Zones)
            {
                if (z == null) continue;
                Vector3 d = position - z.transform.position;
                d.y = 0f;
                if (d.magnitude <= z.radius) return true;
            }
            return false;
        }

        /// <summary>站在 position 的小队成员，敌人是不是按"灯亮"的距离看得见他。</summary>
        public static bool IsLit(Vector3 position)
        {
            var gs = GameState.Instance;
            if (gs == null || !gs.Blackout) return true;
            return FlashlightOn || InZone(position);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnLoad()
        {
            FlashlightOn = false;
            Zones.Clear();
        }
    }
}
