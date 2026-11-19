using UnityEngine;
using UnityEngine.InputSystem;
using FPSGan.Core;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// 步枪：hitscan + 曳光（SPEC §5.1）。数值来自 CombatConfig.player。
    ///
    /// 左键开火，右键开镜（视野收窄、散布减半、后坐力减小、移动变慢、不能冲刺），R 换弹。
    /// 连射会让散布变大（准星张开），停火后恢复；每发都有后坐力，镜头会自己回正。
    /// </summary>
    public class Weapon : MonoBehaviour
    {
        [Tooltip("数值来源，由 SceneBuilder 赋值；为空时用代码默认值")]
        public CombatConfig config;

        [Header("引用")]
        public Transform muzzle;
        public Camera cam;
        [Tooltip("第一人称枪模的根（可空）。开镜时移到屏幕中央，开火时后坐")]
        public Transform viewModel;
        [Tooltip("开镜时枪模相对相机的位置：让准镜框的中心正好落在屏幕中心")]
        public Vector3 viewAdsPosition = new Vector3(0f, -0.085f, 0.4f);
        public LayerMask hitMask = ~0;

        public int MagAmmo { get; private set; }
        public int Reserve { get; private set; }
        public bool IsReloading { get; private set; }
        /// <summary>举枪到位程度 0–1。</summary>
        public float AimBlend { get; private set; }
        public bool IsAiming => AimBlend > 0.5f;
        public float ReloadProgress => IsReloading ? Mathf.Clamp01(1f - (reloadEndTime - Time.time) / T.reloadTime) : 0f;
        /// <summary>当前这一发的最大散布角（度），准星按它画。</summary>
        public float CurrentSpreadDeg { get; private set; }
        public int ShotsFired { get; private set; }
        /// <summary>为 true 时不能开火、不能开镜、不能换弹（打治疗针、死亡）。</summary>
        public bool Suppressed { get; set; }
        /// <summary>bot / 测试用：等同于按住右键。</summary>
        public bool ExternalAim { get; set; }

        public int MagSize => T.magSize;
        public int ReserveMax => T.reserveAmmo;
        public float Damage => T.rifleDamage;
        public float RoundsPerMinute => T.roundsPerMinute;
        public float ReloadTime => T.reloadTime;

        public System.Action Fired;                            // 敌人侦测 / 音效
        public System.Action<Vector3, Vector3> Tracer;         // (起点, 终点)
        public System.Action<IDamageable, float> Hit;          // (目标, 实际伤害)
        public System.Action<Vector3, Vector3, bool> Impact;   // (落点, 法线, 是否打在角色身上)
        public System.Action ReloadStarted;
        public System.Action ReloadFinished;
        public System.Action DryFired;

        PlayerTuning T => config != null ? config.player : PlayerTuning.Default;
        FeelTuning Feel => config != null ? config.feel : FeelTuning.Default;

        PlayerMotor motor;
        float nextFireTime;
        float reloadEndTime;
        float bloom;
        float hipFov;
        Vector3 viewHipPos;
        float viewKick;
        float fovKick;
        bool automated;
        bool dryFireLatch;

        void Awake()
        {
            motor = GetComponent<PlayerMotor>();
            if (cam == null) cam = GetComponentInChildren<Camera>();
            if (cam != null) hipFov = cam.fieldOfView;
            if (viewModel != null) viewHipPos = viewModel.localPosition;

            MagAmmo = T.magSize;
            Reserve = T.reserveAmmo;
            automated = DevFlags.Automated;

            Fired += () =>
            {
                SquadNoise.ReportLoud(transform.position);
                // 第一次开火即视为潜行结束（SPEC §4.1 步骤 0）
                GameState.Instance?.NotifyDetected("gunfire");
            };
        }

        void Update()
        {
            float dt = Time.deltaTime;

            // 换弹计时不依赖输入设备：没有键鼠（bot / headless）时也要能换完弹
            if (IsReloading && Time.time >= reloadEndTime) FinishReload();

            bloom = Mathf.Max(0f, bloom - T.bloomRecovery * dt);

            // 自检 / bot 在跑时不读真实键鼠：否则旁边有人用电脑，点一下鼠标就会开火
            var kb = automated ? null : Keyboard.current;
            var mouse = automated ? null : Mouse.current;

            bool aimHeld = ExternalAim || (mouse != null && mouse.rightButton.isPressed);
            bool wantAim = aimHeld && !IsReloading && !Suppressed;
            AimBlend = Mathf.MoveTowards(AimBlend, wantAim ? 1f : 0f, dt / Mathf.Max(0.01f, T.adsTime));
            if (motor != null) motor.AimBlend = AimBlend;

            CurrentSpreadDeg = ComputeSpread();
            UpdateView(dt);

            if (kb != null && kb.rKey.wasPressedThisFrame && !Suppressed) StartReload();

            if (mouse != null)
            {
                if (!mouse.leftButton.isPressed) dryFireLatch = false;
                else if (Time.time >= nextFireTime) TryFire();
            }
        }

        float ComputeSpread()
        {
            float spread = T.hipSpreadDeg + bloom;
            spread *= Mathf.Lerp(1f, T.adsSpreadMultiplier, AimBlend);
            if (motor != null)
            {
                if (!motor.IsGrounded) spread *= T.airSpreadMultiplier;
                else if (motor.IsCrouching) spread *= T.crouchSpreadMultiplier;
                else if (motor.IsMoving) spread *= T.moveSpreadMultiplier;
            }
            return spread;
        }

        void UpdateView(float dt)
        {
            float k = Mathf.SmoothStep(0f, 1f, AimBlend);
            fovKick = Mathf.MoveTowards(fovKick, 0f, dt * 14f);
            if (cam != null && hipFov > 1f) cam.fieldOfView = Mathf.Lerp(hipFov, T.adsFov, k) + fovKick;

            if (viewModel == null) return;
            viewKick = Mathf.MoveTowards(viewKick, 0f, dt * 0.45f);
            // 开镜：枪移到屏幕正中，准镜框套住准星
            Vector3 pos = Vector3.Lerp(viewHipPos, viewAdsPosition, k);
            pos.z -= viewKick;
            // 换弹：枪往下沉再抬起来
            if (IsReloading) pos.y -= 0.18f * Mathf.Sin(Mathf.PI * ReloadProgress);
            viewModel.localPosition = pos;
            // 开火：枪口上抬。开镜时幅度小一些，免得准镜框跳出视野
            viewModel.localRotation = Quaternion.Euler(-viewKick * Mathf.Lerp(110f, 40f, k), 0f, 0f);
        }

        public void StartReload()
        {
            if (IsReloading || MagAmmo >= T.magSize || Reserve <= 0) return;
            IsReloading = true;
            reloadEndTime = Time.time + T.reloadTime;
            ReloadStarted?.Invoke();
        }

        void FinishReload()
        {
            IsReloading = false;
            int take = Mathf.Min(T.magSize - MagAmmo, Reserve);
            MagAmmo += take;
            Reserve -= take;
            ReloadFinished?.Invoke();
        }

        public void AddReserveAmmo(int amount) => Reserve += Mathf.Max(0, amount);

        /// <summary>测试用：直接设定弹匣和备弹（Director 的"低弹药"探针）。</summary>
        public void DebugSetAmmo(int mag, int reserve)
        {
            IsReloading = false;
            MagAmmo = Mathf.Clamp(mag, 0, T.magSize);
            Reserve = Mathf.Max(0, reserve);
        }

        /// <summary>补给箱：弹匣和备弹都补满。返回补了多少发。</summary>
        public int RefillAll()
        {
            int before = MagAmmo + Reserve;
            IsReloading = false;
            MagAmmo = T.magSize;
            Reserve = Mathf.Max(Reserve, T.reserveAmmo);
            return MagAmmo + Reserve - before;
        }

        void TryFire()
        {
            if (IsReloading || Suppressed) return;
            if (MagAmmo <= 0)
            {
                if (Reserve > 0) StartReload();
                else if (!dryFireLatch) { dryFireLatch = true; DryFired?.Invoke(); }
                return;
            }

            Vector3 origin = cam != null ? cam.transform.position : transform.position;
            Vector3 dir = cam != null ? cam.transform.forward : transform.forward;
            Shoot(origin, Ballistics.Deviate(dir, CurrentSpreadDeg));
        }

        /// <summary>
        /// bot / 测试用：直接朝一个点开一枪，其余和真实开火完全一样。
        /// applySpread = false：指哪打哪（自检要精确命中）；true：叠加当前散布（腰射 / 开镜 / 连射扩散），bot 用这个。
        /// </summary>
        public bool FireAt(Vector3 point, bool applySpread = false)
        {
            if (Time.time < nextFireTime || MagAmmo <= 0 || IsReloading || Suppressed) return false;
            Vector3 origin = cam != null ? cam.transform.position : transform.position;
            Vector3 dir = (point - origin).normalized;
            if (applySpread) dir = Ballistics.Deviate(dir, CurrentSpreadDeg);
            Shoot(origin, dir);
            return true;
        }

        void Shoot(Vector3 origin, Vector3 dir)
        {
            nextFireTime = Time.time + 60f / T.roundsPerMinute;
            MagAmmo--;
            ShotsFired++;

            Vector3 end = origin + dir * T.range;
            if (Physics.Raycast(origin, dir, out var hit, T.range, hitMask, QueryTriggerInteraction.Ignore))
            {
                end = hit.point;
                var target = hit.collider.GetComponentInParent<IDamageable>();
                if (target != null && !target.IsDead && !SquadRegistry.IsMember(target as Health)) // 子弹不伤小队成员
                {
                    // 倍率要在结算前取：结算会改变目标状态（未察觉 → 死亡），之后再取就不对了
                    float dealt = T.rifleDamage * MultiplierFor(hit.collider);
                    target.TakeDamage(dealt, hit.point, hit.normal, gameObject);
                    Hit?.Invoke(target, dealt);
                }
                Impact?.Invoke(hit.point, hit.normal, target != null);
            }

            bloom = Mathf.Min(T.bloomMax, bloom + T.bloomPerShot);
            float recoilScale = Mathf.Lerp(1f, T.adsRecoilMultiplier, AimBlend);
            if (motor != null)
                motor.AddRecoil(T.recoilPitch * recoilScale, Random.Range(-T.recoilYaw, T.recoilYaw) * recoilScale);
            viewKick = Mathf.Min(Feel.viewKickMax, viewKick + Feel.viewKickPerShot);
            fovKick = T.fovKick;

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
