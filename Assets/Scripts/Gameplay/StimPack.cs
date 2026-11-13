using UnityEngine;
using UnityEngine.InputSystem;
using FPSGan.Core;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// 治疗针（SPEC §5.1）：H 使用，注射期间可以移动但不能开火，打完才回血，所以要找对时机。
    /// 数值来自 CombatConfig.player。
    /// </summary>
    public class StimPack : MonoBehaviour
    {
        [Tooltip("数值来源，由 SceneBuilder 赋值；为空时用代码默认值")]
        public CombatConfig config;

        public int Count { get; private set; }
        public int Max => T.stimMax;
        public bool IsUsing { get; private set; }
        public float Progress => IsUsing ? Mathf.Clamp01((Time.time - startTime) / Mathf.Max(0.01f, T.stimUseTime)) : 0f;
        public int Used { get; private set; }

        public System.Action Started;
        public System.Action Finished;

        PlayerTuning T => config != null ? config.player : PlayerTuning.Default;

        Health health;
        Weapon weapon;
        float startTime;
        bool automated;

        void Awake()
        {
            health = GetComponent<Health>();
            weapon = GetComponent<Weapon>();
            Count = T.stimStart;
            automated = DevFlags.Automated;
        }

        void Update()
        {
            if (IsUsing && Time.time - startTime >= T.stimUseTime) Finish();

            var kb = automated ? null : Keyboard.current;
            if (kb != null && kb.hKey.wasPressedThisFrame) TryUse();
        }

        /// <summary>开始注射。满血、没针、正在注射时返回 false。</summary>
        public bool TryUse()
        {
            if (IsUsing || Count <= 0 || health == null || health.IsDead) return false;
            if (health.currentHP >= health.maxHP) return false;
            IsUsing = true;
            startTime = Time.time;
            Count--;
            if (weapon != null) weapon.Suppressed = true;
            Started?.Invoke();
            return true;
        }

        void Finish()
        {
            IsUsing = false;
            Used++;
            if (weapon != null) weapon.Suppressed = false;
            health.Heal(T.stimHeal);
            Finished?.Invoke();
        }

        /// <summary>补给箱：加 amount 支，不超过上限。返回实际加了几支。</summary>
        public int Add(int amount)
        {
            int before = Count;
            Count = Mathf.Min(T.stimMax, Count + Mathf.Max(0, amount));
            return Count - before;
        }

        void OnDisable()
        {
            // 注射途中被禁用（死亡）：不要把武器永远锁住——死亡会另行锁定
            IsUsing = false;
        }
    }
}
