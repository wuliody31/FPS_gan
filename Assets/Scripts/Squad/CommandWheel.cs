using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using FPSGan.Core;
using FPSGan.Gameplay;
using FPSGan.Objectives;

namespace FPSGan.Squad
{
    /// <summary>
    /// 小队指令的输入（SPEC §5.3），挂在玩家身上。两种下法，走的是同一个 Issue()：
    ///   轮盘：按住 Q 出轮盘，移动鼠标选一项，松开确认。
    ///         上 = 集火（准星指着的敌人）   右 = 坚守（准星指着的位置）   下 = 跟随   左 = 保护
    ///         左下 = 协助（站在可读的 relay 旁才有这一项；没有的时候左下那一片归跟随 / 保护）
    ///   直接按键：Z 跟随 / X 坚守 / C 集火 / V 保护 / B 协助，按下的那一帧就生效。
    /// 轮盘开着时鼠标不转视角（准星停在按下 Q 时指的地方，所以"集火 / 坚守"用的还是那个目标）。
    /// 不动鼠标就松开 = 取消。指令本身存在 SquadOrders 里（四个模式的规则也写在那里）；bot 和自检走 Issue() 或者直接写 SquadOrders。
    /// </summary>
    public class CommandWheel : MonoBehaviour
    {
        [Tooltip("数值来源，由 SceneBuilder 赋值；为空时用代码默认值")]
        public CombatConfig config;

        /// <summary>轮盘上的五项，顺序是 上 / 右 / 下 / 左 / 左下。</summary>
        public static readonly SquadOrder[] Slots = { SquadOrder.Focus, SquadOrder.Hold, SquadOrder.Follow, SquadOrder.Protect, SquadOrder.Assist };

        /// <summary>直接下这条指令的键（HUD 上显示用）。</summary>
        public static string Hotkey(SquadOrder order) =>
            order == SquadOrder.Follow ? "Z" : order == SquadOrder.Hold ? "X" : order == SquadOrder.Focus ? "C" : order == SquadOrder.Protect ? "V" : "B";

        public bool IsOpen { get; private set; }
        /// <summary>鼠标现在指着 Slots 里的第几项；-1 = 还在中间的死区里。</summary>
        public int Selected { get; private set; } = -1;
        /// <summary>上一次下不了指令的原因（HUD 显示几秒）。</summary>
        public string Refusal { get; private set; } = "";
        public float RefusedAt { get; private set; } = -99f;
        /// <summary>现在能不能下"协助"：站在一个没切断、没锁着的 relay 旁边。</summary>
        public bool AssistAvailable => RelayInReach() != null;

        const float DeadZone = 30f;       // 鼠标要移出这么多像素才算选中
        const float MaxPointer = 140f;
        const float FocusAimDeg = 6f;     // 准星和敌人的夹角在这以内才算"指着它"
        const float FocusMaxDistance = 80f;
        const float HoldMaxDistance = 60f;
        const float HoldFallbackDistance = 15f;

        SquadTuning T => config != null ? config.squad : SquadTuning.Default;

        PlayerMotor motor;
        Weapon weapon;
        Health health;
        Vector2 pointer;
        bool automated;

        void Awake()
        {
            motor = GetComponent<PlayerMotor>();
            weapon = GetComponent<Weapon>();
            health = GetComponent<Health>();
            automated = DevFlags.Automated;
            SquadOrders.Reset(); // 新的一局从"跟随"开始
        }

        void Update()
        {
            // 到期的指令在这里回退：队友全倒下时没有别人替它计时
            SquadOrders.Tick();

            if (health != null && health.IsDead)
            {
                if (IsOpen) Close();
                return;
            }
            var kb = automated ? null : Keyboard.current; // 自检 / bot 在跑时不读真实键盘
            if (kb == null) return;

            if (!IsOpen)
            {
                if (kb.qKey.wasPressedThisFrame) Open();
                // 直接下指令（v0.9.1）：按下的那一帧就生效，不用开轮盘、不打断视角。目标和轮盘一样，取准星现在指的地方。
                // 用左手底下那一排 Z X C V B 而不是数字键：1 / 2 留给了切换武器
                else if (kb.zKey.wasPressedThisFrame) Issue(SquadOrder.Follow);
                else if (kb.xKey.wasPressedThisFrame) Issue(SquadOrder.Hold);
                else if (kb.cKey.wasPressedThisFrame) Issue(SquadOrder.Focus);
                else if (kb.vKey.wasPressedThisFrame) Issue(SquadOrder.Protect);
                else if (kb.bKey.wasPressedThisFrame) Issue(SquadOrder.Assist);
                return;
            }

            var mouse = Mouse.current;
            if (mouse != null) pointer = Vector2.ClampMagnitude(pointer + mouse.delta.ReadValue(), MaxPointer);
            Selected = SlotAt(pointer, AssistAvailable);

            if (!kb.qKey.isPressed)
            {
                int chosen = Selected;
                Close();
                if (chosen >= 0) Issue(Slots[chosen]);
            }
        }

