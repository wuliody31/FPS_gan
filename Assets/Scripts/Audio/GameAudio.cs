using UnityEngine;
using FPSGan.AI;
using FPSGan.Core;
using FPSGan.Director;
using FPSGan.Gameplay;
using FPSGan.Objectives;
using FPSGan.Squad;

namespace FPSGan.Audio
{
    /// <summary>
    /// 占位音效：全部用代码合成（正弦 / 噪声 + 包络），不依赖任何音频资产。正式音效在 M3 替换。
    ///
    /// 目的是让关键信息能"听见"：枪声、狗的前摇低吼与嚎叫、受伤、爆炸、警报、弹反成功、
    /// 低血量心跳、有敌人在追你时的紧张脉冲。
    /// 自检 / bot 运行时，或菜单 FPSGan/Dev/Mute Audio 打开时静音（事件照常走，只是没声音）。
    /// </summary>
    public class GameAudio : MonoBehaviour
    {
        const int Rate = 32000;

        [Range(0f, 1f)] public float masterVolume = 0.5f;

        delegate float Synth(float t, float u); // t = 秒，u = 0–1 的进度

        class Noise
        {
            readonly System.Random rng;
            float low;
            public Noise(int seed) { rng = new System.Random(seed); }
            public float White() => (float)(rng.NextDouble() * 2.0 - 1.0);
            /// <summary>一阶低通后的噪声；a 越小越闷。</summary>
            public float Low(float a) { low += a * (White() - low); return low; }
        }

        AudioSource[] flat;      // 2D 一次性音效
        AudioSource[] spatial;   // 3D 一次性音效
        int flatIndex, spatialIndex;
        AudioSource ambience, hum, heartbeat, tension, droneHum;

        AudioClip shot, mateShot, dryClick, reloadOut, reloadIn, growl, howl, hurt, explosion, alarm, waveArrive,
            parry, parryCue, emp, droneWarn, droneShot, eliteHorn, mortarThump, mortarWhistle, execute, relayDone, interrupted, sting, stimHiss, supply, slam, hitTick, killThock, lose;

        GameObject player;
        Weapon weapon;
        Health hp;
        MeleeSlam melee;
        StimPack stim;
        Flashlight flashlight;
        bool muted;

        void Awake()
        {
            muted = DevFlags.Automated || DevFlags.MuteAudio;
            AudioListener.volume = muted ? 0f : masterVolume;

            BuildClips();

            flat = new AudioSource[4];
            for (int i = 0; i < flat.Length; i++) flat[i] = NewSource($"Flat{i}", 0f);
            spatial = new AudioSource[8];
            for (int i = 0; i < spatial.Length; i++) spatial[i] = NewSource($"Spatial{i}", 1f);

            ambience = NewLoop("Ambience", MakeAmbience(), 0.25f);
            hum = NewLoop("RelayHum", Make("hum", 1f, (t, u) =>
                (0.5f * Sin(180f, t) + 0.3f * Sin(270f, t)) * (0.75f + 0.25f * Sin(8f, t)), true), 0f);
            heartbeat = NewLoop("Heartbeat", Make("heartbeat", 0.9f, (t, u) =>
                Thump(t, 0f) + 0.7f * Thump(t, 0.28f), true), 0f);
            droneHum = NewLoop("DroneHum", Make("droneHum", 1f, (t, u) =>
                (0.5f * Saw(110f, t) + 0.35f * Sin(220f, t) + 0.15f * Sin(331f, t)) * (0.8f + 0.2f * Sin(13f, t)), true), 0f);
            tension = NewLoop("Tension", Make("tension", 2f, (t, u) =>
            {
                float beat = t % 0.5f;
                return Sin(58f, t) * Mathf.Exp(-beat * 9f) * 0.9f + Sin(116f, t) * Mathf.Exp(-beat * 14f) * 0.25f;
            }, true), 0f);
        }

