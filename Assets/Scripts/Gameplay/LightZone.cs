using UnityEngine;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// 断电后仍然亮着的一圈光（SPEC §7.4：撤离信标周围约 10 m）。站在圈里的小队成员，敌人按"灯亮"的距离侦测：
    /// 圈里看得清，但也会被远处发现；主动走出光圈是另一种打法。
    /// </summary>
    public class LightZone : MonoBehaviour
    {
        public float radius = 10f;

        void OnEnable() => SquadLight.Register(this);
        void OnDisable() => SquadLight.Unregister(this);

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.95f, 0.7f);
            Gizmos.DrawWireSphere(transform.position, radius);
        }
    }
}
