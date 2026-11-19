using UnityEngine;
using UnityEngine.InputSystem;
using FPSGan.Core;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// 手电（SPEC §5.1：L 键；§7.4）。开局是关着的。
    /// 断电之前开不开都一样；断电之后是一个取舍：开着看得清，但敌人按"灯亮"的距离看得见你；
    /// 关掉之后敌人的视觉距离缩到很短，可以摸到背后暗杀 / 处决——直到一次开火把周围的敌人都引过来。
    /// 队友跟着队长一起开关（SquadLight.FlashlightOn）。
    /// </summary>
    public class Flashlight : MonoBehaviour
    {
        [Tooltip("数值来源（player.flashlightIntensity），由 SceneBuilder 赋值；为空时用代码默认值")]
        public CombatConfig config;
        [Tooltip("挂在相机下面的那盏聚光灯，由 SceneBuilder 赋值")]
        public Light beam;

        public bool IsOn { get; private set; }
        /// <summary>开 / 关的那一下（音效用）。</summary>
        public System.Action<bool> Toggled;

        Health health;
        bool automated;

        void Awake()
        {
            health = GetComponent<Health>();
            automated = DevFlags.Automated;
            Apply(false);
        }

        void Update()
        {
            // 亮度跟着配置走：Play 途中在 Inspector 里改 player.flashlightIntensity 立即生效
            float intensity = config != null ? config.player.flashlightIntensity : PlayerTuning.Default.flashlightIntensity;
            if (beam != null && beam.intensity != intensity) beam.intensity = intensity;

            if (health != null && health.IsDead)
            {
                if (IsOn) Apply(false);
                return;
            }
            var kb = automated ? null : Keyboard.current; // 自检 / bot 在跑时不读真实键盘
            if (kb != null && kb.lKey.wasPressedThisFrame) Toggle();
        }

        public void Toggle() => Set(!IsOn);

        /// <summary>bot / 测试用：直接开或关。</summary>
        public void Set(bool on)
        {
            if (on == IsOn) return;
            if (on && health != null && health.IsDead) return;
            Apply(on);
            Toggled?.Invoke(on);
        }

        void Apply(bool on)
        {
            IsOn = on;
            SquadLight.FlashlightOn = on;
            if (beam != null) beam.enabled = on;
        }

        void OnDisable()
        {
            if (IsOn) Apply(false);
        }
    }
}