        void OnEnable()
        {
            DogAI.StateChanged += OnDogState;
            DogAI.Howled += OnHowl;
            DogAI.ParryWindowOpened += OnParryWindow;
            DroneAI.StateChanged += OnDroneState;
            DroneAI.Fired += OnDroneFired;
            DroneAI.Crashed += OnDroneCrash;
            GunnerAI.StateChanged += OnGunnerState;
            GunnerAI.Fired += OnGunnerFired;
            EliteAI.Woke += OnEliteWoke;
            EliteAI.Enraged += OnEliteWoke;
            EliteAI.MortarFired += OnMortarFired;
            EliteAI.ChargeStarted += OnEliteCharge;
            EliteAI.ChargeEnded += OnEliteChargeEnd;
            EliteAI.CannonStarted += OnEliteCannonAim;
            EliteAI.CannonFired += OnEliteCannonShot;
            EliteAI.Stomped += OnEliteStomp;
            MortarShell.Exploded += OnMortarExploded;
            LootCrate.Taken += OnLoot;
            SquadMate.Fired += OnMateFired;
            SquadOrders.Changed += OnSquadOrder;
            Downable.WentDown += OnWentDown;
            ExfilController.PulseWarned += OnPulseWarned;
            ExfilController.StageChanged += OnExfilStage;
            Downable.GotUp += OnGotUp;
            ExplosiveBarrel.Detonated += OnExplosion;
            AIDirector.TellStarted += OnTell;
            AIDirector.WaveSpawned += OnWave;
            RelayObjective.Completed += OnRelayDone;
            RelayObjective.Interrupted += OnInterrupted;
            SupplyCrate.Opened += OnSupply;
            AirDrop.Called += OnAirdropCalled;
            AirDrop.Landed += OnAirdropLanded;
            AirDrop.Taken += OnAirdropTaken;
            LastBullet.Started += OnLastBulletStarted;
            LastBullet.Resolved += OnLastBulletResolved;
            GrenadeThrower.Detonated += OnEmp;
            BlinkThrower.Blinked += OnBlinked;
            BlinkThrower.Fizzled += OnBlinkFizzled;
            EmpPickup.Taken += OnEmpPickup;
        }

        void OnDisable()
        {
            DogAI.StateChanged -= OnDogState;
            DogAI.Howled -= OnHowl;
            DogAI.ParryWindowOpened -= OnParryWindow;
            DroneAI.StateChanged -= OnDroneState;
            DroneAI.Fired -= OnDroneFired;
            DroneAI.Crashed -= OnDroneCrash;
            GunnerAI.StateChanged -= OnGunnerState;
            GunnerAI.Fired -= OnGunnerFired;
            EliteAI.Woke -= OnEliteWoke;
            EliteAI.Enraged -= OnEliteWoke;
            EliteAI.MortarFired -= OnMortarFired;
            EliteAI.ChargeStarted -= OnEliteCharge;
            EliteAI.ChargeEnded -= OnEliteChargeEnd;
            EliteAI.CannonStarted -= OnEliteCannonAim;
            EliteAI.CannonFired -= OnEliteCannonShot;
            EliteAI.Stomped -= OnEliteStomp;
            MortarShell.Exploded -= OnMortarExploded;
            LootCrate.Taken -= OnLoot;
            SquadMate.Fired -= OnMateFired;
            SquadOrders.Changed -= OnSquadOrder;
            Downable.WentDown -= OnWentDown;
            ExfilController.PulseWarned -= OnPulseWarned;
            ExfilController.StageChanged -= OnExfilStage;
            Downable.GotUp -= OnGotUp;
            ExplosiveBarrel.Detonated -= OnExplosion;
            AIDirector.TellStarted -= OnTell;
            AIDirector.WaveSpawned -= OnWave;
            RelayObjective.Completed -= OnRelayDone;
            RelayObjective.Interrupted -= OnInterrupted;
            SupplyCrate.Opened -= OnSupply;
            AirDrop.Called -= OnAirdropCalled;
            AirDrop.Landed -= OnAirdropLanded;
            AirDrop.Taken -= OnAirdropTaken;
            LastBullet.Started -= OnLastBulletStarted;
            LastBullet.Resolved -= OnLastBulletResolved;
            GrenadeThrower.Detonated -= OnEmp;
            BlinkThrower.Blinked -= OnBlinked;
            BlinkThrower.Fizzled -= OnBlinkFizzled;
            EmpPickup.Taken -= OnEmpPickup;
            if (GameState.Instance != null) GameState.Instance.PhaseChanged -= OnPhase;
            UnbindPlayer();
        }

