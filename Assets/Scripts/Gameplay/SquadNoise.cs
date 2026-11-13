using UnityEngine;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// 小队发出的声音：最近一次枪声 / 爆炸的位置与时间，以及队长当前的姿态（队友跟随队长的姿态）。
    /// 敌人的听觉侦测读这里（SPEC §7.4）。
    /// </summary>
    public static class SquadNoise
    {
        public enum Stance { Walk, Crouch, Sprint }

        public static Stance CurrentStance = Stance.Walk;
        public static float LastLoudTime = -999f;
        public static Vector3 LastLoudPosition;

        /// <summary>枪声、爆炸这类"整片区域都听得见"的声音。</summary>
        public static void ReportLoud(Vector3 position)
        {
            LastLoudTime = Time.time;
            LastLoudPosition = position;
        }

        public static bool LoudHeardAt(Vector3 listener, float radius, float memory)
        {
            if (Time.time - LastLoudTime > memory) return false;
            listener.y = 0f;
            var source = LastLoudPosition;
            source.y = 0f;
            return Vector3.Distance(listener, source) <= radius;
        }

        /// <summary>重开一局时清掉上一局残留的声音记录。</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ResetState()
        {
            CurrentStance = Stance.Walk;
            LastLoudTime = -999f;
            LastLoudPosition = Vector3.zero;
        }
    }
}
