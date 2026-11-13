using UnityEngine;
using UnityEngine.InputSystem;
using FPSGan.Core;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// 第一人称移动 + 视角。数值见 SPEC §5.1：移动 5 m/s，冲刺 7 m/s，蹲行 2.5 m/s。
    /// 直接读 Keyboard / Mouse（工程只启用新 Input System，禁用 legacy Input）。
    /// 视角旋转：身体转 yaw，相机挂点转 pitch。
    /// 姿态（走 / 蹲 / 跑）写进 SquadNoise，敌人的脚步声侦测读它。
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerMotor : MonoBehaviour
    {
        [Header("移动（SPEC §5.1）")]
        public float walkSpeed = 5f;
        public float sprintSpeed = 7f;
        public float crouchSpeed = 2.5f;
        public float gravity = -20f;

        [Header("视角")]
        public float mouseSensitivity = 0.12f;
        public float pitchLimit = 85f;
        public Transform cameraPivot; // 相机挂点（eye）
        public float crouchEyeHeight = 1.0f;

        CharacterController cc;
        float pitch;
        float verticalVelocity;
        float standEyeHeight;
        bool cursorLocked;
        bool automated;

        public bool IsSprinting { get; private set; }
        public bool IsCrouching { get; private set; }

        /// <summary>bot / 测试用：外部移动输入，世界空间方向，长度 0–1。</summary>
        public Vector3 ExternalMove { get; set; }
        public bool UseExternalMove { get; set; }
        /// <summary>bot / 测试用：外部蹲、跑开关，与按键是"或"的关系。</summary>
        public bool ExternalCrouch { get; set; }
        public bool ExternalSprint { get; set; }

        void Awake()
        {
            cc = GetComponent<CharacterController>();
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
            var kb = Keyboard.current;
            var mouse = Mouse.current;

            if (!automated && kb != null)
            {
                // Esc 释放鼠标，点击游戏窗口重新锁定（编辑器调试方便）
                if (kb.escapeKey.wasPressedThisFrame && cursorLocked) LockCursor(false);
                else if (!cursorLocked && mouse != null && mouse.leftButton.wasPressedThisFrame)
                    LockCursor(true);

                if (cursorLocked && mouse != null)
                {
                    Vector2 delta = mouse.delta.ReadValue() * mouseSensitivity;
                    transform.Rotate(0f, delta.x, 0f, Space.Self);
                    pitch = Mathf.Clamp(pitch - delta.y, -pitchLimit, pitchLimit);
                    if (cameraPivot != null)
                        cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
                }
            }

            if (automated) kb = null; // 自检 / bot 在跑时不读真实键盘

            IsCrouching = ExternalCrouch || (kb != null && kb.leftCtrlKey.isPressed);
            IsSprinting = !IsCrouching && (ExternalSprint || (kb != null && kb.leftShiftKey.isPressed));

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
            bool moving = move.sqrMagnitude > 0.01f;

            SquadNoise.CurrentStance = IsCrouching ? SquadNoise.Stance.Crouch
                : IsSprinting && moving ? SquadNoise.Stance.Sprint
                : SquadNoise.Stance.Walk;

            if (cameraPivot != null)
            {
                var eye = cameraPivot.localPosition;
                eye.y = Mathf.MoveTowards(eye.y, IsCrouching ? crouchEyeHeight : standEyeHeight, 4f * Time.deltaTime);
                cameraPivot.localPosition = eye;
            }

            float speed = IsCrouching ? crouchSpeed : IsSprinting ? sprintSpeed : walkSpeed;

            if (cc.isGrounded && verticalVelocity < 0f) verticalVelocity = -2f;
            verticalVelocity += gravity * Time.deltaTime;

            cc.Move((move * speed + Vector3.up * verticalVelocity) * Time.deltaTime);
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
            Physics.SyncTransforms();
        }
    }
}