        void Start()
        {
            if (GameState.Instance != null) GameState.Instance.PhaseChanged += OnPhase;
        }

        void Update()
        {
            if (player == null) BindPlayer();
            float dt = Time.deltaTime;

            // 低血量心跳：35% 以下出现，越低越响越快
            float low = hp != null && !hp.IsDead ? Mathf.InverseLerp(0.35f, 0.08f, hp.Normalized) : 0f;
            heartbeat.volume = Mathf.MoveTowards(heartbeat.volume, hp != null && hp.Normalized <= 0.35f && !hp.IsDead ? 0.35f + 0.5f * low : 0f, dt * 2f);
            heartbeat.pitch = 1f + 0.35f * low;

            // relay 读条的嗡鸣：进度越高音调越高
            float humTarget = 0f, humPitch = 1f;
            foreach (var r in RelayObjective.All)
            {
                if (r == null || !r.IsInteracting) continue;
                humTarget = 0.3f;
                humPitch = 0.8f + 0.7f * r.Progress;
            }
            hum.volume = Mathf.MoveTowards(hum.volume, humTarget, dt * 3f);
            hum.pitch = humPitch;

            // 紧张脉冲：有几只狗在追你
            int hunting = EnemyRegistry.AwareCount();
            bool over = GameState.Instance != null && GameState.Instance.IsOver;
            tension.volume = Mathf.MoveTowards(tension.volume, over ? 0f : Mathf.Min(0.55f, hunting * 0.14f), dt * 0.8f);
            tension.pitch = 1f + Mathf.Min(0.25f, hunting * 0.04f);

            // 无人机嗡鸣：越近越响；它发现你之后音调变高
            float nearestDrone = float.MaxValue;
            bool droneHunting = false;
            if (player != null)
                foreach (var d in DroneAI.All)
                {
                    if (d == null) continue;
                    float dist = Vector3.Distance(d.transform.position, player.transform.position);
                    if (dist < nearestDrone) { nearestDrone = dist; droneHunting = !d.IsUnaware; }
                }
            float droneVolume = nearestDrone < 45f ? Mathf.Lerp(0.04f, 0.3f, Mathf.InverseLerp(45f, 8f, nearestDrone)) : 0f;
            droneHum.volume = Mathf.MoveTowards(droneHum.volume, over ? 0f : droneVolume, dt * 0.6f);
            droneHum.pitch = Mathf.MoveTowards(droneHum.pitch, droneHunting ? 1.3f : 1f, dt);

            // 预兆：环境音骤然静默
            var ad = AIDirector.Instance;
            bool tell = ad != null && ad.TellRemaining > 0f;
            ambience.volume = Mathf.MoveTowards(ambience.volume, tell ? 0f : 0.25f, dt * (tell ? 2f : 0.3f));
        }

        // ---------- 绑定玩家 ----------

        void BindPlayer()
        {
            player = GameObject.FindGameObjectWithTag("Player");
            if (player == null) return;
            weapon = player.GetComponent<Weapon>();
            hp = player.GetComponent<Health>();
            melee = player.GetComponent<MeleeSlam>();
            stim = player.GetComponent<StimPack>();

            if (weapon != null)
            {
                weapon.Fired += OnFired;
                weapon.ReloadStarted += OnReloadStart;
                weapon.ReloadFinished += OnReloadEnd;
                weapon.DryFired += OnDry;
                weapon.Hit += OnHit;
            }
            if (hp != null) hp.Damaged += OnHurt;
            if (melee != null)
            {
                melee.Slammed += OnSlam;
                melee.PerfectSlammed += OnParry;
                melee.Executed += OnExecute;
            }
            if (stim != null) stim.Started += OnStim;
            flashlight = player.GetComponent<Flashlight>();
            if (flashlight != null) flashlight.Toggled += OnFlashlight;
        }

        void UnbindPlayer()
        {
            if (weapon != null)
            {
                weapon.Fired -= OnFired;
                weapon.ReloadStarted -= OnReloadStart;
                weapon.ReloadFinished -= OnReloadEnd;
                weapon.DryFired -= OnDry;
                weapon.Hit -= OnHit;
            }
            if (hp != null) hp.Damaged -= OnHurt;
            if (melee != null)
            {
                melee.Slammed -= OnSlam;
                melee.PerfectSlammed -= OnParry;
                melee.Executed -= OnExecute;
            }
            if (stim != null) stim.Started -= OnStim;
            if (flashlight != null) flashlight.Toggled -= OnFlashlight;
            player = null;
        }