        /// <summary>鼠标指着哪一项。协助（左下）只在能下的时候占一片 45° 的扇区；别的时候四个方向各占 90°。</summary>
        static int SlotAt(Vector2 p, bool assistAvailable)
        {
            if (p.magnitude < DeadZone) return -1;
            if (assistAvailable && p.x < 0f && p.y < 0f)
            {
                float fromLeft = Mathf.Atan2(-p.y, -p.x) * Mathf.Rad2Deg; // 0 = 正左，90 = 正下
                if (fromLeft > 22.5f && fromLeft < 67.5f) return 4;
            }
            if (Mathf.Abs(p.y) >= Mathf.Abs(p.x)) return p.y > 0f ? 0 : 2;
            return p.x > 0f ? 1 : 3;
        }

        void Open()
        {
            IsOpen = true;
            pointer = Vector2.zero;
            Selected = -1;
            if (motor != null) motor.LookSuppressed = true;
        }

        void Close()
        {
            IsOpen = false;
            Selected = -1;
            if (motor != null) motor.LookSuppressed = false;
        }

        void OnDisable()
        {
            if (IsOpen) Close();
        }

        /// <summary>
        /// 测试用：模拟"按住 Q → 鼠标移到 pointerOffset（像素，y 向上）→ 松开"。走的是和按键同一套选中与下指令的代码。
        /// lookLocked = 轮盘开着的时候视角有没有被锁住。返回指令下没下成。
        /// </summary>
        public bool DebugWheel(Vector2 pointerOffset, out bool lookLocked)
        {
            Open();
            pointer = Vector2.ClampMagnitude(pointerOffset, MaxPointer);
            Selected = SlotAt(pointer, AssistAvailable);
            lookLocked = motor != null && motor.LookSuppressed;
            int chosen = Selected;
            Close();
            return chosen >= 0 && Issue(Slots[chosen]);
        }

        /// <summary>测试用：把轮盘开着不关（鼠标停在 pointerOffset 上），或者不下指令直接关掉。给自检截图用。</summary>
        public void DebugShow(bool open, Vector2 pointerOffset = default)
        {
            if (!open)
            {
                Close();
                return;
            }
            Open();
            pointer = Vector2.ClampMagnitude(pointerOffset, MaxPointer);
            Selected = SlotAt(pointer, AssistAvailable);
        }

        /// <summary>按现在准星指的地方下一条指令。下不了（没指着敌人 / 旁边没有 relay）返回 false。</summary>
        public bool Issue(SquadOrder order)
        {
            switch (order)
            {
                case SquadOrder.Follow:
                    SquadOrders.Follow();
                    return true;
                case SquadOrder.Protect:
                    SquadOrders.Protect();
                    return true;
                case SquadOrder.Hold:
                    SquadOrders.Hold(AimGroundPoint());
                    return true;
                case SquadOrder.Focus:
                    var enemy = AimEnemy();
                    if (enemy == null) return Refuse("集火：准星上没有敌人");
                    return SquadOrders.Focus(enemy, T.focusSeconds);
                default:
                    var relay = RelayInReach();
                    if (relay == null) return Refuse("协助：要站在中继器旁边");
                    return SquadOrders.Assist(relay);
            }
        }

        bool Refuse(string why)
        {
            Refusal = why;
            RefusedAt = Time.time;
            return false;
        }

        Camera Cam => weapon != null && weapon.cam != null ? weapon.cam : Camera.main;

        /// <summary>离准星最近、夹角在 FocusAimDeg 以内、而且没被场景挡住的敌人。</summary>
        IEnemy AimEnemy()
        {
            var cam = Cam;
            if (cam == null) return null;
            Vector3 origin = cam.transform.position, fwd = cam.transform.forward;
            IEnemy best = null;
            float bestAngle = FocusAimDeg;
            foreach (var e in EnemyRegistry.All)
            {
                if (e == null || (e as Object) == null || !e.IsAlive) continue;
                Vector3 to = e.AimPoint - origin;
                if (to.magnitude > FocusMaxDistance) continue;
                float angle = Vector3.Angle(fwd, to);
                if (angle >= bestAngle) continue;
                // 只有场景几何体算遮挡；打到角色（它自己、别的敌人、队友）不算
                if (Physics.Linecast(origin, e.AimPoint, out var hit, ~0, QueryTriggerInteraction.Ignore) &&
                    hit.collider.GetComponentInParent<Health>() == null) continue;
                best = e;
                bestAngle = angle;
            }
            return best;
        }

        /// <summary>准星指着的地面位置：视线打到的点旁边最近的可行走位置；什么都没打到就取正前方一段距离。</summary>
        Vector3 AimGroundPoint()
        {
            var cam = Cam;
            Vector3 origin = cam != null ? cam.transform.position : transform.position + Vector3.up * 1.6f;
            Vector3 fwd = cam != null ? cam.transform.forward : transform.forward;
            Vector3 point;
            if (Physics.Raycast(origin, fwd, out var hit, HoldMaxDistance, ~0, QueryTriggerInteraction.Ignore)) point = hit.point;
            else
            {
                Vector3 flat = fwd;
                flat.y = 0f;
                point = transform.position + (flat.sqrMagnitude > 0.001f ? flat.normalized : transform.forward) * HoldFallbackDistance;
            }
            if (NavMesh.SamplePosition(point, out var nav, 5f, NavMesh.AllAreas)) point = nav.position;
            return point;
        }

        RelayObjective RelayInReach()
        {
            foreach (var r in RelayObjective.All)
                if (r != null && !r.IsCut && !r.IsLocked && r.PlayerInRange) return r;
            return null;
        }
    }
}
