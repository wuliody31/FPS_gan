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
    ///
    /// 空投送来的强力武器（v0.9.2，CombatConfig.airdrop.weapons）也由这个组件打：每把各占一个槽，互不顶替；
    /// 没有弹匣、不用换弹，打完自动换回步枪。1 = 步枪，2、3… = 各个槽。步枪的弹匣和备弹不受它们影响。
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
        public float Damage => UsingPower ? power.damage : T.rifleDamage;
        public float RoundsPerMinute => UsingPower ? power.roundsPerMinute : T.roundsPerMinute;
        public float ReloadTime => T.reloadTime;

        /// <summary>
        /// 强力武器各占一个槽（槽号 = airdrop.weapons 里的下标），互不顶替：拿到新的一把，旧的那把剩的子弹还在。
        /// HasPower = 身上有任何一把还有子弹；UsingPower = 现在手里拿的就是强力武器。
        /// </summary>
        public bool HasPower
        {
            get
            {
                for (int i = 0; i < powerAmmo.Length; i++) if (powerAmmo[i] > 0) return true;
                return false;
            }
        }
        public bool UsingPower => !LastBulletMode && power != null && powerAmmo[held] > 0;
        /// <summary>"最后一颗子弹"（LastBullet）：别的枪都锁着，手里只有一发，没有散布。</summary>
        public bool LastBulletMode { get; private set; }
        /// <summary>手里那把强力武器剩多少发 / 叫什么（手里是步枪时是 0 和空串）。</summary>
        public int PowerAmmo => UsingPower ? powerAmmo[held] : 0;
        public string PowerTitle => UsingPower ? power.title : "";
        public string PowerId => UsingPower ? power.id : "";
        /// <summary>现在手里是哪个槽：-1 = 步枪。</summary>
        public int HeldSlot => UsingPower ? held : -1;
        public int SlotCount => Drop.weapons != null ? Drop.weapons.Length : 0;
        public int SlotAmmo(int slot) => slot >= 0 && slot < powerAmmo.Length ? powerAmmo[slot] : 0;
        public string SlotTitle(int slot) => slot >= 0 && slot < SlotCount ? Drop.weapons[slot].title : "";
        public float SlotArmorPierce(int slot) => slot >= 0 && slot < SlotCount ? Drop.weapons[slot].armorPierce : 0f;
        /// <summary>现在手里这把枪还能打几发（步枪 = 弹匣里的；强力武器 = 剩下的全部）。</summary>
        public int AmmoInHand => LastBulletMode ? 1 : UsingPower ? powerAmmo[held] : MagAmmo;
        /// <summary>手里这把枪的破甲程度 0–1（步枪是 0）。</summary>
        public float ArmorPierce => UsingPower ? power.armorPierce : 0f;
        /// <summary>手里这把枪的后坐 / 震动相对步枪的倍数、曳光的粗细。</summary>
        public float KickScale => firingLastBullet ? 3f : UsingPower ? power.kick : 1f;
        public float TracerWidth => firingLastBullet ? 0.09f : UsingPower ? power.tracerWidth : 0.02f;
        /// <summary>拿到 / 换上 / 打完强力武器。</summary>
        public System.Action PowerChanged;

        public System.Action Fired;                            // 敌人侦测 / 音效
        public System.Action<Vector3, Vector3> Tracer;         // (起点, 终点)
        public System.Action<IDamageable, float> Hit;          // (目标, 实际伤害)
        public System.Action<Vector3, Vector3, bool> Impact;   // (落点, 法线, 是否打在角色身上)
        public System.Action ReloadStarted;
        public System.Action ReloadFinished;
        public System.Action DryFired;

        PlayerTuning T => config != null ? config.player : PlayerTuning.Default;
        FeelTuning Feel => config != null ? config.feel : FeelTuning.Default;
        AirdropTuning Drop => config != null ? config.airdrop : AirdropTuning.Default;

        int[] powerAmmo = new int[0];   // 每个槽剩多少发，和 airdrop.weapons 一一对应
        int held = -1;                  // 手里是哪个槽；-1 = 步枪
        int lastPowerSlot = -1;         // 上一次拿在手里的强力武器（按 2 回到它）
        /// <summary>手里那把强力武器的数值；手里是步枪（或者那个槽不存在了）时为 null。</summary>
        PowerWeapon power => held >= 0 && held < SlotCount && held < powerAmmo.Length ? Drop.weapons[held] : null;
        readonly System.Collections.Generic.HashSet<IDamageable> pierced = new System.Collections.Generic.HashSet<IDamageable>();
        VisualRig viewRig;
        int viewBody;
        Transform viewBarrel;
        Vector3 viewBarrelScale;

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
        bool triggerHeldOver;   // 最后一颗子弹上膛时扳机还按着：要松开再按才打得出去
        bool firingLastBullet;

        void Awake()
        {
            motor = GetComponent<PlayerMotor>();
            if (cam == null) cam = GetComponentInChildren<Camera>();
            if (cam != null) hipFov = cam.fieldOfView;
            if (viewModel != null)
            {
                viewHipPos = viewModel.localPosition;
                viewRig = VisualRig.Of(viewModel);
                viewBody = viewRig.Index(VisualIds.Body);
                viewBarrel = viewRig.Find(VisualIds.Barrel);
                if (viewBarrel != null) viewBarrelScale = viewBarrel.localScale;
            }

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
            // 1 = 步枪；2、3… = 强力武器的槽（airdrop.weapons 里的顺序）
            if (kb != null && kb.digit1Key.wasPressedThisFrame) SelectSlot(-1);
            if (kb != null && kb.digit2Key.wasPressedThisFrame) SelectSlot(0);
            if (kb != null && kb.digit3Key.wasPressedThisFrame) SelectSlot(1);
            if (kb != null && kb.digit4Key.wasPressedThisFrame) SelectSlot(2);

            if (mouse != null)
            {
                if (!mouse.leftButton.isPressed) { dryFireLatch = false; triggerHeldOver = false; }
                else if (Time.time >= nextFireTime) TryFire();
            }
        }

        float ComputeSpread()
        {
            if (LastBulletMode) return 0f; // 这一枪只看准星压没压在它身上
            float spread = (UsingPower ? power.spreadDeg : T.hipSpreadDeg) + bloom;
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
            pos += ViewInertia(dt, k);
            viewModel.localPosition = pos;
            // 开火：枪口上抬。开镜时幅度小一些，免得准镜框跳出视野
            viewModel.localRotation = Quaternion.Euler(-viewKick * Mathf.Lerp(110f, 40f, k), 0f, 0f);
        }

        Vector3 swayOffset;
        float bobPhase, bobWeight, landDip;
        Quaternion lastCamRotation;
        bool hasLastCamRotation, wasGrounded = true;

        /// <summary>
        /// 枪模的惯性（v0.9.7，试玩反馈"手感可以再优化一些"）：转视角时枪慢半拍跟上、走路时轻轻晃、落地时往下一沉。
        /// 全是表现——只挪枪模，不动相机、准星和弹道；数值在 feel.view*，都设成 0 就是关掉。开镜时只留一成半，瞄具框不会晃出准星。
        /// </summary>
        Vector3 ViewInertia(float dt, float aim)
        {
            if (cam == null || dt <= 0f) return Vector3.zero;
            var F = Feel;

            Quaternion rotation = cam.transform.rotation;
            Vector3 lag = Vector3.zero;
            if (hasLastCamRotation)
            {
                Vector3 turned = (Quaternion.Inverse(lastCamRotation) * rotation).eulerAngles;
                float yawRate = Mathf.DeltaAngle(0f, turned.y) / dt, pitchRate = Mathf.DeltaAngle(0f, turned.x) / dt;
                // 往右转 → 枪落在左边；往上抬 → 枪落在下面。自检和 bot 会瞬间把视角拨过去：有上限，不会甩飞
                lag = Vector3.ClampMagnitude(new Vector3(-yawRate, pitchRate, 0f) * F.viewSwayPerDegPerSec, F.viewSwayMax);
            }
            lastCamRotation = rotation;
            hasLastCamRotation = true;
            swayOffset = Vector3.Lerp(swayOffset, lag, 1f - Mathf.Exp(-F.viewSwaySharpness * dt));

            bool grounded = motor == null || motor.IsGrounded;
            bool walking = motor != null && motor.IsMoving && grounded && !motor.IsDowned;
            bool sprinting = walking && motor.IsSprinting;
            bobWeight = Mathf.MoveTowards(bobWeight, walking ? (sprinting ? F.viewBobSprintScale : 1f) : 0f, dt * 6f);
            if (walking) bobPhase = Mathf.Repeat(bobPhase + dt * (sprinting ? F.viewBobSprintHz : F.viewBobHz) * Mathf.PI, Mathf.PI * 2f);
            // 一步一个半周期：左右摆一个来回 = 两步；每一步脚落地时枪到最低点
            Vector3 bob = new Vector3(Mathf.Cos(bobPhase) * 0.5f, -Mathf.Abs(Mathf.Sin(bobPhase)), 0f) * (F.viewBobAmount * bobWeight);

            if (grounded && !wasGrounded) landDip = F.viewLandDip;
            wasGrounded = grounded;
            landDip *= Mathf.Exp(-9f * dt);

            return (swayOffset + bob + Vector3.down * landDip) * Mathf.Lerp(1f, F.viewInertiaWhenAiming, aim);
        }

        public void StartReload()
        {
            if (LastBulletMode || UsingPower || IsReloading || MagAmmo >= T.magSize || Reserve <= 0) return;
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

        /// <summary>
        /// 拿到一把强力武器（空投）：子弹加进它自己的槽里，然后换上它。别的槽不动——之前那把剩的子弹还在，按键切回去。
        /// </summary>
        public void GivePower(PowerWeapon w)
        {
            if (w == null || w.ammo <= 0) return;
            int slot = -1;
            for (int i = 0; i < SlotCount; i++)
                if (ReferenceEquals(Drop.weapons[i], w) || Drop.weapons[i].id == w.id) { slot = i; break; }
            if (slot < 0) return; // 不在 airdrop.weapons 里的枪没有槽可放
            EnsureSlots();
            powerAmmo[slot] += w.ammo;
            held = -1; // 让下面的 SelectSlot 一定走一遍换枪（外观、开火间隔）
            SelectSlot(slot);
        }

        /// <summary>槽的个数跟着配置走（Play 途中在 Inspector 里增删武器也不会越界）。</summary>
        void EnsureSlots()
        {
            if (powerAmmo.Length == SlotCount) return;
            System.Array.Resize(ref powerAmmo, SlotCount);
            if (held >= SlotCount) held = -1;
            if (lastPowerSlot >= SlotCount) lastPowerSlot = -1;
        }

        /// <summary>
        /// 换枪：slot = -1 是步枪（键 1），0 起是强力武器的槽（键 2、3…）。那个槽没有子弹就换不过去，返回 false。换枪会打断换弹。
        /// </summary>
        public bool SelectSlot(int slot)
        {
            if (LastBulletMode) return false;
            EnsureSlots();
            if (slot >= 0 && SlotAmmo(slot) <= 0) return false;
            if (slot < 0) slot = -1;
            if (held == slot) return true;
            held = slot;
            if (slot >= 0) lastPowerSlot = slot;
            IsReloading = false;
            bloom = 0f;
            nextFireTime = Mathf.Max(nextFireTime, Time.time + Drop.switchTime);
            ApplyViewLook();
            PowerChanged?.Invoke();
            return true;
        }

        /// <summary>false = 换回步枪；true = 换到强力武器（上一次拿的那把，它打完了就换到还有子弹的第一把）。</summary>
        public bool Select(bool wantPower)
        {
            if (!wantPower) return SelectSlot(-1);
            if (SlotAmmo(lastPowerSlot) > 0) return SelectSlot(lastPowerSlot);
            for (int i = 0; i < powerAmmo.Length; i++)
                if (powerAmmo[i] > 0) return SelectSlot(i);
            return false;
        }

        /// <summary>测试用：把手里这把强力武器的子弹直接设成 n 发（0 = 打完了，换回步枪）。</summary>
        public void DebugSetPowerAmmo(int n)
        {
            if (power == null) return;
            powerAmmo[held] = Mathf.Max(0, n);
            if (powerAmmo[held] == 0) BackToRifle();
        }

        /// <summary>测试用：所有强力武器清空，回到步枪。</summary>
        public void DebugClearPower()
        {
            for (int i = 0; i < powerAmmo.Length; i++) powerAmmo[i] = 0;
            BackToRifle();
        }

        void BackToRifle()
        {
            held = -1;
            ApplyViewLook();
            PowerChanged?.Invoke();
        }

        // ---------- 最后一颗子弹（LastBullet）----------

        /// <summary>
        /// LastBullet.Begin 调用：别的枪都锁住，手里只剩一发。
        /// 正按着扳机扫射的话，要松开再按一次才打得出去；另外有 0.6 s 的保险——这一发不能是顺手带出去的。
        /// </summary>
        public void LoadLastBullet()
        {
            if (LastBulletMode) return;
            LastBulletMode = true;
            IsReloading = false;
            bloom = 0f;
            triggerHeldOver = true;
            nextFireTime = Mathf.Max(nextFireTime, Time.time + 0.6f);
            ApplyViewLook();
            PowerChanged?.Invoke();
        }

        /// <summary>这段剧情作废（精英退场）：枪原样还回来，弹匣、备弹、强力武器的子弹都没动过。</summary>
        public void UnloadLastBullet()
        {
            if (!LastBulletMode) return;
            LastBulletMode = false;
            nextFireTime = Mathf.Max(nextFireTime, Time.time + Drop.switchTime);
            ApplyViewLook();
            PowerChanged?.Invoke();
        }

        /// <summary>
        /// 打出那一发。没有散布；小怪、队友、油桶都穿过去、不伤它们，只有场景几何体挡得住。
        /// 弹道碰到那只精英（身上哪里都算）= 打中；先碰到墙 / 地面，或者什么都没碰到 = 打空。结果交给 LastBullet.Resolve。
        /// </summary>
        void ShootLastBullet(Vector3 origin, Vector3 dir)
        {
            var elite = LastBullet.Elite;
            var hits = Physics.RaycastAll(origin, dir, T.range, hitMask, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            Vector3 end = origin + dir * T.range;
            bool hitElite = false;
            LastBullet.StoppedAt = "nothing";
            foreach (var hit in hits)
            {
                if (elite != null && hit.collider.GetComponentInParent<AI.EliteAI>() == elite)
                {
                    hitElite = true;
                    end = hit.point;
                    Impact?.Invoke(hit.point, hit.normal, true);
                    break;
                }
                if (hit.collider.GetComponentInParent<IDamageable>() != null) continue;
                end = hit.point;
                LastBullet.StoppedAt = $"{hit.collider.transform.root.name}/{hit.collider.name} at {hit.distance:F1} m";
                Impact?.Invoke(hit.point, hit.normal, false);
                break;
            }

            ShotsFired++;
            nextFireTime = Time.time + 0.5f;
            if (motor != null) motor.AddRecoil(T.recoilPitch * 3f, Random.Range(-T.recoilYaw, T.recoilYaw) * 3f);
            viewKick = Feel.viewKickMax;
            fovKick = T.fovKick * 2f;

            // 曳光 / 枪声 / 震动读 KickScale 和 TracerWidth：这一发按最重的那一档算
            firingLastBullet = true;
            Tracer?.Invoke(muzzle != null ? muzzle.position : origin, end);
            Fired?.Invoke();
            if (hitElite && elite != null) Hit?.Invoke(elite.Health, elite.Health.currentHP);
            firingLastBullet = false;

            // 打完了，枪解锁（打空的话任务已经失败，解不解锁都一样）
            LastBulletMode = false;
            ApplyViewLook();
            PowerChanged?.Invoke();
            LastBullet.Resolve(hitElite);
        }

        /// <summary>占位外观：拿着强力武器时枪管变粗、枪身发一点对应颜色的微光，看得出手里是哪把。</summary>
        void ApplyViewLook()
        {
            if (viewRig == null) return;
            bool on = UsingPower;
            Color glow = LastBulletMode ? new Color(0.5f, 0.38f, 0.08f) : on ? power.glow : Color.black;
            viewRig.Set(viewBody, glow);
            if (viewBarrel != null)
            {
                float k = on ? Mathf.Max(0.2f, power.barrelThickness) : 1f;
                viewBarrel.localScale = new Vector3(viewBarrelScale.x * k, viewBarrelScale.y * k, viewBarrelScale.z);
            }
        }

        void TryFire()
        {
            if (LastBulletMode)
            {
                if (Suppressed || triggerHeldOver) return;
                ShootLastBullet(cam != null ? cam.transform.position : transform.position, cam != null ? cam.transform.forward : transform.forward);
                return;
            }
            if (IsReloading || Suppressed) return;
            if (!UsingPower && MagAmmo <= 0)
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
            if (LastBulletMode)
            {
                if (Time.time < nextFireTime || Suppressed) return false;
                ShootLastBullet(cam != null ? cam.transform.position : transform.position, (point - (cam != null ? cam.transform.position : transform.position)).normalized);
                return true;
            }
            if (Time.time < nextFireTime || AmmoInHand <= 0 || IsReloading || Suppressed) return false;
            Vector3 origin = cam != null ? cam.transform.position : transform.position;
            Vector3 dir = (point - origin).normalized;
            if (applySpread) dir = Ballistics.Deviate(dir, CurrentSpreadDeg);
            Shoot(origin, dir);
            return true;
        }

        void Shoot(Vector3 origin, Vector3 dir)
        {
            bool heavy = UsingPower;
            float damage = heavy ? power.damage : T.rifleDamage;
            float kick = heavy ? power.kick : 1f;
            nextFireTime = Time.time + 60f / (heavy ? power.roundsPerMinute : T.roundsPerMinute);
            int firedFrom = held;
            if (heavy) powerAmmo[firedFrom]--;
            else MagAmmo--;
            ShotsFired++;

            Vector3 end = origin + dir * T.range;
            if (heavy && power.pierce) end = ShootThrough(origin, dir, damage);
            else if (Physics.Raycast(origin, dir, out var hit, T.range, hitMask, QueryTriggerInteraction.Ignore))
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

            bloom = Mathf.Min(T.bloomMax, bloom + T.bloomPerShot);
            float recoilScale = Mathf.Lerp(1f, T.adsRecoilMultiplier, AimBlend) * kick;
            if (motor != null)
                motor.AddRecoil(T.recoilPitch * recoilScale, Random.Range(-T.recoilYaw, T.recoilYaw) * recoilScale);
            viewKick = Mathf.Min(Feel.viewKickMax, viewKick + Feel.viewKickPerShot * Mathf.Min(kick, 2f));
            fovKick = T.fovKick * Mathf.Min(kick, 2f);

            Tracer?.Invoke(muzzle != null ? muzzle.position : origin, end);
            Fired?.Invoke();

            // 打完了：换回步枪。放在 Tracer / Fired 之后，它们读到的还是这把枪的粗细和震动
            if (heavy && powerAmmo[firedFrom] <= 0) BackToRifle();
        }

        /// <summary>
        /// 贯穿：一条线上的敌人每个吃一次伤害（一个敌人身上有好几个碰撞体的，只算最先打到的那个），打到场景几何体为止。
        /// 穿过小队成员，不伤他们。返回弹道的终点。
        /// </summary>
        Vector3 ShootThrough(Vector3 origin, Vector3 dir, float damage)
        {
            var hits = Physics.RaycastAll(origin, dir, T.range, hitMask, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            Vector3 end = origin + dir * T.range;
            pierced.Clear();
            foreach (var hit in hits)
            {
                var target = hit.collider.GetComponentInParent<IDamageable>();
                if (target == null)
                {
                    end = hit.point;
                    Impact?.Invoke(hit.point, hit.normal, false);
                    break;
                }
                if (SquadRegistry.IsMember(target as Health) || target.IsDead || !pierced.Add(target)) continue;
                float dealt = damage * MultiplierFor(hit.collider);
                target.TakeDamage(dealt, hit.point, hit.normal, gameObject);
                Hit?.Invoke(target, dealt);
                Impact?.Invoke(hit.point, hit.normal, true);
            }
            return end;
        }

        /// <summary>
        /// 受击方的伤害倍率（暗杀 ×3、打翻 ×1.5、护甲 ×0.3、散热口 ×2）。
        /// 手里的枪带破甲时，小于 1 的倍率（护甲）按破甲程度往 1 抬；大于 1 的加成不动。
        /// </summary>
        float MultiplierFor(Collider col)
        {
            var mod = col.GetComponentInParent<IDamageModifier>();
            float m = mod != null ? Mathf.Max(0f, mod.DamageMultiplierFrom(gameObject)) : 1f;
            return m < 1f ? Mathf.Lerp(m, 1f, ArmorPierce) : m;
        }
    }
}