        // ---------- 事件 → 声音 ----------

        // 强力武器：后坐越大的枪声音越响、越沉（磁轨炮是步枪的 3 倍后坐）
        void OnFired()
        {
            float kick = weapon != null ? Mathf.Max(0.6f, weapon.KickScale) : 1f;
            Play(shot, Mathf.Min(1f, 0.55f * Mathf.Sqrt(kick)), Random.Range(0.96f, 1.04f) / Mathf.Sqrt(kick));
        }
        void OnReloadStart() => Play(reloadOut, 0.5f);
        void OnReloadEnd() => Play(reloadIn, 0.5f);
        void OnDry() => Play(dryClick, 0.5f);
        void OnHit(IDamageable target, float dmg) => Play(target.IsDead ? killThock : hitTick, target.IsDead ? 0.55f : 0.3f);
        void OnHurt(float dmg, float remaining) => Play(hurt, 0.8f);
        void OnSlam(int hits) => Play(slam, hits > 0 ? 0.7f : 0.4f, hits > 0 ? 0.85f : 1.15f);
        void OnParry() => Play(parry, 0.8f);
        void OnExecute() => Play(execute, 0.8f);
        void OnStim() => Play(stimHiss, 0.5f);
        // 支援位是半自动：同一个枪声压低一点，听得出是另一个人在打
        void OnMateFired(SquadMate m) => PlayAt(mateShot, m.transform.position, 0.45f,
            m.role == SquadMate.MateRole.Support ? Random.Range(0.68f, 0.74f) : Random.Range(0.85f, 0.95f), 6f, 70f);
        // 指令确认：一声短促的提示音；回到跟随（含自动回退）低一点
        // 有人倒地：一声压低的"任务失败"提示音（玩家自己倒地更响）；被扶起来：补给箱那一声
        void OnWentDown(Downable d) => Play(lose, d.IsPlayer ? 0.6f : 0.35f, 1.5f);
        void OnGotUp(Downable d) => Play(supply, 0.5f, 1.15f);
        // 撤离防守：每一波的预警是一声警报（落地的那一声走 Director 的 WaveSpawned）；船落地、登船成功各一声
        void OnPulseWarned(ExfilController.Entrance entrance, float seconds) => Play(alarm, 0.5f, 1.1f);
        void OnExfilStage(ExfilController.Stage stage)
        {
            if (stage == ExfilController.Stage.Boarding) Play(relayDone, 0.8f, 0.8f);
            else if (stage == ExfilController.Stage.Done && GameState.Instance != null && GameState.Instance.CurrentPhase == GameState.Phase.Won)
                Play(relayDone, 0.9f, 1.25f);
        }
        void OnSquadOrder(SquadOrder order) => Play(parryCue, 0.35f, order == SquadOrder.Follow ? 0.7f : 0.95f);
        void OnExplosion(Vector3 at) => PlayAt(explosion, at, 1f, Random.Range(0.9f, 1.05f), 10f, 120f);
        void OnHowl(DogAI d) => PlayAt(howl, d.transform.position, 0.8f, Random.Range(0.9f, 1.1f), 8f, 80f);
        void OnFlashlight(bool on) => Play(dryClick, 0.45f, on ? 1.5f : 1.15f);

