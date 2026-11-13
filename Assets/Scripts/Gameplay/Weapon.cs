using UnityEngine;
using UnityEngine.InputSystem;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// 步枪：hitscan + 曳光（SPEC §5.1：20 伤害 / 600 RPM / 弹匣 30 / 备弹 90 / 换弹 2 s）。
    /// 右键 ADS：散布 −50%。开火事件供 Director 与敌人侦测使用。
    /// </summary>
    public class Weapon : MonoBehaviour
    {
        [Header("数值（SPEC §5.1）")]
        public float damage = 20f;
        public float roundsPerMinute = 600f;
        public int magSize = 30;
        public int reserveAmmo = 90;
        public float reloadTime = 2f;
        public float range = 150f;
        public float baseSpreadDeg = 1.2f;
        [Tooltip("ADS 时散布倍率")]
        public float adsSpreadMultiplier = 0.5f;

        [Header("引用")]
        public Transform muzzle;
        public Camera cam;
        public LayerMask hitMask = ~0;

        public int MagAmmo { get; private set; }
        public int Reserve => reserveAmmo;
        public bool IsReloading { get; private set; }
        public bool IsAiming { get; private set; }
        public float TotalAmmo => MagAmmo + reserveAmmo;

        public System.Action Fired;   // 敌人/导演侦测用（暴露）
        public System.Action<Vector3, Vector3> Tracer; // (from, to) 视觉
        public System.Action<IDamageable, float> Hit;  // (目标, 伤害) 命中反馈

        float nextFireTime;
        float reloadEndTime;

        void Awake()
        {
            MagAmmo = magSize;
            if (cam == null) cam = GetComponentInChildren<Camera>();
            Fired += () => FPSGan.AI.PlayerNoise.LastFireTime = Time.time;
        }

        void Update()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb == null) return;

            if (kb.rKey.wasPressedThisFrame) StartReload();

            if (mouse == null)
            {
                // 无鼠标（headless/测试）时留一个代码触发口
                return;
            }

            IsAiming = mouse.rightButton.isPressed;

            if (mouse.leftButton.isPressed && Time.time >= nextFireTime)
                TryFire();

            if (IsReloading && Time.time >= reloadEndTime)
                FinishReload();
        }

        public void StartReload()
        {
            if (IsReloading || MagAmmo >= magSize || reserveAmmo <= 0) return;
            IsReloading = true;
            reloadEndTime = Time.time + reloadTime;
        }

        void FinishReload()
        {
            IsReloading = false;
            int need = magSize - MagAmmo;
            int take = Mathf.Min(need, reserveAmmo);
            MagAmmo += take;
            reserveAmmo -= take;
        }

        public void AddReserveAmmo(int amount) => reserveAmmo += Mathf.Max(0, amount);

        void TryFire()
        {
            if (IsReloading) return;
            if (MagAmmo <= 0) { StartReload(); return; }

            nextFireTime = Time.time + 60f / roundsPerMinute;
            MagAmmo--;

            Vector3 origin = cam != null ? cam.transform.position : transform.position;
            Vector3 dir = cam != null ? cam.transform.forward : transform.forward;
            float spread = baseSpreadDeg * (IsAiming ? adsSpreadMultiplier : 1f);
            dir = Quaternion.Euler(
                Random.Range(-spread, spread),
                Random.Range(-spread, spread),
                0f) * dir;

            Vector3 end = origin + dir * range;
            if (Physics.Raycast(origin, dir, out var hit, range, hitMask, QueryTriggerInteraction.Ignore))
            {
                end = hit.point;
                if (TryDamage(hit, out var dmg))
                    Hit?.Invoke(dmg, damage * MultiplierFor(hit.collider));
            }

            Vector3 from = muzzle != null ? muzzle.position : origin;
            Tracer?.Invoke(from, end);
            Fired?.Invoke();
        }

        /// <summary>测试 / bot 用：直接朝一个点开一枪（同样触发反馈事件）。</summary>
        public void FireAt(Vector3 point)
        {
            if (Time.time < nextFireTime || MagAmmo <= 0 || IsReloading) return;
            nextFireTime = Time.time + 60f / roundsPerMinute;
            MagAmmo--;
            Vector3 origin = cam != null ? cam.transform.position : transform.position;
            Vector3 dir = (point - origin).normalized;
            Vector3 end = point;
            if (Physics.Raycast(origin, dir, out var hit, range, hitMask, QueryTriggerInteraction.Ignore))
            {
                end = hit.point;
                if (TryDamage(hit, out var dmg))
                    Hit?.Invoke(dmg, damage * MultiplierFor(hit.collider));
            }
            Tracer?.Invoke(muzzle != null ? muzzle.position : origin, end);
            Fired?.Invoke();
        }

        /// <summary>结算伤害：查询 IDamageModifier（暗杀 / 打翻倍率）后调用。</summary>
        bool TryDamage(RaycastHit hit, out IDamageable dmg)
        {
            dmg = hit.collider.GetComponentInParent<IDamageable>();
            if (dmg == null || dmg.IsDead) return false;
            if (SquadRegistry.IsMember(dmg as Health)) return false; // 子弹不伤小队成员
            dmg.TakeDamage(damage * MultiplierFor(hit.collider), hit.point, hit.normal, gameObject);
            return true;
        }

        float MultiplierFor(Collider col)
        {
            var mod = col.GetComponentInParent<IDamageModifier>();
            return mod != null ? Mathf.Max(0f, mod.DamageMultiplierFrom(gameObject)) : 1f;
        }
    }
}
