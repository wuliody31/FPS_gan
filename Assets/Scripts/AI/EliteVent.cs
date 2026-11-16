using UnityEngine;
using FPSGan.Gameplay;

namespace FPSGan.AI
{
    /// <summary>
    /// 精英背部的散热口（SPEC §7.3）：挂在一个单独的碰撞体上。打在这个碰撞体上的伤害倍率由它回答——
    /// 暴露时 ×2，没暴露时和护甲一样 ×0.5。武器按"被打中的碰撞体往上找到的第一个 IDamageModifier"取倍率，所以它优先于精英本体。
    /// </summary>
    public class EliteVent : MonoBehaviour, IDamageModifier
    {
        EliteAI owner;

        void Awake() => owner = GetComponentInParent<EliteAI>();

        public float DamageMultiplierFrom(GameObject attacker) => owner != null ? owner.VentMultiplier : 1f;
    }
}
