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
        public System.Action<IDamageable, float> Hit;  // (目标, 实际伤害) 命中反馈
        public System.Action<Vector3, Vector3, bool> Impact; // (落点, 法线, 是否打在角色身上)

        float nextFireTime;
        float reloadEndTime;
        bool automated;

        void Awake()
        {
            MagAmmo = magSize;
            if (cam == null) cam = GetComponentInChildren<Camera>();
            automated = Core.DevFlags.Automated;
            Fired += () =>
            {
                SquadNoise.ReportLoud(transform.position);
                // 第一次开火即视为潜行结束（SPEC §4.1 步骤 0）
                Core.GameState.Instance?.NotifyDetected("gunfire");
            };
        }

        void Update()
        {
            // 换弹计时不依赖输入设备：没有键鼠（bot / headless）时也要能换完弹
            if (IsReloading && Time.time >= reloadEndTime)
                FinishReload();

            // 自检 / bot 在跑时不读真实键鼠：否则旁边有人用电脑，点一下鼠标就会开火
            if (automated) return;

            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb == null || mouse == null) return;

            if (kb.rKey.wasPressedThisFrame) StartReload();

            IsAiming = mouse.rightButton.isPressed;

            if (mouse.leftButton.isPressed && Time.time >= nextFireTime)
                TryFire();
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

            Vector3 origin = cam != null ? cam.transform.position : transform.position;
            Vector3 dir = cam != null ? cam.transform.forward : transform.forward;
            float spread = baseSpreadDeg * (IsAiming ? adsSpreadMultiplier : 1f);
            dir = Quaternion.Euler(
                Random.Range(-spread, spread),
                Random.Range(-spread, spread),
                0f) * dir;

            Shoot(origin, dir);
        }

        /// <summary>bot / 测试用：直接朝一个点开一枪（无散布，同样触发全部事件）。</summary>
        public void FireAt(Vector3 point)
        {
            if (Time.time < nextFireTime || MagAmmo <= 0 || IsReloading) return;
            Vector3 origin = cam != null ? cam.transform.position : transform.position;
            Shoot(origin, (point - origin).normalized);
        }

        void Shoot(Vector3 origin, Vector3 dir)
        {
            nextFireTime = Time.time + 60f / roundsPerMinute;
            MagAmmo--;

            Vector3 end = origin + dir * range;
            if (Physics.Raycast(origin, dir, out var hit, range, hitMask, QueryTriggerInteraction.Ignore))
            {
                end = hit.point;
                var target = hit.collider.GetComponentInParent<IDamageable>();
                if (target != null && !target.IsDead && !SquadRegistry.IsMember(target as Health)) // 子弹不伤小队成员
                {
                    // 倍率要在结算前取：结算会改变目标状态（未察觉 → 死亡），之后再取就不对了
                    float dealt = damage * MultiplierFor(hit.collider);
                    target.TakeDamage(dealt, hit.point, hit.normal, gameObject);
                    Hit?.Invoke(target, dealt);
                }
                Impact?.Invoke(hit.point, hit.normal, target != null);
            }

            Tracer?.Invoke(muzzle != null ? muzzle.position : origin, end);
            Fired?.Invoke();
        }

        /// <summary>受击方的伤害倍率（暗杀 ×3、打翻 ×1.5）。</summary>
        float MultiplierFor(Collider col)
        {
            var mod = col.GetComponentInParent<IDamageModifier>();
            return mod != null ? Mathf.Max(0f, mod.DamageMultiplierFrom(gameObject)) : 1f;
        }
    }
}
