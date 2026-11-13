using UnityEngine;
using UnityEngine.InputSystem;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// 第一人称移动 + 视角。数值见 SPEC §5.1：移动 5 m/s，冲刺 7 m/s。
    /// 直接读 Keyboard / Mouse（工程只启用新 Input System，禁用 legacy Input）。
    /// 视角旋转：身体转 yaw，相机转 pitch。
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

        CharacterController cc;
        float pitch;
        float verticalVelocity;
        bool cursorLocked = true;

        public bool IsSprinting { get; private set; }
        public bool IsCrouching { get; private set; }
        /// <summary>给 AutoPlayBot / 测试用：外部设置移动输入（世界空间方向，长度 0–1）。</summary>
        public Vector3 ExternalMove { get; set; }
        public bool UseExternalMove { get; set; }

        void Awake()
        {
            cc = GetComponent<CharacterController>();
            if (cameraPivot == null && Camera.main != null)
                cameraPivot = Camera.main.transform;
            LockCursor(true);
        }

        void OnEnable() => SquadRegistry.Register(GetComponent<Health>());
        void OnDisable() => SquadRegistry.Unregister(GetComponent<Health>());

        void Update()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb == null) return;

            // Esc 释放鼠标，点击游戏窗口重新锁定（编辑器调试方便）
            if (kb.escapeKey.wasPressedThisFrame && cursorLocked) LockCursor(false);
            else if (!cursorLocked && mouse != null && mouse.leftButton.wasPressedThisFrame)
                LockCursor(true);

            if (cursorLocked && mouse != null)
            {
                float mx = mouse.delta.ReadValue().x * mouseSensitivity;
                float my = mouse.delta.ReadValue().y * mouseSensitivity;
                transform.Rotate(0f, mx, 0f, Space.Self);
                pitch = Mathf.Clamp(pitch - my, -pitchLimit, pitchLimit);
                if (cameraPivot != null)
                    cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            }

            IsSprinting = kb.leftShiftKey.isPressed && !IsCrouching;
            IsCrouching = kb.leftCtrlKey.isPressed;

            Vector2 moveInput = Vector2.zero;
            if (UseExternalMove)
            {
                moveInput = new Vector2(ExternalMove.x, ExternalMove.z);
            }
            else
            {
                if (kb.wKey.isPressed) moveInput.y += 1f;
                if (kb.sKey.isPressed) moveInput.y -= 1f;
                if (kb.dKey.isPressed) moveInput.x += 1f;
                if (kb.aKey.isPressed) moveInput.x -= 1f;
            }

            float speed = IsCrouching ? crouchSpeed : IsSprinting ? sprintSpeed : walkSpeed;
            Vector3 move = (transform.right * moveInput.x + transform.forward * moveInput.y);
            if (move.sqrMagnitude > 1f) move.Normalize();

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

        /// <summary>自动驾驶用：直接设置 yaw。</summary>
        public void SetYaw(float degrees) => transform.rotation = Quaternion.Euler(0f, degrees, 0f);
    }
}