        static bool Ambush => AIDirector.Instance != null && AIDirector.Instance.CardIsAmbush;
        // 暗伏不拉警报、落地也没有号角：预兆只有环境音的静默和一声压低的低吼
        void OnTell(RelayObjective r, float seconds)
        {
            if (Ambush) Play(growl, 0.5f, 0.6f);
            else Play(alarm, 0.6f);
        }
        void OnWave(RelayObjective r, int count) { if (count > 0 && !Ambush) Play(waveArrive, 0.7f); }
        void OnRelayDone(RelayObjective r) => Play(relayDone, 0.7f);
        void OnInterrupted(RelayObjective r) => Play(interrupted, 0.6f);
        void OnSupply(SupplyCrate c) => Play(supply, 0.6f);
        // 空投：呼叫时一声高的提示音，落地一声闷响，拿到时和补给箱一个音色、低一些
        void OnAirdropCalled(AirDrop d) => Play(supply, 0.45f, 1.6f);
        void OnAirdropLanded(AirDrop d) => PlayAt(explosion, d.GroundPoint, 0.5f, 0.55f, 10f, 90f);
        void OnAirdropTaken(AirDrop d) => Play(supply, 0.8f, 0.7f);
        void OnEmpPickup(EmpPickup p) => Play(supply, 0.6f, 1.3f);
        // 手雷：电弧声上面叠一声闷一点的爆炸——它现在带范围伤害
        void OnEmp(Vector3 at, float radius, int affected)
        {
            PlayAt(emp, at, 1f, 1f, 10f, 90f);
            PlayAt(explosion, at, 0.45f, 1.5f, 10f, 90f);
        }
        // 瞬移：把电弧声拉高、变短成一声"嗖"；落点站不了人是一声空响
        void OnBlinked(Vector3 from, Vector3 to) => Play(emp, 0.5f, 2.2f);
        void OnBlinkFizzled(Vector3 at) => Play(dryClick, 0.6f, 0.7f);

        void OnDroneState(DroneAI d, DroneAI.DroneState state)
        {
            if (state == DroneAI.DroneState.Warn) PlayAt(droneWarn, d.transform.position, 1f, 1f, 12f, 80f);
        }

        void OnDroneFired(DroneAI d) => PlayAt(droneShot, d.transform.position, 0.6f, Random.Range(0.95f, 1.05f), 8f, 70f);
        void OnDroneCrash(Vector3 at) => PlayAt(explosion, at, 0.6f, 1.5f, 8f, 80f);

        // 枪兵：瞄准时一声低一些的提示音（和无人机的区分开），点射声比无人机的沉
        void OnGunnerState(GunnerAI g, GunnerAI.GunnerState state)
        {
            if (state == GunnerAI.GunnerState.Aim) PlayAt(droneWarn, g.transform.position, 0.6f, 0.6f, 10f, 70f);
        }

        void OnGunnerFired(GunnerAI g) => PlayAt(droneShot, g.transform.position, 0.7f, Random.Range(0.6f, 0.68f), 8f, 80f);

        // 精英：启动 / 狂暴时一声低沉的号角；开炮是一声闷响 + 下落的哨音（盖住 1.5 s 的预警），落地是爆炸
        void OnEliteWoke(EliteAI e) => Play(eliteHorn, 0.8f, e.IsEnraged ? 1.25f : 1f);

        // 最后一颗子弹：开始时一声压低的"警觉"，提醒气氛变了；打中是切断 relay 的那声"完成"压低一档
        void OnLastBulletStarted(EliteAI e) => Play(sting, 0.9f, 0.6f);
        void OnLastBulletResolved(bool hit)
        {
            if (hit) Play(relayDone, 0.9f, 0.8f);
        }
        void OnMortarFired(EliteAI e)
        {
            PlayAt(mortarThump, e.transform.position, 1f, 1f, 15f, 120f);
            Play(mortarWhistle, 0.45f);
        }
        void OnMortarExploded(Vector3 at, int victims) => PlayAt(explosion, at, 1f, 0.8f, 10f, 120f);
        void OnLoot(LootCrate c) => Play(supply, 0.7f, 0.8f);

        // 精英的新招式（v0.7）：蓄力是一声升调的号角（盖住 1.1 s 的蓄力）；撞墙是一声闷爆；机炮瞄准借用无人机的预警音压低，开火比枪兵更沉；震地是出膛的闷响
        void OnEliteCharge(EliteAI e) => PlayAt(eliteHorn, e.transform.position, 1f, 1.7f, 15f, 120f);
        void OnEliteChargeEnd(EliteAI e, bool crashed)
        {
            if (crashed) PlayAt(explosion, e.transform.position, 0.9f, 1.3f, 10f, 120f);
        }
        void OnEliteCannonAim(EliteAI e) => PlayAt(droneWarn, e.transform.position, 0.9f, 0.45f, 15f, 120f);
        void OnEliteCannonShot(EliteAI e) => PlayAt(droneShot, e.transform.position, 0.9f, Random.Range(0.42f, 0.48f), 12f, 120f);
        void OnEliteStomp(EliteAI e) => PlayAt(mortarThump, e.transform.position, 1f, 0.7f, 15f, 120f);

