using UnityEngine;
using UnityEngine.InputSystem;
using FPSGan.Core;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// 第一人称移动 + 视角（SPEC §5.1）。数值来自 CombatConfig.player。
    /// 直接读 Keyboard / Mouse（工程只启用新 Input System，禁用 legacy Input）。
    /// 身体转 yaw，相机挂点转 pitch；后坐力是叠加在相机挂点上的一个会自己回正的偏移。
    /// 姿态（走 / 蹲 / 跑）写进 SquadNoise，敌人的脚步声侦测读它。
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerMotor : MonoBehaviour
    {
        [Tooltip("数值来源，由 SceneBuilder 赋值；为空时用代码默认值")]
        public CombatConfig config;
        public float gravity = -20f;

        [Header("视角")]
        public float pitchLimit = 85f;
        public Transform cameraPivot; // 相机挂点（eye）
        public float crouchEyeHeight = 1.0f;
        [Tooltip("倒地爬行时的眼睛高度")]
        public float downedEyeHeight = 0.45f;

        PlayerTuning T => config != null ? config.player : PlayerTuning.Default;
        SquadTuning S => config != null ? config.squad : SquadTuning.Default;

        CharacterController cc;
        Health health;
        float pitch;
        float verticalVelocity;
        float standEyeHeight;
        bool cursorLocked;
        bool automated;
        Vector2 recoil;        // 当前镜头偏移（x = yaw，y = pitch，度）
        Vector2 recoilTarget;  // 后坐力的目标偏移，持续向 0 回落
        float roll;            // 每发的左右晃动（度），很快衰减
        float rollTarget;
        const float GroundGrace = 0.2f;
        float airborneTime;    // 连续多久 CharacterController 没踩到地了
        float groundStepOffset;
        bool jumpQueued;

        public bool IsSprinting { get; private set; }
        public bool IsCrouching { get; private set; }
        public bool IsMoving { get; private set; }
        public bool IsDead { get; private set; }
        /// <summary>
        /// 脚在地上。CharacterController.isGrounded 在斜面、台阶沿上会闪一两帧，瞬移之后也要先掉 0.1 m 才落地，
        /// 所以离地超过 GroundGrace 才算在空中；起跳的那一帧立刻算离地。
        /// </summary>
        public bool IsGrounded => airborneTime < GroundGrace;
        /// <summary>本局跳了几次（自检 / 日志用）。</summary>
        public int Jumps { get; private set; }
        /// <summary>倒地了（SPEC §5.5）：只能爬，等队友来扶。</summary>
        public bool IsDowned => health != null && health.IsDowned;
        public float WalkSpeed => T.walkSpeed;
        public float AimMoveSpeed => T.aimMoveSpeed;
        /// <summary>后坐力当前把镜头顶起了多少度。</summary>
        public float RecoilPitchDeg => recoil.y;
        /// <summary>举枪到位程度 0–1，由 Weapon 每帧写入。举枪时走得慢、不能冲刺、鼠标灵敏度按视野缩小。</summary>
        public float AimBlend { get; set; }

        /// <summary>bot / 测试用：外部移动输入，世界空间方向，长度 0–1。</summary>
        public Vector3 ExternalMove { get; set; }
        public bool UseExternalMove { get; set; }
        /// <summary>bot / 测试用：外部蹲、跑开关，与按键是"或"的关系。</summary>
        public bool ExternalCrouch { get; set; }
        /// <summary>指令轮盘开着时为 true：鼠标用来选指令，不转视角。</summary>
        public bool LookSuppressed { get; set; }
        public bool ExternalSprint { get; set; }
        /// <summary>身体的碰撞体刚被关掉又打开（瞬移）。之前对它设过的 Physics.IgnoreCollision 都失效了，要重新设。</summary>
        public event System.Action BodyReset;

        void Awake()
        {
            cc = GetComponent<CharacterController>();
            groundStepOffset = cc.stepOffset;
            health = GetComponent<Health>();
            if (health != null)
            {
                health.maxHP = T.maxHP;
                health.currentHP = T.maxHP;
                health.Died += OnDied;
                health.Downed += OnDowned;
                health.Revived += OnRevived;
            }
            if (cameraPivot == null && Camera.main != null)
                cameraPivot = Camera.main.transform;
            if (cameraPivot != null) standEyeHeight = cameraPivot.localPosition.y;

            automated = DevFlags.Automated;
            if (!automated) LockCursor(true);
        }

        void OnEnable() => SquadRegistry.Register(GetComponent<Health>());
        void OnDisable() => SquadRegistry.Unregister(GetComponent<Health>());

        void Update()
        {
            float dt = Time.deltaTime;

            if (IsDead)
            {
                // 倒地：镜头落到地面高度并侧倾
                if (cameraPivot != null)
                {
                    var eye = cameraPivot.localPosition;
                    eye.y = Mathf.MoveTowards(eye.y, 0.35f, 2.5f * dt);
                    cameraPivot.localPosition = eye;
                    cameraPivot.localRotation = Quaternion.Slerp(cameraPivot.localRotation,
                        Quaternion.Euler(-10f, 0f, 55f), 3f * dt);
                }
                verticalVelocity += gravity * dt;
                cc.Move(Vector3.up * verticalVelocity * dt);
                return;
            }

            var kb = Keyboard.current;
            var mouse = Mouse.current;

            if (!automated && kb != null)
            {
                // Esc 释放鼠标，点击游戏窗口重新锁定（编辑器调试方便）
                if (kb.escapeKey.wasPressedThisFrame && cursorLocked) LockCursor(false);
                else if (!cursorLocked && mouse != null && mouse.leftButton.wasPressedThisFrame)
                    LockCursor(true);

                // 灵敏度：[ 降低、] 提高、\ 回到基准。能调的范围在 CombatConfig.player.sensitivityMin / Max，选好的值记在 PlayerPrefs（LookSettings）
                if (kb.leftBracketKey.wasPressedThisFrame) LookSettings.Step(T, -1);
                if (kb.rightBracketKey.wasPressedThisFrame) LookSettings.Step(T, 1);
                if (kb.backslashKey.wasPressedThisFrame) LookSettings.Set(T, 1f);

                if (cursorLocked && mouse != null && !LookSuppressed)
                {
                    // 开镜时视野变窄，灵敏度按比例降低，手感才一致
                    float fovScale = Mathf.Lerp(1f, T.adsFov / 60f, AimBlend);
                    Vector2 delta = mouse.delta.ReadValue() * (T.mouseSensitivity * LookSettings.Multiplier(T) * fovScale);
                    transform.Rotate(0f, delta.x, 0f, Space.Self);
                    pitch = Mathf.Clamp(pitch - delta.y, -pitchLimit, pitchLimit);
                }
            }

            // 后坐力：快速顶到目标偏移，目标再慢慢回到 0
            recoilTarget = Vector2.Lerp(recoilTarget, Vector2.zero, T.recoilReturn * dt);
            recoil = Vector2.Lerp(recoil, recoilTarget, 30f * dt);
            rollTarget = Mathf.Lerp(rollTarget, 0f, 14f * dt);
            roll = Mathf.Lerp(roll, rollTarget, 40f * dt);
            if (cameraPivot != null)
                cameraPivot.localRotation = Quaternion.Euler(pitch - recoil.y, recoil.x, roll);

            if (automated) kb = null; // 自检 / bot 在跑时不读真实键盘

            bool aiming = AimBlend > 0.01f;
            bool downed = IsDowned;
            IsCrouching = downed || ExternalCrouch || (kb != null && kb.leftCtrlKey.isPressed);
            IsSprinting = !IsCrouching && !aiming && (ExternalSprint || (kb != null && kb.leftShiftKey.isPressed));

            Vector3 move;
            if (UseExternalMove)
            {
                move = ExternalMove;
                move.y = 0f;
            }
            else
            {
                Vector2 input = Vector2.zero;
                if (kb != null)
                {
                    if (kb.wKey.isPressed) input.y += 1f;
                    if (kb.sKey.isPressed) input.y -= 1f;
                    if (kb.dKey.isPressed) input.x += 1f;
                    if (kb.aKey.isPressed) input.x -= 1f;
                }
                move = transform.right * input.x + transform.forward * input.y;
            }
            if (move.sqrMagnitude > 1f) move.Normalize();
            IsMoving = move.sqrMagnitude > 0.01f;

            if (cc.isGrounded) airborneTime = 0f;
            else airborneTime += dt;

            // 跳起来就不算"蹲着走"了：脚步声按走路算
            SquadNoise.CurrentStance = IsCrouching && IsGrounded ? SquadNoise.Stance.Crouch
                : IsSprinting && IsMoving ? SquadNoise.Stance.Sprint
                : SquadNoise.Stance.Walk;

            if (cameraPivot != null)
            {
                var eye = cameraPivot.localPosition;
                eye.y = Mathf.MoveTowards(eye.y, downed ? downedEyeHeight : IsCrouching ? crouchEyeHeight : standEyeHeight, 4f * dt);
                cameraPivot.localPosition = eye;
            }

            float speed = IsCrouching ? T.crouchSpeed : IsSprinting ? T.sprintSpeed : T.walkSpeed;
            if (!IsCrouching) speed = Mathf.Lerp(speed, T.aimMoveSpeed, AimBlend);
            if (downed) speed = S.crawlSpeed;

            if (cc.isGrounded && verticalVelocity < 0f) verticalVelocity = -2f;

            // 跳跃（空格）：脚在地上、没倒地才能跳。速度按"正好跳到 jumpHeight"算
            bool wantJump = jumpQueued || (kb != null && kb.spaceKey.wasPressedThisFrame);
            jumpQueued = false;
            if (wantJump && IsGrounded && !downed)
            {
                verticalVelocity = Mathf.Sqrt(2f * -gravity * Mathf.Max(0f, T.jumpHeight));
                airborneTime = GroundGrace;
                Jumps++;
            }
            verticalVelocity += gravity * dt;

            // 空中不"迈台阶"：不然贴着矮掩体跳，台阶逻辑会把人再往上抬 0.3 m
            cc.stepOffset = IsGrounded ? groundStepOffset : 0f;
            var hit = cc.Move((move * speed + Vector3.up * verticalVelocity) * dt);
            if ((hit & CollisionFlags.Above) != 0 && verticalVelocity > 0f) verticalVelocity = 0f; // 头顶到屋顶：不贴着天花板滑
        }

        /// <summary>bot / 测试用：跳一次（等同于按空格）。脚不在地上或者倒地时不跳，返回 false。</summary>
        public bool Jump()
        {
            if (!IsGrounded || IsDowned || IsDead) return false;
            jumpQueued = true;
            return true;
        }

        /// <summary>开火时由 Weapon 调用：镜头上跳 pitchDeg、左右偏 yawDeg（度）。</summary>
        public void AddRecoil(float pitchDeg, float yawDeg)
        {
            // 一部分上跳不回正，要玩家自己压枪。自动化运行时没人压枪，全部走会回正的那部分
            float permanent = automated ? 0f : pitchDeg * T.recoilPermanentFraction;
            pitch = Mathf.Clamp(pitch - permanent, -pitchLimit, pitchLimit);

            recoilTarget.y = Mathf.Min(recoilTarget.y + pitchDeg - permanent, T.recoilMaxClimb);
            recoilTarget.x = Mathf.Clamp(recoilTarget.x + yawDeg, -4f, 4f);
            rollTarget = Random.Range(-T.recoilRoll, T.recoilRoll);
        }

        void OnDied()
        {
            IsDead = true;
            UseExternalMove = false;
            SetGear(false);
            GameState.Instance?.Lose("玩家阵亡");
        }

        /// <summary>
        /// 倒地：只能爬。近战、治疗针、投掷物都用不了。SPEC §5.5 写的是"倒地时只能用手枪"——手枪还没做，所以现在倒地时枪也用不了。
        /// </summary>
        void OnDowned() => SetGear(false);

        void OnRevived() => SetGear(true);

        void SetGear(bool usable)
        {
            // 先停组件再锁枪：治疗针 / 投掷物被停掉的时候会自己把枪解锁
            foreach (var b in GetComponents<Behaviour>())
                if (b is MeleeSlam || b is StimPack || b is GrenadeThrower || b is BlinkThrower) b.enabled = usable;
            var weapon = GetComponent<Weapon>();
            if (weapon != null) weapon.Suppressed = !usable;
        }

        void LockCursor(bool locked)
        {
            cursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        /// <summary>bot / 测试用：直接设置 yaw。</summary>
        public void SetYaw(float degrees) => transform.rotation = Quaternion.Euler(0f, degrees, 0f);

        /// <summary>bot / 测试用：瞬移。CharacterController 开着时直接改 position 可能被它覆盖，所以先关再开。</summary>
        public void Teleport(Vector3 position)
        {
            cc.enabled = false;
            transform.position = position;
            cc.enabled = true;
            verticalVelocity = 0f;
            airborneTime = 0f;
            Physics.SyncTransforms();
            BodyReset?.Invoke();
        }
    }
}
