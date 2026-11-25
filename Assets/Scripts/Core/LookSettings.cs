using UnityEngine;

namespace FPSGan.Core
{
    /// <summary>
    /// 玩家自己选的鼠标灵敏度（v0.9.7，用户："灵敏度给出可修改的范围，供玩家选择"）。
    ///
    /// 存的是**倍率**：1 = `CombatConfig.player.mouseSensitivity` 那个基准值。能选的范围和每按一下改多少也在 CombatConfig.player
    /// （`sensitivityMin` / `sensitivityMax` / `sensitivityStep`）——范围是设计给的，选哪个是玩家的事。
    /// 选好的值存在 PlayerPrefs 里：它是每个玩家自己的设置，不该写进 CombatConfig.asset；打包后的程序里也记得住，重开一局、重启游戏都还在。
    /// 按键在 PlayerMotor（[ 降低、] 提高、\ 回到 1），提示在 GameHud。自检和 bot 不读真实鼠标，这个值对它们没有影响。
    /// </summary>
    public static class LookSettings
    {
        const string PrefsKey = "FPSGan.LookSensitivity";

        static float stored = -1f; // < 0 = 还没从 PlayerPrefs 读

        /// <summary>上一次改动的时刻（Time.unscaledTime）。HUD 靠它决定要不要把调节条亮出来。</summary>
        public static float ChangedAt { get; private set; } = -100f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            stored = -1f;
            ChangedAt = -100f;
        }

        /// <summary>当前的倍率，夹在配置给的范围里（范围后来改小了，旧的存档值也不会出界）。</summary>
        public static float Multiplier(PlayerTuning tuning)
        {
            if (stored < 0f) stored = PlayerPrefs.GetFloat(PrefsKey, 1f);
            return Mathf.Clamp(stored, tuning.sensitivityMin, tuning.sensitivityMax);
        }

        /// <summary>往上（steps &gt; 0）或往下调几格，返回调完的倍率。到头了就停在头上。</summary>
        public static float Step(PlayerTuning tuning, int steps)
        {
            float step = Mathf.Max(0.01f, tuning.sensitivityStep);
            // 先对齐到格子上再走：存档里的值不在格子上（比如范围改过）时，按一下也落回格子
            float snapped = Mathf.Round(Multiplier(tuning) / step) * step;
            return Set(tuning, snapped + steps * step);
        }

        /// <summary>直接设成某个倍率（会被夹进范围）。</summary>
        public static float Set(PlayerTuning tuning, float multiplier)
        {
            stored = Mathf.Clamp(multiplier, tuning.sensitivityMin, tuning.sensitivityMax);
            PlayerPrefs.SetFloat(PrefsKey, stored);
            PlayerPrefs.Save();
            ChangedAt = Time.unscaledTime;
            return stored;
        }
    }
}
