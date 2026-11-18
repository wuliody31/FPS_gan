using System.Collections.Generic;
using UnityEngine;

namespace FPSGan.Gameplay
{
    /// <summary>所有可受伤对象的统一接口。武器只认这个，不认具体类型。</summary>
    public interface IDamageable
    {
        void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitNormal, GameObject source);
        bool IsDead { get; }
    }

    /// <summary>基础生命值组件。玩家 / 敌人 / 占位靶都用它。</summary>
    public class Health : MonoBehaviour, IDamageable
    {
        public float maxHP = 100f;
        public float currentHP;

        public bool IsDead => currentHP <= 0f;
        public float Normalized => maxHP > 0f ? Mathf.Clamp01(currentHP / maxHP) : 0f;

        public System.Action<float, float> Damaged;  // (damage, remaining)
        /// <summary>(伤害, 攻击来源的位置)。HUD 的受伤方向提示用。</summary>
        public System.Action<float, Vector3> DamagedFrom;
        /// <summary>(实际掉的血, 是谁打的；可能为 null)。统计"这只怪是谁打掉的"用。</summary>
        public System.Action<float, GameObject> DamagedBy;
        public System.Action<float> Healed;
        public System.Action Died;

        void Awake() => currentHP = maxHP;

        public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitNormal, GameObject source)
        {
            if (IsDead) return;
            float before = currentHP;
            currentHP -= amount;
            Damaged?.Invoke(amount, currentHP);
            DamagedFrom?.Invoke(amount, source != null ? source.transform.position : hitPoint);
            DamagedBy?.Invoke(Mathf.Min(amount, before), source);
            if (currentHP <= 0f)
            {
                currentHP = 0f;
                Died?.Invoke();
            }
        }

        public void ResetHP() => currentHP = maxHP;

        /// <summary>把已经倒下的角色拉起来（队友重新部署）。</summary>
        public void Revive(float hp)
        {
            currentHP = Mathf.Clamp(hp, 1f, maxHP);
            Healed?.Invoke(currentHP);
        }

        public void Heal(float amount)
        {
            if (IsDead || amount <= 0f) return;
            float before = currentHP;
            currentHP = Mathf.Min(maxHP, currentHP + amount);
            if (currentHP > before) Healed?.Invoke(currentHP - before);
        }
    }

    /// <summary>
    /// 小队成员登记表（玩家 + 队友）。敌人选目标、友伤判定、Director 统计小队血量都读这里。
    /// </summary>
    public static class SquadRegistry
    {
        public static readonly List<Health> Members = new List<Health>();

        public static void Register(Health h)
        {
            if (h != null && !Members.Contains(h)) Members.Add(h);
        }

        public static void Unregister(Health h) => Members.Remove(h);

        public static bool IsMember(Health h) => h != null && Members.Contains(h);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnLoad() => Members.Clear();
    }

    /// <summary>受击方的伤害倍率（暗杀 ×3、打翻 ×1.5 等）。武器在结算前查询。</summary>
    public interface IDamageModifier
    {
        float DamageMultiplierFrom(GameObject attacker);
    }

    /// <summary>可被完美猛击弹反的目标（狗扑咬前摇）。</summary>
    public interface IParryTarget
    {
        bool IsParryWindow { get; }
        void OnParried();
    }
}