        /// <summary>弹反窗口打开：一声短促的高音。只在这只狗是冲着玩家来的时候响，免得误导。</summary>
        void OnParryWindow(DogAI dog)
        {
            if (hp != null && dog.Target == hp) Play(parryCue, 0.75f);
        }

        void OnDogState(DogAI dog, DogAI.DogState state)
        {
            if (state == DogAI.DogState.Windup)
                PlayAt(growl, dog.transform.position, 0.9f, Random.Range(0.92f, 1.08f), 3f, 30f);
        }

        void OnPhase(GameState.Phase phase)
        {
            var gs = GameState.Instance;
            if (phase == GameState.Phase.Relay && gs != null && gs.StealthBrokenTime >= 0f) Play(sting, 0.7f);
            if (phase == GameState.Phase.Lost) Play(lose, 0.8f);
        }

        // ---------- 播放 ----------

        void Play(AudioClip clip, float volume, float pitch = 1f)
        {
            if (clip == null) return;
            var src = flat[flatIndex];
            flatIndex = (flatIndex + 1) % flat.Length;
            src.pitch = pitch;
            src.PlayOneShot(clip, volume);
        }

        void PlayAt(AudioClip clip, Vector3 position, float volume, float pitch, float minDistance, float maxDistance)
        {
            if (clip == null) return;
            var src = spatial[spatialIndex];
            spatialIndex = (spatialIndex + 1) % spatial.Length;
            src.transform.position = position;
            src.pitch = pitch;
            src.minDistance = minDistance;
            src.maxDistance = maxDistance;
            src.PlayOneShot(clip, volume);
        }

        AudioSource NewSource(string name, float spatialBlend)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = spatialBlend;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.dopplerLevel = 0f;
            return src;
        }

        AudioSource NewLoop(string name, AudioClip clip, float volume)
        {
            var src = NewSource(name, 0f);
            src.clip = clip;
            src.loop = true;
            src.volume = volume;
            src.Play();
            return src;
        }

        // ---------- 合成 ----------

        static float Sin(float hz, float t) => Mathf.Sin(2f * Mathf.PI * hz * t);
        static float Saw(float hz, float t) => 2f * (hz * t - Mathf.Floor(hz * t + 0.5f));

        /// <summary>从 at 秒开始的一下低沉的"咚"。</summary>
        static float Thump(float t, float at)
        {
            float x = t - at;
            return x < 0f ? 0f : Sin(52f, x) * Mathf.Exp(-x * 22f);
        }

