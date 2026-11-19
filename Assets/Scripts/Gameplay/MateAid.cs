using UnityEngine;
using UnityEngine.InputSystem;
using FPSGan.Core;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// 玩家扶人（SPEC §5.5）：站在倒地的队友旁边按住 E，读满 reviveSeconds 把他扶起来。挂在玩家身上。
    /// 扶人优先于读 relay：倒地的队友就躺在 relay 旁边时，E 先扶人（Downable.PlayerReviving 为 true 时 relay 不读条）。
    /// 自己倒地了扶不了别人。（原设计里的"拖拽"在 v0.9.2 删掉了：倒地的队友只能扶，或者丢下。）
    /// </summary>
    public class MateAid : MonoBehaviour
    {
        [Tooltip("数值来源，由 SceneBuilder 赋值；为空时用代码默认值")]
        public CombatConfig config;

        /// <summary>bot / 测试用：等同于按住 E。</summary>
        public bool ExternalHold { get; set; }
        /// <summary>够得着的、最近的那个倒地队友；没有就是 null。</summary>
        public Downable Target { get; private set; }
        public bool IsReviving { get; private set; }
        /// <summary>本局扶起了几个人。</summary>
        public int Revives { get; private set; }

        SquadTuning S => config != null ? config.squad : SquadTuning.Default;

        Health health;
        bool automated;

        void Awake()
        {
            health = GetComponent<Health>();
            automated = DevFlags.Automated;
        }

        void Update()
        {
            Target = null;
            bool able = health == null || !health.IsOut;
            if (able)
            {
                float best = S.reviveRange;
                foreach (var d in Downable.All)
                {
                    if (d == null || !d.IsDowned || d.gameObject == gameObject) continue;
                    Vector3 to = d.transform.position - transform.position;
                    to.y = 0f;
                    if (to.magnitude > best) continue;
                    best = to.magnitude;
                    Target = d;
                }
            }

            var kb = automated ? null : Keyboard.current; // 自检 / bot 在跑时不读真实键盘
            bool held = ExternalHold || (kb != null && kb.eKey.isPressed);
            var patient = Target;
            IsReviving = patient != null && held && patient.TickRevive(gameObject, Time.deltaTime);
            if (IsReviving && !patient.IsDowned) Revives++; // 这一帧扶满了
            Downable.PlayerReviving = IsReviving;
        }

        void OnDisable()
        {
            IsReviving = false;
            Downable.PlayerReviving = false;
        }
    }
}
