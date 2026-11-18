using UnityEngine;
using FPSGan.Core;
using FPSGan.Gameplay;

namespace FPSGan.AI
{
    /// <summary>一个敌人的感官参数（SPEC §7.4）。各种敌人从自己的 Tuning 里填。</summary>
    public struct SenseParams
    {
        public float visionRadius, blackoutVisionRadius, visionHalfAngle;
        public float hearWalk, hearCrouch, hearSprint;
        public float loudRadius, loudMemory;
        public float sightNearDistance, sightConfirmNear, sightConfirmFar, crouchSightMultiplier;
        public float suspicionDecay;
    }

    /// <summary>
    /// 三条侦测通道的共用实现（SPEC §7.4），带视觉警觉度：
    ///   视觉：视锥内、没被场景挡住 → 警觉度上涨，涨满才确认（越近越快，目标蹲着更慢）；看不见了慢慢降回 0
    ///   脚步：很近的全向半径，立刻确认（半径由队长的姿态决定）
    ///   枪声 / 爆炸：立刻确认
    /// 每个敌人持有一个实例（警觉度是它自己的状态）。目前枪兵在用；狗和无人机各有一份更早写的、规则相同的实现。
    /// </summary>
    public class EnemySense
    {
        /// <summary>视觉警觉度 0–1。</summary>
        public float Suspicion { get; private set; }
        /// <summary>正在盯着谁（警觉度大于 0 时）。</summary>
        public Health Suspect { get; private set; }

        /// <summary>直接认定已察觉（被叫醒、挨打）。</summary>
        public void Confirm() => Suspicion = 1f;

        /// <summary>每帧调一次。返回 true 表示这一帧确认了目标。eye 是眼睛的位置，forward 是朝向。</summary>
        public bool Tick(Vector3 eye, Vector3 forward, in SenseParams p, float dt, out Health found, out string reason)
        {
            found = null;
            reason = null;

            float vision = 0f; // 看得见的那个目标对应的视觉距离：断电后，没开手电、也不在光圈里的目标只有很短的距离
            float footstep = SquadNoise.CurrentStance == SquadNoise.Stance.Crouch ? p.hearCrouch
                : SquadNoise.CurrentStance == SquadNoise.Stance.Sprint ? p.hearSprint
                : p.hearWalk;

            Health nearest = null, visible = null;
            float nearestD = float.MaxValue, visibleD = float.MaxValue;
            foreach (var m in SquadRegistry.Members)
            {
                if (m == null || m.IsDead) continue;
                float d = FlatDistance(eye, m.transform.position);
                if (d < nearestD) { nearestD = d; nearest = m; }
                float reach = SquadLight.IsLit(m.transform.position) ? p.visionRadius : p.blackoutVisionRadius;
                if (d <= reach && d < visibleD && InCone(eye, forward, m, p.visionHalfAngle) && CanSee(eye, m))
                {
                    visibleD = d;
                    visible = m;
                    vision = reach;
                }
            }
            if (nearest == null) return false;

            if (nearestD <= footstep)
            {
                found = nearest;
                reason = "footsteps";
                return true;
            }
            if (SquadNoise.LoudHeardAt(eye, p.loudRadius, p.loudMemory))
            {
                found = nearest;
                reason = "loud";
                return true;
            }

            if (visible != null)
            {
                Suspect = visible;
                float t = Mathf.InverseLerp(p.sightNearDistance, vision, visibleD);
                float confirm = Mathf.Lerp(p.sightConfirmNear, p.sightConfirmFar, t);
                if (SquadNoise.CurrentStance == SquadNoise.Stance.Crouch) confirm *= p.crouchSightMultiplier;
                Suspicion = Mathf.Min(1f, Suspicion + dt / Mathf.Max(0.01f, confirm));
                if (Suspicion >= 1f)
                {
                    found = visible;
                    reason = "vision";
                    return true;
                }
            }
            else
            {
                Suspicion = Mathf.Max(0f, Suspicion - dt / Mathf.Max(0.01f, p.suspicionDecay));
                if (Suspicion <= 0f) Suspect = null;
            }
            return false;
        }

        static bool InCone(Vector3 eye, Vector3 forward, Health m, float halfAngle)
        {
            Vector3 to = m.transform.position - eye;
            to.y = 0f;
            forward.y = 0f;
            return Vector3.Angle(forward, to) <= halfAngle;
        }

        /// <summary>从 from 能不能看到 m：只有场景几何体挡视线，打到角色（目标本人、别的敌人、别的队员）不算遮挡。</summary>
        public static bool CanSee(Vector3 from, Health m)
        {
            if (!Physics.Linecast(from, Center(m), out var hit, ~0, QueryTriggerInteraction.Ignore)) return true;
            return hit.collider.GetComponentInParent<Health>() != null;
        }

        public static Vector3 Center(Health m)
        {
            var col = m.GetComponent<Collider>();
            return col != null ? col.bounds.center : m.transform.position + Vector3.up;
        }

        static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f; b.y = 0f;
            return Vector3.Distance(a, b);
        }
    }
}