        static AudioClip Make(string name, float seconds, Synth f, bool loop = false)
        {
            int n = Mathf.Max(8, Mathf.RoundToInt(seconds * Rate));
            var data = new float[n];
            float peak = 0.0001f;
            for (int i = 0; i < n; i++)
            {
                data[i] = f(i / (float)Rate, i / (float)n);
                peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            }

            // 归一化到 0.9；一次性音效两端各加 3 ms 淡入淡出，避免爆音
            float gain = 0.9f / peak;
            int fade = loop ? 0 : Mathf.Min(n / 2, Rate * 3 / 1000);
            for (int i = 0; i < n; i++)
            {
                float edge = 1f;
                if (i < fade) edge = i / (float)fade;
                else if (i >= n - fade) edge = (n - 1 - i) / (float)fade;
                data[i] *= gain * edge;
            }

            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>环境底噪：低频嗡鸣（频率都取整周期，首尾天然相接）+ 一层首尾交叉淡化过的风噪。</summary>
        static AudioClip MakeAmbience()
        {
            const float seconds = 4f;
            int n = Mathf.RoundToInt(seconds * Rate);
            int xf = Rate / 2;
            var noise = new Noise(7);
            var wind = new float[n + xf];
            for (int i = 0; i < wind.Length; i++) wind[i] = noise.Low(0.015f) * 9f;
            for (int i = 0; i < xf; i++)
            {
                float k = i / (float)xf;
                wind[i] = wind[i] * k + wind[n + i] * (1f - k);
            }

            return Make("ambience", seconds, (t, u) =>
            {
                int i = Mathf.Min(n - 1, Mathf.RoundToInt(t * Rate));
                float drone = 0.35f * Sin(55f, t) + 0.2f * Sin(82.5f, t) + 0.08f * Sin(164.75f, t);
                return drone * (0.8f + 0.2f * Sin(0.25f, t)) + wind[i] * (0.7f + 0.3f * Sin(0.5f, t));
            }, true);
        }

        void BuildClips()
        {
            var n1 = new Noise(1);
            shot = Make("shot", 0.2f, (t, u) =>
                n1.Low(0.55f) * Mathf.Exp(-t * 34f) + 0.8f * Sin(105f * (1f - t * 1.8f), t) * Mathf.Exp(-t * 20f));

            var n2 = new Noise(2);
            mateShot = Make("mateShot", 0.22f, (t, u) =>
                n2.Low(0.3f) * Mathf.Exp(-t * 28f) + 0.6f * Sin(90f, t) * Mathf.Exp(-t * 18f));

            var n3 = new Noise(3);
            dryClick = Make("dry", 0.035f, (t, u) => n3.White() * Mathf.Exp(-t * 160f));

            var n4 = new Noise(4);
            reloadOut = Make("reloadOut", 0.3f, (t, u) =>
                n4.Low(0.7f) * (Mathf.Exp(-t * 90f) + 0.7f * Mathf.Exp(-Mathf.Abs(t - 0.22f) * 90f)));
            var n5 = new Noise(5);
            reloadIn = Make("reloadIn", 0.25f, (t, u) =>
                n5.Low(0.8f) * (Mathf.Exp(-t * 80f) + Mathf.Exp(-Mathf.Abs(t - 0.14f) * 70f)) + 0.3f * Sin(900f, t) * Mathf.Exp(-Mathf.Abs(t - 0.14f) * 60f));

            // 狗的前摇：音调往上爬的低吼，约 0.4 s，正好盖住前摇的前半段；低吼一停、"叮"一响，就是弹反窗口
            growl = Make("growl", 0.42f, (t, u) =>
                Saw(Mathf.Lerp(85f, 230f, u * u), t) * (0.35f + 0.65f * u) * (0.75f + 0.25f * Sin(32f, t)));

            howl = Make("howl", 0.75f, (t, u) =>
                Sin(430f + 360f * Mathf.Sin(Mathf.PI * u) + 14f * Sin(7f, t), t) * Mathf.Sin(Mathf.PI * u) * 0.9f
                + 0.25f * Sin(860f + 720f * Mathf.Sin(Mathf.PI * u), t) * Mathf.Sin(Mathf.PI * u));

            var n6 = new Noise(6);
            hurt = Make("hurt", 0.22f, (t, u) =>
                Sin(72f, t) * Mathf.Exp(-t * 16f) + 0.5f * n6.Low(0.4f) * Mathf.Exp(-t * 36f));

            var n7 = new Noise(8);
            explosion = Make("explosion", 1.1f, (t, u) =>
                n7.Low(0.12f) * 3f * Mathf.Exp(-t * 4.2f) + 0.9f * Sin(44f, t) * Mathf.Exp(-t * 5.5f));

            // 警报：两个音高交替，覆盖整个 3 s 预兆
            alarm = Make("alarm", 3f, (t, u) =>
            {
                float hz = (int)(t / 0.25f) % 2 == 0 ? 660f : 495f;
                float tone = Sin(hz, t) * 0.6f + Sin(hz * 2f, t) * 0.2f;
                return tone * Mathf.Min(1f, t * 6f) * (1f - u * 0.3f) + 0.5f * Sin(55f, t) * u;
            });

            waveArrive = Make("waveArrive", 0.7f, (t, u) =>
                (Saw(82f, t) * 0.6f + Saw(123f, t) * 0.4f) * Mathf.Exp(-t * 4.5f));

            parry = Make("parry", 0.4f, (t, u) =>
                (Sin(1320f, t) + 0.7f * Sin(1987f, t) + 0.5f * Sin(2640f, t) + 0.3f * Sin(3310f, t)) * Mathf.Exp(-t * 13f));

            // EMP：一声下滑的电弧 + 噼啪
            var nE = new Noise(21);
            emp = Make("emp", 0.7f, (t, u) =>
                Saw(1400f * Mathf.Exp(-t * 5f) + 90f, t) * Mathf.Exp(-t * 4f) * 0.7f + nE.White() * Mathf.Exp(-t * 9f) * 0.5f);

            // 无人机俯冲预警：三声急促的高音，盖住 0.6 s 的红光预警
            droneWarn = Make("droneWarn", 0.55f, (t, u) => t % 0.18f < 0.1f ? Sin(1480f, t) + 0.4f * Sin(2220f, t) : 0f);
            var nD = new Noise(22);
            droneShot = Make("droneShot", 0.1f, (t, u) =>
                Saw(900f * Mathf.Exp(-t * 20f) + 220f, t) * Mathf.Exp(-t * 35f) + 0.4f * nD.White() * Mathf.Exp(-t * 70f));

            eliteHorn = Make("eliteHorn", 1.2f, (t, u) =>
                (Saw(55f, t) * 0.6f + Saw(82.5f, t) * 0.3f + Sin(110f, t) * 0.3f) * Mathf.Sin(Mathf.PI * u) * (0.8f + 0.2f * Sin(6f, t)));
            var nM = new Noise(23);
            mortarThump = Make("mortarThump", 0.5f, (t, u) =>
                Sin(70f * Mathf.Exp(-t * 6f) + 30f, t) * Mathf.Exp(-t * 7f) + 0.5f * nM.Low(0.2f) * Mathf.Exp(-t * 18f));
            // 哨音从高往低滑 1.5 s：听着音调就知道还有多久落地
            mortarWhistle = Make("mortarWhistle", 1.5f, (t, u) =>
                Sin(Mathf.Lerp(2100f, 700f, u * u), t) * (0.2f + 0.8f * u) * (0.85f + 0.15f * Sin(18f, t)));

            parryCue = Make("parryCue", 0.09f, (t, u) => (Sin(1760f, t) + 0.5f * Sin(2640f, t)) * Mathf.Exp(-t * 30f));

            var n8 = new Noise(9);
            execute = Make("execute", 0.3f, (t, u) =>
                n8.Low(0.25f) * 2f * Mathf.Exp(-t * 18f) + Sin(58f, t) * Mathf.Exp(-t * 12f));

            relayDone = Make("relayDone", 0.9f, (t, u) =>
                Sin(880f * Mathf.Exp(-t * 2.2f), t) * Mathf.Exp(-t * 3.5f) + 0.4f * Sin(60f, t) * Mathf.Exp(-t * 5f));

            interrupted = Make("interrupted", 0.25f, (t, u) => Saw(160f, t) * Mathf.Exp(-t * 14f));

            var n9 = new Noise(10);
            sting = Make("sting", 0.7f, (t, u) =>
                (Sin(311f, t) + Sin(329f, t) + 0.8f * Sin(466f, t)) * Mathf.Exp(-t * 4.5f) + n9.Low(0.5f) * Mathf.Exp(-t * 40f));

            var n10 = new Noise(11);
            stimHiss = Make("stim", 0.35f, (t, u) => (n10.White() - n10.Low(0.2f)) * Mathf.Sin(Mathf.PI * u));

            supply = Make("supply", 0.36f, (t, u) => Sin(t < 0.16f ? 660f : 880f, t) * Mathf.Exp(-(t % 0.16f) * 12f));

            var n11 = new Noise(12);
            slam = Make("slam", 0.2f, (t, u) => n11.Low(0.1f + 0.5f * u) * Mathf.Sin(Mathf.PI * u));

            hitTick = Make("hitTick", 0.045f, (t, u) => Sin(1900f, t) * Mathf.Exp(-t * 90f));
            killThock = Make("killThock", 0.13f, (t, u) => Sin(520f * Mathf.Exp(-t * 9f), t) * Mathf.Exp(-t * 26f));

            lose = Make("lose", 1.6f, (t, u) =>
                (Sin(110f * (1f - 0.3f * u), t) + 0.6f * Sin(165f * (1f - 0.3f * u), t)) * (1f - u));
        }

#if UNITY_EDITOR
        [UnityEditor.MenuItem("FPSGan/Dev/Mute Audio")]
        static void ToggleMute()
        {
            DevFlags.MuteAudio = !DevFlags.MuteAudio;
            Debug.Log("[AUDIO] muted = " + DevFlags.MuteAudio);
        }
#endif
    }
}
