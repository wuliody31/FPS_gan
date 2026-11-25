using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.AI;
using FPSGan.AI;
using FPSGan.Core;
using FPSGan.Gameplay;
using FPSGan.Objectives;
using FPSGan.Squad;

namespace FPSGan
{
    /// <summary>
    /// 玩法反馈闭环：自动试玩 + 帧率监控 + 关卡日志。
    ///
    /// 用法：菜单 FPSGan/Autoplay/Toggle Enabled 开启后进 Play，bot 自动推进，
    /// 把"走到哪了 / 帧率 / 卡点 / 弹药与掉血"写进 &lt;项目&gt;/Autoplay/run_*.log。
    ///
    /// bot 只覆盖主路径（SPEC §13）：走向下一个可切的 relay → 看得见的已察觉敌人先打 → 到位后按住交互；
    /// 弹药少了去开补给箱，血少了打治疗针。它用的是和玩家相同的移动、开火、读条、猛击逻辑。
    ///
    /// bot 的水平是"一个不太熟练的人"：有反应时间、瞄准误差和跟枪延迟，被贴近时会后退，
    /// 有一定概率弹反；但它不会潜行、不会变向躲扑咬、不会利用掩体。
    /// 所以它的战绩只能说明"主路径走得通"和"大致有多凶险"，不等于真人难度。
    ///
    /// 日志行：[FPS] 每 5 s；[PHASE] 阶段切换；[CHECKPOINT] 每切一个 relay；[DIRECTOR] Director 的采样 / 状态切换 / 发卡 / 补散兵；
    /// [ELITE] 精英；[AMMO] / [SQUAD] / [BOT] 统计；[RESULT] 结束原因（ALL_RELAYS_CUT / LOSE / TIMEOUT / STUCK）。
    /// </summary>
    public class AutoPlayBot : MonoBehaviour
    {
        /// <summary>开关存 EditorPrefs：静态字段进 Play Mode 会被域重载重置，EditorPrefs 不会。</summary>
        public static bool Enabled
        {
            get => DevFlags.AutoPlay;
            set => DevFlags.AutoPlay = value;
        }

        public static AutoPlayBot Instance { get; private set; }

        public float fpsLogInterval = 5f;

        [Header("bot 水平")]
        [Tooltip("多近才开火。真人不会在 30 m 外点射奔跑的狗")]
        public float engageRange = 20f;
        [Tooltip("对枪兵的交战距离。它们隔着 20 m 开火，只在 20 m 内还手的话会一直白挨打")]
        public float rangedEngageRange = 32f;
        [Tooltip("换到新目标后多久才开第一枪（反应时间）")]
        public float reactionDelay = 0.4f;
        [Tooltip("瞄准误差（度）。按\"打快速移动目标命中率 35–45%\"的普通玩家校准；1.5° 时命中率 80%，比真人准太多")]
        public float aimErrorDeg = 3.5f;
        [Tooltip("跟枪延迟（秒）：瞄的是目标这么久以前的位置，所以横向穿插的目标更难打中")]
        public float trackingLag = 0.15f;
        [Tooltip("敌人近到这个距离就边打边退")]
        public float kiteDistance = 7f;
        [Tooltip("点射：连开这么多枪就停一下")]
        public int burstLength = 5;
        public float burstPause = 0.25f;
        [Tooltip("看到扑咬前摇后尝试弹反的概率")]
        [Range(0f, 1f)] public float parrySkill = 0.5f;
        [Tooltip("看到狗头闪白到按下 V 的反应时间（普通人约 0.25 s）")]
        public float parryReaction = 0.25f;
        [Tooltip("看到红圈 / 冲撞通道 / 机炮激光到开始跑的反应时间。没有它的话 bot 在预警出现的同一帧就起跑，精英的招式一次都打不中，量出来的难度偏低")]
        public float evadeReaction = 0.35f;
        public float stimBelowHP = 50f;
        public int resupplyBelowAmmo = 45;

        [Header("小队：协助与扶人")]
        [Tooltip("读条时：这个距离内没有已察觉的敌人（精英也不在场）才下「协助」")]
        public float assistClearRadius = 25f;
        [Tooltip("协助途中有已察觉的敌人进到这个距离内，就改回「跟随」让队友去打")]
        public float assistAbortRadius = 18f;
        [Tooltip("倒地的队友在这个距离内才去扶")]
        public float reviveMaxDistance = 30f;
        [Tooltip("身边这个距离内有已察觉的敌人就先打、不去扶——除非他快流完血了")]
        public float reviveClearRadius = 8f;
        [Tooltip("流血剩不到这么多秒：不管身边有没有敌人都去扶")]
        public float reviveUrgentSeconds = 10f;
        [Tooltip("登船窗口里：扶完人再上船，算下来至少还要剩这么多秒才去扶，否则丢下他")]
        public float boardReviveMargin = 4f;

        [Header("保护")]
        [Tooltip("整局（切三个 relay + 撤离防守 + 登船）最多跑这么久")]
        public float timeoutSeconds = 600f;
        [Tooltip("朝目标走了这么久还没有靠近 0.5 m，就判定卡死")]
        public float stuckSeconds = 12f;

        readonly StringBuilder log = new StringBuilder();
        string logPath;
        float fpsTimer, fpsAccum;
        int fpsFrames;
        bool pathLineWritten;

        // ---- bot 状态 ----
        bool bound;
        bool finished;
        GameObject player;
        PlayerMotor motor;
        Weapon weapon;
        Health playerHP;
        MeleeSlam melee;
        StimPack stim;
        RelayObjective current;
        SupplyCrate crateGoal;
        AirDrop dropGoal;
        const float AirdropFetchRange = 60f;
        NavMeshPath path;
        int cornerIndex;
        float repathTimer;
        float startTime;
        int dogsSeen;
        int dogsKilled;
        int dronesKilled;
        int gunnersKilled;
        float scanTimer;
        IEnemy threat;
        IEnemy lastThreat;
        GrenadeThrower grenades;
        BlinkThrower blink;
        bool evadeBlinked;
        Flashlight flashlight;
        int enemiesKilled;
        float nextEmpCheck;
        float threatSince;
        Vector3 threatLastPos;
        Vector3 threatVelocity;
        float bestDist = float.MaxValue;
        float lastProgressTime;
        bool outOfAmmoLogged;
        float damageTaken;
        int hitsTaken;
        int cratesOpened;
        int matesDowned;
        int matesDied;
        int timesDowned;
        float downedAt;
        MateAid aid;
        CommandWheel wheel;
        Downable patient;          // 正要去扶的人
        Downable boardingPatient;  // 登船窗口里决定先扶的那个人
        bool leftBehindLogged;
        float nearestAware = float.MaxValue; // 最近的已察觉敌人有多远（不算精英），每次扫描更新
        int assistOrders;
        float nextAssistTime;
        string exfilGoal;          // 撤离阶段现在朝哪走："exfil beacon" / "landing pad"
        int parryAttempts;
        DogAI parryDog;
        float parryAt;
        int burstShots;
        float burstPauseUntil;
        Vector3 dodge;
        float dodgeSign = 1f;
        string evading;      // 正在躲什么：ring / charge / cannon；没在躲是 null
        Vector3 escapeDir;
        int mortarsDodged;
        int chargesDodged;
        float evadeSince;
        string lastEvadeKind;
        float lastEvadeEnd = -99f;
        float ventSince = -1f;
        float lastBulletSince = -1f;   // 最后一颗子弹：从什么时候起瞄着它
        [Tooltip("最后一颗子弹：离精英不超过这么远才打（太远的话瞄准误差会把这一枪带偏）")]
        public float lastBulletRange = 22f;
        [Tooltip("最后一颗子弹：站定、开镜、瞄这么久才扣扳机")]
        public float lastBulletSettle = 0.9f;
        EliteAI ventOf;
        Transform vent;
        int ventShots;
        string eliteOutcome = "not met";
        float eliteDamagePlayer, eliteDamageMate, eliteDamageOther;
        int shotsHit;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void EnsureExists()
        {
            if (FindFirstObjectByType<AutoPlayBot>() != null) return;
            var go = new GameObject("[AutoPlayBot]");
            var bot = go.AddComponent<AutoPlayBot>();
            DontDestroyOnLoad(go);
            Instance = bot;
            bot.Init();
        }

        void Init()
        {
            var dir = Path.Combine(Application.dataPath, "..", "Autoplay");
            Directory.CreateDirectory(dir);
            logPath = Path.GetFullPath(Path.Combine(dir, $"run_{System.DateTime.Now:yyyyMMdd_HHmmss}.log"));
            Log($"[AutoPlayBot] enabled={Enabled} quality={QualitySettings.names[QualitySettings.GetQualityLevel()]} " +
                $"resolution={Screen.width}x{Screen.height}");
        }

        void Log(string msg) => log.AppendLine($"[{Time.time:F1}s] {msg}");

        /// <summary>供其他系统（警报波次、以后的 Director）写入同一份 log。</summary>
        public void AppendLine(string msg) => Log(msg);

        void Update()
        {
            fpsAccum += Time.unscaledDeltaTime;
            fpsFrames++;
            fpsTimer += Time.unscaledDeltaTime;
            if (fpsTimer >= fpsLogInterval)
            {
                Log($"[FPS] {fpsFrames / fpsAccum:F1} @ {Time.time:F0}s  enemies={EnemyRegistry.All.Count} aware={EnemyRegistry.AwareCount()}");
                fpsTimer = 0; fpsAccum = 0; fpsFrames = 0;
                Save(); // 边跑边落盘，Play 途中也能读
            }

            if (!Enabled || finished) return;
            if (!bound && !Bind()) return;
            if (player == null) { Finish("ABORTED", "player object destroyed (scene reloaded?)"); return; }
            Drive();
        }

        // ---------- 绑定 ----------

        bool Bind()
        {
            var gs = GameState.Instance;
            player = GameObject.FindGameObjectWithTag("Player");
            if (gs == null || player == null) return false;

            motor = player.GetComponent<PlayerMotor>();
            weapon = player.GetComponent<Weapon>();
            playerHP = player.GetComponent<Health>();
            melee = player.GetComponent<MeleeSlam>();
            stim = player.GetComponent<StimPack>();
            grenades = player.GetComponent<GrenadeThrower>();
            blink = player.GetComponent<BlinkThrower>();
            flashlight = player.GetComponent<Flashlight>();
            aid = player.GetComponent<MateAid>();
            wheel = player.GetComponent<CommandWheel>();
            if (motor == null || weapon == null || playerHP == null) return false;

            path = new NavMeshPath();
            startTime = Time.time;
            lastProgressTime = Time.time;
            dogsSeen = EnemyRegistry.All.Count;

            playerHP.Damaged += (dmg, remaining) => { damageTaken += dmg; hitsTaken++; };
            weapon.Hit += (target, dealt) => shotsHit++;
            EnemyRegistry.Killed += e =>
            {
                enemiesKilled++;
                if (e.Kind == "dog") dogsKilled++;
                else if (e.Kind == "drone") dronesKilled++;
                else if (e.Kind == "gunner") gunnersKilled++;
            };
            DogAI.ParryWindowOpened += OnParryWindow;
            EliteAI.Woke += e =>
            {
                eliteOutcome = "fighting";
                // 它掉的血是谁打的：玩家 / 队友 / 别的（油桶、坠毁的无人机）
                e.Health.DamagedBy += (lost, source) =>
                {
                    if (source == player) eliteDamagePlayer += lost;
                    else if (source != null && source.GetComponent<SquadMate>() != null) eliteDamageMate += lost;
                    else eliteDamageOther += lost;
                };
            };
            EliteAI.Died += e => eliteOutcome = "killed";
            EliteAI.Left += e => eliteOutcome = "retreated";
            SupplyCrate.Opened += c => cratesOpened++;
            AirDrop.Called += d => Log($"[AIRDROP] falling: {d.Payload.id}, {FlatDistance(player.transform.position, d.GroundPoint):F0} m from the bot");
            AirDrop.Taken += d => Log($"[AIRDROP] taken: {d.Payload.id} x{d.Payload.ammo}");
            LastBullet.Started += e => Log($"[LASTBULLET] started: {e.name} hp={e.Health.currentHP:F0}, {FlatDistance(player.transform.position, e.transform.position):F0} m from the bot");
            LastBullet.Resolved += hit => Log($"[LASTBULLET] {(hit ? "hit" : "missed")}" + (hit ? "" : $" (the shot stopped at: {LastBullet.StoppedAt})"));
            LastBullet.Cancelled += () => Log("[LASTBULLET] cancelled (the elite is leaving)");
            ExfilController.StageChanged += stage =>
            {
                if (stage == ExfilController.Stage.Prep) ReportCheckpoint($"reached the exfil beacon | hp={playerHP.currentHP:F0} matesStanding={MatesStanding()}");
                else if (stage == ExfilController.Stage.Boarding)
                    ReportCheckpoint($"defense held | hp={playerHP.currentHP:F0} matesStanding={MatesStanding()} " +
                                     $"pulses={(Director.AIDirector.Instance != null ? Director.AIDirector.Instance.PulsesPlayed : 0)}");
            };
            // 谁什么时候倒地、被谁扶起来、有没有流血流完：看小队顶不顶得住
            Downable.WentDown += d =>
            {
                string where = $"{(EliteAI.Engaged != null ? "elite fight" : "no elite")}, aware enemies {EnemyRegistry.AwareCount()}";
                if (d.IsPlayer)
                {
                    timesDowned++;
                    downedAt = Time.time;
                    Log($"[BOT] downed ({where})");
                }
                else
                {
                    matesDowned++;
                    Log($"[SQUAD] {d.name} down ({where})");
                }
            };
            Downable.GotUp += d =>
            {
                string by = d.LastReviver != null ? d.LastReviver.name : "nobody";
                Log(d.IsPlayer ? $"[BOT] revived by {by} after {Time.time - downedAt:F0} s on the ground, hp={playerHP.currentHP:F0}"
                    : $"[SQUAD] {d.name} revived by {by}");
            };
            Downable.BledOut += d =>
            {
                if (d.IsPlayer) return;
                matesDied++;
                Log($"[SQUAD] {d.name} bled out");
            };
            SquadMate.Redeployed += m => Log($"[SQUAD] {m.name} redeployed hp={m.GetComponent<Health>().currentHP:F0}");
            BlinkThrower.Blinked += (from, to) => Log($"[BOT] blinked {FlatDistance(from, to):F0} m");
            BlinkThrower.Fizzled += at => Log("[BOT] blink beacon refunded (no room to stand where it landed)");
            gs.PhaseChanged += phase => Log(phase == GameState.Phase.Relay && gs.StealthBrokenTime >= 0f
                ? $"[PHASE] {phase} (stealth broken by {gs.StealthBrokenBy})"
                : $"[PHASE] {phase}");
            gs.RelayCut += id =>
            {
                ReportCheckpoint($"cut relay {id} | hp={playerHP.currentHP:F0} relaysCut={gs.RelaysCut} " +
                                 $"alert={gs.Alert} blackout={gs.Blackout} reinforce_cancel={gs.ReinforceCancel}");
                LogStats();
                // 断电了：普通玩家会开灯（看得清，代价是敌人照常看得见）。摸黑潜行不是 bot 走的路线
                if (gs.Blackout && flashlight != null && !flashlight.IsOn)
                {
                    flashlight.Set(true);
                    Log("[BOT] flashlight on (blackout)");
                }
            };

            motor.UseExternalMove = true;
            bound = true;
            Log($"[BOT] driving: relays={RelayObjective.All.Count} dogs={dogsSeen} crates={SupplyCrate.All.Count} phase={gs.CurrentPhase} " +
                $"order={(string.IsNullOrEmpty(DevFlags.BotOrder) ? "nearest" : DevFlags.BotOrder)}");
            return true;
        }

        /// <summary>看到冲着自己来的狗头部闪白：按概率决定要不要弹反，过一个反应时间再按 V。</summary>
        void OnParryWindow(DogAI dog)
        {
            if (finished || !bound || player == null) return;
            if (dog.Target != playerHP || parryDog != null) return;
            if (melee == null || melee.CooldownRemaining > 0f || Random.value >= parrySkill) return;
            if (FlatDistance(player.transform.position, dog.transform.position) > melee.ParryRange - 0.5f) return; // 够不着就不白挥
            parryDog = dog;
            parryAt = Time.time + parryReaction;
        }

        // ---------- 驱动 ----------

        void Drive()
        {
            var gs = GameState.Instance;
            if (playerHP.IsDead || (gs != null && gs.CurrentPhase == GameState.Phase.Lost))
            {
                Finish("LOSE", gs != null ? gs.LoseReason : "player dead");
                return;
            }
            if (gs != null && gs.CurrentPhase == GameState.Phase.Won)
            {
                var ex = ExfilController.Instance;
                string detail = "";
                if (ex != null && ex.HasResult)
                {
                    var r = ex.LastResult;
                    detail = $"grade {r.grade} ({r.score}/10) matesAlive={r.matesAlive}/{r.matesTotal} timesDowned={r.timesDowned} eliteKilled={r.eliteKilled} time={r.seconds:F0} s";
                }
                Finish("WIN", detail);
                return;
            }
            if (Time.time - startTime > timeoutSeconds) { Finish("TIMEOUT", $"{timeoutSeconds:F0} s"); return; }

            if (aid != null) aid.ExternalHold = false; // 每帧先松开 E：只有 TickRevive 判定"现在该扶"才按住

            // 倒地了：只能等队友来扶（倒地时本该能用手枪，手枪还没做）
            if (playerHP.IsDowned)
            {
                motor.ExternalMove = Vector3.zero;
                motor.ExternalSprint = false;
                weapon.ExternalAim = false;
                if (current != null) current.ExternalHold = false;
                lastProgressTime = Time.time; // 躺着不算卡死
                return;
            }

            TickParry();
            if (Evade()) return;

            // 登船窗口只有 20 s：别的都放下，跑去着陆台按住 E（倒地的队友来不及扶就丢下，SPEC §4.2）
            var exfil = ExfilController.Instance;
            if (exfil != null && exfil.Current == ExfilController.Stage.Boarding)
            {
                DriveBoarding(exfil);
                return;
            }

            scanTimer -= Time.deltaTime;
            if (scanTimer <= 0f || Gone(threat))
            {
                scanTimer = 0.2f;
                threat = NearestVisibleThreat(out float nearestAny);
                nearestAware = nearestAny;
                TryStim(nearestAny);
            }
            TryEmp();
            UpdateDodge();
            // 最后一颗子弹：手里只有这一发，别的开火逻辑都不能碰枪——朝小怪开一枪就等于打空
            if (weapon.LastBulletMode)
            {
                if (TickLastBullet()) return;
            }
            else lastBulletSince = -1f;
            if (TryVentShot()) return;

            // 下了"协助"的队友不开火：敌人靠近了、或者精英启动了，就让他们回去打
            if (SquadOrders.Current == SquadOrder.Assist && wheel != null &&
                (nearestAware < assistAbortRadius || EliteAI.Engaged != null))
            {
                wheel.Issue(SquadOrder.Follow);
                Log($"[BOT] order follow: {(EliteAI.Engaged != null ? "elite engaged" : $"enemy {nearestAware:F0} m away")}, mates stop assisting");
            }

            if (TickRevive()) return;

            // 手里有空投来的枪：破甲的那种（磁轨炮，一共没几发）留给精英，别的（重机枪）拿到就用
            if (weapon.HasPower)
            {
                bool vsElite = threat != null && threat.Kind == "elite";
                int pick = -1;
                for (int i = 0; i < weapon.SlotCount && (pick < 0 || vsElite); i++)
                {
                    if (weapon.SlotAmmo(i) <= 0) continue;
                    bool antiArmor = weapon.SlotArmorPierce(i) >= 0.9f;
                    if (vsElite) { if (pick < 0 || antiArmor) pick = i; }
                    else if (!antiArmor) pick = i;
                }
                weapon.SelectSlot(pick); // -1 = 没有合适的，用步枪
            }

            bool canShoot = (weapon.AmmoInHand > 0 || weapon.Reserve > 0) && !weapon.Suppressed && !weapon.LastBulletMode;
            if (threat != null && weapon.AmmoInHand <= 0 && weapon.Reserve <= 0 && !outOfAmmoLogged)
            {
                outOfAmmoLogged = true;
                Log("[AMMO] out of ammo, ignoring threats and pushing the objective");
            }

            if (threat != null && canShoot)
            {
                Fight(threat);
                return;
            }
            weapon.ExternalAim = false;
            burstShots = 0;

            if (TickResupply()) return;
            if (TickAirdrop()) return;

            if (current == null || current.IsCut) SelectNextRelay();
            if (current == null) { DriveExfil(); return; }

            float dist = FlatDistance(player.transform.position, current.transform.position);
            if (dist <= current.InteractRadius - 0.4f)
            {
                motor.ExternalMove = Vector3.zero;
                current.ExternalHold = true;
                lastProgressTime = Time.time; // 读条不算卡死
                TryAssistOrder();
            }
            else
            {
                current.ExternalHold = false;
                MoveToward(current.transform.position);
                TrackProgress(dist, $"relay {current.relayId}");
            }
        }

        int MatesStanding()
        {
            int n = 0;
            foreach (var m in SquadMate.All)
                if (m != null && m.isActiveAndEnabled && !m.GetComponent<Health>().IsOut) n++;
            return n;
        }

        /// <summary>
        /// 三个 relay 都切完了（SPEC §4.2）：走到撤离信标，站在它旁边守到登船窗口打开。
        /// 交战、扶人、补给都排在这之前照常做；被追着打出了信标周围（计时会暂停）就走回来。
        /// </summary>
        void DriveExfil()
        {
            var ex = ExfilController.Instance;
            if (ex == null) { Finish("ALL_RELAYS_CUT", "no ExfilController in this scene"); return; }

            float d = FlatDistance(player.transform.position, ex.beacon);
            if (d > 3f)
            {
                MoveToward(ex.beacon);
                if (ex.Current == ExfilController.Stage.Prep || ex.Current == ExfilController.Stage.Hold) lastProgressTime = Time.time;
                else TrackExfil("exfil beacon", d);
            }
            else
            {
                motor.ExternalMove = Vector3.zero;
                lastProgressTime = Time.time; // 守着不算卡死
            }
        }

        void DriveBoarding(ExfilController ex)
        {
            weapon.ExternalAim = false;
            if (current != null) current.ExternalHold = false;
            if (ReviveBeforeBoarding(ex)) return;
            float d = FlatDistance(player.transform.position, ex.landingPad);
            if (d > 1.2f)
            {
                ex.ExternalHold = false;
                motor.ExternalSprint = true;
                MoveToward(ex.landingPad);
                TrackExfil("landing pad", d);
            }
            else
            {
                motor.ExternalMove = Vector3.zero;
                motor.ExternalSprint = false;
                ex.ExternalHold = true;
                lastProgressTime = Time.time;
            }
        }

        /// <summary>
        /// 登船窗口里"带不带人走"（SPEC §4.2）：最近的那个倒地的队友，如果 走过去 + 把剩下的进度扶完 + 从他那儿跑到着陆台 + 按住 E
        /// 加起来还留得出 boardReviveMargin 秒的余量，就先扶他；来不及就丢下。返回 true 表示这一帧在扶人。
        /// </summary>
        bool ReviveBeforeBoarding(ExfilController ex)
        {
            if (aid == null) return false;
            var cfg = weapon.config;
            var S = cfg != null ? cfg.squad : SquadTuning.Default;
            var X = cfg != null ? cfg.exfil : ExfilTuning.Default;
            var P = cfg != null ? cfg.player : PlayerTuning.Default;

            Downable pick = null;
            float best = float.MaxValue;
            foreach (var d in Downable.All)
            {
                if (d == null || !d.IsDowned || d.IsPlayer) continue;
                float dd = FlatDistance(player.transform.position, d.transform.position);
                if (dd < best) { best = dd; pick = d; }
            }
            if (pick == null) { boardingPatient = null; return false; }

            float need = best / P.sprintSpeed + S.reviveSeconds * (1f - pick.ReviveProgress)
                         + FlatDistance(pick.transform.position, ex.landingPad) / P.sprintSpeed + X.boardHoldSeconds;
            if (ex.BoardRemaining < need + boardReviveMargin)
            {
                if (boardingPatient == pick || !leftBehindLogged)
                {
                    leftBehindLogged = true;
                    Log($"[BOT] leaving {pick.name} behind: reviving and boarding needs {need:F0} s, {ex.BoardRemaining:F0} s left");
                }
                boardingPatient = null;
                return false;
            }

            if (boardingPatient != pick)
            {
                boardingPatient = pick;
                Log($"[BOT] reviving {pick.name} before boarding ({best:F0} m away, needs {need:F0} s of the {ex.BoardRemaining:F0} s left)");
            }
            ex.ExternalHold = false;
            lastProgressTime = Time.time;
            if (best > 1.5f)
            {
                motor.ExternalSprint = true;
                MoveToward(pick.transform.position);
                return true;
            }
            motor.ExternalSprint = false;
            motor.ExternalMove = Vector3.zero;
            Face(pick.transform.position);
            aid.ExternalHold = true;
            return true;
        }

        /// <summary>撤离阶段的"朝目标走"：换了目标就重新计"有没有在靠近"。</summary>
        void TrackExfil(string goal, float dist)
        {
            if (goal != exfilGoal)
            {
                exfilGoal = goal;
                bestDist = float.MaxValue;
                lastProgressTime = Time.time;
                repathTimer = 0f;
                Log($"[BOT] objective: {goal} ({dist:F0} m away)");
            }
            TrackProgress(dist, goal);
        }

        /// <summary>
        /// 读条时"协助还是掩护"（SPEC §5.3）：周围没有已察觉的敌人、精英不在场、还有队友站着，就下"协助"（读得快，但没人掩护）。
        /// 走的是轮盘的同一个入口（CommandWheel.Issue）。敌人靠近后在 Drive 里改回"跟随"。
        /// </summary>
        void TryAssistOrder()
        {
            if (wheel == null || SquadOrders.Current == SquadOrder.Assist || Time.time < nextAssistTime) return;
            if (!current.IsInteracting || nearestAware < assistClearRadius || EliteAI.Engaged != null) return;
            bool mateUp = false;
            foreach (var m in SquadMate.All)
                if (m != null && m.isActiveAndEnabled && !m.GetComponent<Health>().IsOut) { mateUp = true; break; }
            if (!mateUp) return;

            nextAssistTime = Time.time + 4f; // 刚被敌人顶掉的话，别马上又下一次
            if (!wheel.Issue(SquadOrder.Assist)) return;
            assistOrders++;
            Log($"[BOT] order assist on relay {current.relayId} (progress {current.Progress * 100f:F0}%, nearest aware enemy {(nearestAware > 999f ? "none" : nearestAware.ToString("F0") + " m")})");
        }

        /// <summary>
        /// 有队友倒地：过去按住 E 扶（普通玩家会做的事）。身边 reviveClearRadius 内有已察觉的敌人就先打——
        /// 除非他快流完血了。太远的不去。返回 true 表示这一帧在扶人 / 正往那边走。
        /// </summary>
        bool TickRevive()
        {
            if (aid == null) return false;
            Downable pick = null;
            float best = reviveMaxDistance;
            // 认准一个人：已经在管的那个只要还倒着、还够得着，就不换。
            // 按"当下最近"选的话，两个人都倒着时一挪位置就换目标——有一局 27 s 里换了 10 次，两个人都没扶起来
            if (patient != null && patient.IsDowned &&
                FlatDistance(player.transform.position, patient.transform.position) < reviveMaxDistance)
            {
                pick = patient;
                best = FlatDistance(player.transform.position, patient.transform.position);
            }
            else
                foreach (var d in Downable.All)
                {
                    if (d == null || !d.IsDowned || d.IsPlayer) continue;
                    float dd = FlatDistance(player.transform.position, d.transform.position);
                    if (dd < best) { best = dd; pick = d; }
                }
            if (pick == null) { patient = null; return false; }

            bool urgent = pick.BleedRemaining < reviveUrgentSeconds;
            if (!urgent && nearestAware < reviveClearRadius) return false; // 先把身边的打掉

            if (pick != patient)
            {
                patient = pick;
                Log($"[BOT] going to revive {pick.name} ({best:F0} m away, bleed {pick.BleedRemaining:F0} s{(urgent ? ", urgent" : "")})");
            }
            if (current != null) current.ExternalHold = false;
            weapon.ExternalAim = false;
            lastProgressTime = Time.time; // 扶人不算卡死

            if (best > 1.5f)
            {
                MoveToward(pick.transform.position);
                return true;
            }
            motor.ExternalMove = Vector3.zero;
            Face(pick.transform.position);
            aid.ExternalHold = true;
            return true;
        }

        /// <summary>目标没了：被销毁（接口引用不会自动变 null）或者已经死了。</summary>
        static bool Gone(IEnemy e) => e == null || (e as Object) == null || !e.IsAlive;

        /// <summary>
        /// 脚下有危险就先躲：迫击炮 / 震地的红圈、精英的冲撞通道、精英的机炮。放下手里的事，冲刺着出去。
        /// 返回 true 表示这一帧在躲。
        /// </summary>
        bool Evade()
        {
            Vector3 pos = player.transform.position;
            Vector3 center = default, laneAway = default, muzzle = default;
            string kind;
            if (MortarShell.Threatens(pos, 1f, out center, out _)) kind = "ring";
            else if (EliteAI.ChargeThreatens(pos, 1.5f, out laneAway)) kind = "charge";
            else if (EliteAI.CannonAimingAt(playerHP, out muzzle)) kind = "cannon";
            else
            {
                if (evading != null)
                {
                    lastEvadeKind = evading;
                    lastEvadeEnd = Time.time;
                    evading = null;
                    motor.ExternalSprint = false;
                }
                return false;
            }

            if (kind != evading)
            {
                // 同一个威胁的边上会进进出出好几次（出了圈想回去读条，又被赶出来）：只算一次，也不用再反应一次
                bool again = kind == lastEvadeKind && Time.time - lastEvadeEnd < 3f;
                evading = kind;
                if (!again)
                {
                    evadeBlinked = false;
                    evadeSince = Time.time;
                    if (kind == "ring") mortarsDodged++;
                    else if (kind == "charge") chargesDodged++;
                }
                if (kind == "ring")
                {
                    // 圈是照着自己脚下打的，"背离圆心"的方向往往不存在——那就背离正在读的 relay（那边是空地，塔身不会挡路）
                    Vector3 away = pos - center;
                    away.y = 0f;
                    if (away.magnitude < 0.5f && current != null) away = pos - current.transform.position;
                    away.y = 0f;
                    escapeDir = away.sqrMagnitude > 0.01f ? away.normalized : -player.transform.forward;
                }
                else if (kind == "cannon") dodgeSign = Random.value < 0.5f ? -1f : 1f;
            }

            // 从看到预警到迈开腿的反应时间：这段时间里手上的事照做
            if (Time.time - evadeSince < evadeReaction) return false;

            Vector3 dir;
            if (kind == "ring") dir = escapeDir;
            else if (kind == "charge") dir = laneAway; // 垂直于冲撞方向，往离通道近的那一侧出去
            else
            {
                Vector3 to = muzzle - pos;
                to.y = 0f;
                dir = to.sqrMagnitude > 0.01f ? Vector3.Cross(Vector3.up, to.normalized) * dodgeSign : player.transform.right;
            }

            // 手里有瞬移信标：红圈和冲撞通道是它最直接的用处——往要躲的方向扔出去，人照样跑着。一次威胁只扔一个
            if (!evadeBlinked && kind != "cannon" && blink != null && blink.Count > 0 &&
                blink.TryThrowAt(pos + dir * BlinkEscapeDistance + Vector3.up * 0.1f))
            {
                evadeBlinked = true;
                Log($"[BOT] blink out of the {kind} (left {blink.Count})");
            }

            if (current != null) current.ExternalHold = false;
            weapon.ExternalAim = false;
            motor.ExternalSprint = true;
            motor.ExternalMove = dir;
            lastProgressTime = Time.time; // 躲招不算卡死
            return true;
        }

        /// <summary>
        /// 最后一颗子弹（LastBullet）：别的都放下。看不见那只精英、或者离它太远，就朝它走；
        /// 看得见了就站定、开镜、瞄稳 lastBulletSettle 秒再打——打空就输，所以比平时慎重，瞄准误差按站定瞄准减半。
        /// 躲红圈 / 冲撞（Evade）排在它前面。返回 true 表示这一帧归它管。
        /// </summary>
        bool TickLastBullet()
        {
            var elite = LastBullet.Elite;
            if (elite == null) return false;
            if (current != null) current.ExternalHold = false;
            lastProgressTime = Time.time;

            Vector3 eye = weapon.cam != null ? weapon.cam.transform.position : player.transform.position + Vector3.up * 1.6f;
            Vector3 aim = elite.AimPoint;
            float dist = Vector3.Distance(eye, aim);
            if (dist > lastBulletRange || !LastBulletLineClear(eye, aim, elite))
            {
                lastBulletSince = -1f;
                weapon.ExternalAim = false;
                MoveToward(elite.transform.position);
                return true;
            }

            motor.ExternalMove = Vector3.zero;
            motor.ExternalSprint = false;
            Face(aim);
            weapon.ExternalAim = true;
            if (lastBulletSince < 0f) lastBulletSince = Time.time;
            if (Time.time - lastBulletSince < lastBulletSettle) return true;

            Vector3 dir = Ballistics.Deviate(aim - eye, aimErrorDeg * 0.5f);
            if (weapon.FireAt(eye + dir * dist)) Log($"[BOT] last bullet fired at {dist:F0} m");
            return true;
        }

        /// <summary>那一发从 eye 打向 aim 会不会先碰到场景几何体。小怪、队友、油桶不算挡（子弹穿过去），和 Weapon.ShootLastBullet 的规则一样。</summary>
        static bool LastBulletLineClear(Vector3 eye, Vector3 aim, EliteAI elite)
        {
            Vector3 to = aim - eye;
            var hits = Physics.RaycastAll(eye, to.normalized, to.magnitude + 2f, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var hit in hits)
            {
                if (hit.collider.transform.IsChildOf(elite.transform)) return true;
                if (hit.collider.GetComponentInParent<IDamageable>() != null) continue;
                return false;
            }
            return false;
        }

        /// <summary>
        /// 精英的散热口开着，而且自己在它身后、看得见散热口：站住打。这是 bot 唯一打得动精英的办法
        /// （护甲上每发只有 6 点）。典型的机会是它冲撞落空之后：它停在身后几米处，过热、背对着自己。
        /// 返回 true 表示这一帧在打散热口。
        /// </summary>
        bool TryVentShot()
        {
            var elite = EliteAI.Engaged;
            if (elite == null || !elite.VentExposed) { ventSince = -1f; return false; }
            if (ventOf != elite) { ventOf = elite; vent = elite.transform.Find("Vent"); }
            if (vent == null) return false;

            Vector3 toBot = player.transform.position - elite.transform.position;
            toBot.y = 0f;
            if (toBot.magnitude > 30f || Vector3.Angle(-elite.transform.forward, toBot) > 65f) { ventSince = -1f; return false; }

            Vector3 eye = weapon.cam != null ? weapon.cam.transform.position : player.transform.position + Vector3.up * 1.6f;
            Vector3 aim = vent.position;
            if (Physics.Linecast(eye, aim, out var hit, ~0, QueryTriggerInteraction.Ignore) && !hit.collider.transform.IsChildOf(elite.transform))
            {
                ventSince = -1f; // 被场景或者别的敌人挡住了
                return false;
            }

            if (ventSince < 0f) ventSince = Time.time;
            if (current != null) current.ExternalHold = false;
            motor.ExternalMove = Vector3.zero;
            Face(aim);
            weapon.ExternalAim = toBot.magnitude > 8f;
            lastProgressTime = Time.time;

            if (weapon.AmmoInHand <= 0) { weapon.StartReload(); return true; }
            if (Time.time - ventSince < reactionDelay) return true;
            if (Time.time < burstPauseUntil) return true;

            // 它这时候站着不动，比打跑动的狗好瞄：瞄准误差减半
            Vector3 dir = Ballistics.Deviate(aim - eye, aimErrorDeg * 0.5f);
            if (!weapon.FireAt(eye + dir * Vector3.Distance(eye, aim), applySpread: true)) return true;
            ventShots++;
            if (++burstShots >= burstLength)
            {
                burstShots = 0;
                burstPauseUntil = Time.time + burstPause;
            }
            return true;
        }

        /// <summary>
        /// EMP 的两种用法：被 3 只以上已察觉的狗围到 9 m 内，往它们中间扔；
        /// 或者到了 relay 跟前准备读条、精英就在 15 m 内——瘫痪它几秒，换一段不挨炮的读条时间。
        /// </summary>
        void TryEmp()
        {
            if (grenades == null || grenades.Count <= 0 || grenades.IsRaising || Time.time < nextEmpCheck) return;
            nextEmpCheck = Time.time + 0.5f;

            var elite = EliteAI.Engaged;
            if (elite != null && elite.State == EliteAI.EliteState.Active && current != null &&
                FlatDistance(player.transform.position, current.transform.position) <= current.InteractRadius + 0.5f &&
                FlatDistance(player.transform.position, elite.transform.position) <= 15f)
            {
                if (grenades.TryThrowAt(elite.transform.position + Vector3.up * 0.3f))
                {
                    nextEmpCheck = Time.time + EmpRethrowDelay;
                    Log($"[BOT] EMP at the elite (left {grenades.Count})");
                }
                return;
            }

            Vector3 sum = Vector3.zero;
            int n = 0;
            foreach (var e in EnemyRegistry.All)
            {
                if (Gone(e) || e.IsUnaware || e.Kind != "dog") continue;
                if (FlatDistance(player.transform.position, e.transform.position) > 9f) continue;
                sum += e.transform.position;
                n++;
            }
            if (n < 3) return;
            Vector3 at = sum / n;
            if (grenades.TryThrowAt(at))
            {
                nextEmpCheck = Time.time + EmpRethrowDelay;
                Log($"[BOT] EMP at {n} dogs (left {grenades.Count})");
            }
        }

        /// <summary>躲招时把瞬移信标扔多远：出得了迫击炮的红圈（半径 4 m）和冲撞通道，又不至于离 relay 太远。</summary>
        const float BlinkEscapeDistance = 9f;

        /// <summary>扔出一个之后这么久才考虑扔下一个：抬手 0.5 s + 引信 1.2 s + 看清楚炸到了什么。不然第一个还没炸，第二个就跟着出手了。</summary>
        const float EmpRethrowDelay = 3f;

        void Fight(IEnemy dog)
        {
            if (current != null) current.ExternalHold = false; // 先撤下来打，进度会按规则衰减
            lastProgressTime = Time.time;

            Vector3 pos = dog.transform.position;
            if (dog != lastThreat)
            {
                lastThreat = dog;
                threatSince = Time.time;
                threatLastPos = pos;
                threatVelocity = Vector3.zero;
            }
            else if (Time.deltaTime > 0f)
            {
                threatVelocity = Vector3.Lerp(threatVelocity, (pos - threatLastPos) / Time.deltaTime, 0.3f);
                threatLastPos = pos;
            }

            Vector3 center = dog.AimPoint;
            Face(center);

            // 贴近了就边打边退（腰射）；远处站住开镜打
            float dist = FlatDistance(player.transform.position, pos);
            bool kiting = dist < kiteDistance && parryDog == null; // 准备弹反时站住别退
            if (kiting)
            {
                Vector3 away = player.transform.position - pos;
                away.y = 0f;
                motor.ExternalMove = away.sqrMagnitude > 0.01f ? away.normalized : Vector3.zero;
            }
            else motor.ExternalMove = dodge; // 没有无人机在俯冲时是零向量：站住打
            weapon.ExternalAim = dist > kiteDistance + 1f && dodge == Vector3.zero;

            if (weapon.AmmoInHand <= 0) { weapon.StartReload(); return; }
            if (Time.time - threatSince < reactionDelay) return;
            if (Time.time < burstPauseUntil) return;

            // 瞄的是目标"跟枪延迟"之前的位置，加一个瞄准误差圆锥；武器自己的散布（腰射 / 开镜 / 连射扩散）由 FireAt 叠加
            Vector3 origin = weapon.cam != null ? weapon.cam.transform.position : player.transform.position + Vector3.up * 1.6f;
            Vector3 aim = center - threatVelocity * trackingLag;
            Vector3 dir = Ballistics.Deviate(aim - origin, aimErrorDeg);
            if (!weapon.FireAt(origin + dir * Vector3.Distance(origin, aim), applySpread: true)) return;

            // 打点射：连开几枪就松一下扳机，让扩散恢复
            if (++burstShots >= burstLength)
            {
                burstShots = 0;
                burstPauseUntil = Time.time + burstPause;
            }
        }

        /// <summary>
        /// 有无人机冲着自己亮红灯 / 正在俯冲：交战时相对它横着走、不开镜（普通玩家看到红光的反应）。
        /// 走着躲不掉全部子弹（要冲刺才行），所以 bot 还是会挨上几发。
        /// </summary>
        void UpdateDodge()
        {
            Vector3 next = Vector3.zero;
            Vector3 from = Vector3.zero;
            bool threatened = false;
            foreach (var d in DroneAI.All)
            {
                if (d == null || d.Target != playerHP) continue;
                if (d.State != DroneAI.DroneState.Warn && d.State != DroneAI.DroneState.Strafe) continue;
                from = d.transform.position;
                threatened = true;
                break;
            }
            // 枪兵的激光指着自己：同样横着走
            if (!threatened)
                foreach (var g in GunnerAI.All)
                {
                    if (g == null || !g.IsAimingAt(playerHP)) continue;
                    from = g.transform.position;
                    threatened = true;
                    break;
                }
            if (threatened)
            {
                Vector3 to = from - player.transform.position;
                to.y = 0f;
                if (to.sqrMagnitude > 0.01f)
                {
                    if (dodge == Vector3.zero) dodgeSign = Random.value < 0.5f ? -1f : 1f; // 每次新的威胁随机选一边
                    next = Vector3.Cross(Vector3.up, to.normalized) * dodgeSign;
                }
            }
            dodge = next;
        }

        void TickParry()
        {
            if (parryDog == null) return;
            if (Time.time < parryAt) return;
            var dog = parryDog;
            parryDog = null;
            if (dog == null || dog.State == DogAI.DogState.Dead) return;
            Face(dog.transform.position);
            if (melee.TrySlam()) parryAttempts++;
        }

        void TryStim(float nearestThreat)
        {
            if (stim == null || stim.IsUsing || stim.Count <= 0) return;
            if (playerHP.currentHP > stimBelowHP) return;
            if (nearestThreat < 10f) return; // 贴脸的时候打针等于送
            if (stim.TryUse()) Log($"[BOT] stim at hp={playerHP.currentHP:F0} (left {stim.Count})");
        }

        /// <summary>
        /// 空投（v0.9.2）：60 m 内有箱子（在落的也算）就先去拿——走到光柱底下，落地之后自动到手。返回 true 表示这一帧在往那边走。
        /// 排在交战和补给后面、切 relay 前面。
        /// </summary>
        bool TickAirdrop()
        {
            if (dropGoal == null || dropGoal.Used)
            {
                dropGoal = null;
                float best = AirdropFetchRange;
                foreach (var d in AirDrop.All)
                {
                    if (d == null || d.Used) continue;
                    float away = FlatDistance(player.transform.position, d.GroundPoint);
                    if (away < best) { best = away; dropGoal = d; }
                }
                if (dropGoal == null) return false;
                bestDist = float.MaxValue;
                lastProgressTime = Time.time;
                repathTimer = 0f;
                Log($"[BOT] going for the airdrop: {dropGoal.Payload.id} ({best:F0} m away)");
            }

            if (current != null) current.ExternalHold = false;
            float dist = FlatDistance(player.transform.position, dropGoal.GroundPoint);
            if (dist <= 1f)
            {
                motor.ExternalMove = Vector3.zero; // 站在光柱底下等它落地
                lastProgressTime = Time.time;
                return true;
            }
            MoveToward(dropGoal.GroundPoint);
            TrackProgress(dist, "airdrop");
            return true;
        }

        /// <summary>弹药少、或者没针了又缺血：先去最近的没开过的补给箱。返回 true 表示这一帧在跑补给。</summary>
        bool TickResupply()
        {
            bool lowAmmo = weapon.MagAmmo + weapon.Reserve <= resupplyBelowAmmo;
            bool needStim = stim != null && stim.Count == 0 && playerHP.currentHP < 60f;
            if (!lowAmmo && !needStim) { crateGoal = null; return false; }

            if (crateGoal == null || crateGoal.Used)
            {
                crateGoal = null;
                float best = 70f;
                foreach (var c in SupplyCrate.All)
                {
                    if (c == null || c.Used) continue;
                    float d = FlatDistance(player.transform.position, c.transform.position);
                    if (d < best) { best = d; crateGoal = c; }
                }
                if (crateGoal == null) return false;
                bestDist = float.MaxValue;
                lastProgressTime = Time.time;
                repathTimer = 0f;
                Log($"[BOT] resupply: {crateGoal.name} ({best:F0} m away, ammo={weapon.MagAmmo + weapon.Reserve}, stims={(stim != null ? stim.Count : 0)})");
            }

            if (current != null) current.ExternalHold = false;
            float dist = FlatDistance(player.transform.position, crateGoal.transform.position);
            if (dist <= crateGoal.interactRadius - 0.3f)
            {
                motor.ExternalMove = Vector3.zero;
                crateGoal.TryOpen();
                LogStats();
                crateGoal = null;
                bestDist = float.MaxValue;
                repathTimer = 0f;
            }
            else
            {
                MoveToward(crateGoal.transform.position);
                TrackProgress(dist, crateGoal.name);
            }
            return true;
        }

        void SelectNextRelay()
        {
            RelayObjective best = null;
            float bestD = float.MaxValue;

            // 指定了顺序（DevFlags.BotOrder = "BC" / "CB"）就按顺序找第一个能切的；A 没切时 B、C 都锁着，自然落到下面的"最近"
            foreach (char id in DevFlags.BotOrder ?? "")
            {
                foreach (var r in RelayObjective.All)
                    if (r != null && !r.IsCut && !r.IsLocked && r.relayId == id.ToString()) best = r;
                if (best != null) break;
            }
            if (best != null) bestD = FlatDistance(player.transform.position, best.transform.position);
            else
                foreach (var r in RelayObjective.All)
                {
                    if (r == null || r.IsCut || r.IsLocked) continue;
                    float d = FlatDistance(player.transform.position, r.transform.position);
                    if (d < bestD) { bestD = d; best = r; }
                }
            current = best;
            bestDist = float.MaxValue;
            lastProgressTime = Time.time;
            repathTimer = 0f;
            if (best != null) Log($"[BOT] objective: relay {best.relayId} ({bestD:F0} m away)");
        }

        void MoveToward(Vector3 target)
        {
            repathTimer -= Time.deltaTime;
            if (repathTimer <= 0f)
            {
                repathTimer = 0.5f;
                cornerIndex = 1;
                Vector3 from = player.transform.position;
                if (NavMesh.SamplePosition(from, out var a, 3f, NavMesh.AllAreas)) from = a.position;
                Vector3 to = target;
                if (NavMesh.SamplePosition(to, out var b, 4f, NavMesh.AllAreas)) to = b.position;
                NavMesh.CalculatePath(from, to, NavMesh.AllAreas, path);
            }

            Vector3 next = target;
            var corners = path.corners;
            if (path.status != NavMeshPathStatus.PathInvalid && corners.Length > 1)
            {
                while (cornerIndex < corners.Length - 1 &&
                       FlatDistance(player.transform.position, corners[cornerIndex]) < 0.6f)
                    cornerIndex++;
                next = corners[Mathf.Min(cornerIndex, corners.Length - 1)];
            }

            Vector3 dir = next - player.transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) { motor.ExternalMove = Vector3.zero; return; }
            dir.Normalize();
            motor.ExternalMove = dir;
            Face(player.transform.position + dir);
        }

        void TrackProgress(float dist, string goal)
        {
            if (dist < bestDist - 0.5f)
            {
                bestDist = dist;
                lastProgressTime = Time.time;
            }
            else if (Time.time - lastProgressTime > stuckSeconds)
            {
                Vector3 p = player.transform.position;
                Finish("STUCK", $"at ({p.x:F1}, {p.z:F1}), {dist:F1} m from {goal}, path={path.status}");
            }
        }

        /// <summary>身上有没有一把还有子弹、破甲 ≥ 0.5 的强力武器（有的话精英也打得动）。</summary>
        bool HasArmorPiercer()
        {
            for (int i = 0; i < weapon.SlotCount; i++)
                if (weapon.SlotAmmo(i) > 0 && weapon.SlotArmorPierce(i) >= 0.5f) return true;
            return false;
        }

        /// <summary>最近的、已察觉的、在交战距离内、而且看得见的敌人。nearestAny 是不管看不看得见的最近已察觉敌人的距离。</summary>
        IEnemy NearestVisibleThreat(out float nearestAny)
        {
            nearestAny = float.MaxValue;
            IEnemy best = null, armored = null;
            float bestD = Mathf.Max(engageRange, rangedEngageRange);
            Vector3 eye = weapon.cam != null ? weapon.cam.transform.position : player.transform.position + Vector3.up * 1.6f;
            foreach (var dog in EnemyRegistry.All)
            {
                if (Gone(dog) || dog.IsUnaware) continue;
                // 精英不当成"先打掉再读条"的目标：正面全是护甲，120 发打光也打不死。bot 走的是"抢着切"这条路（SPEC §4.1）。
                // 例外：手里有空投来的破甲武器。那时也排在最后——先清小怪
                if (dog.Kind == "elite")
                {
                    if (HasArmorPiercer() && FlatDistance(player.transform.position, dog.transform.position) < 45f &&
                        !(Physics.Linecast(eye, dog.AimPoint, out var wall, ~0, QueryTriggerInteraction.Ignore) && wall.collider.GetComponentInParent<Health>() == null))
                        armored = dog;
                    continue;
                }
                float d = FlatDistance(player.transform.position, dog.transform.position);
                if (d < nearestAny) nearestAny = d;
                if (d >= bestD) continue;
                if (d >= (dog.Kind == "gunner" ? rangedEngageRange : engageRange)) continue;
                if (Physics.Linecast(eye, dog.AimPoint, out var hit, ~0, QueryTriggerInteraction.Ignore) &&
                    hit.collider.GetComponentInParent<Health>() == null) continue; // 被场景挡住了
                bestD = d;
                best = dog;
            }
            return best ?? armored;
        }

        void Face(Vector3 worldPoint)
        {
            Vector3 to = worldPoint - player.transform.position;
            to.y = 0f;
            if (to.sqrMagnitude > 0.0001f) player.transform.rotation = Quaternion.LookRotation(to);
        }

        static Vector3 Center(Component c)
        {
            var col = c.GetComponent<Collider>();
            return col != null ? col.bounds.center : c.transform.position;
        }

        static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f; b.y = 0f;
            return Vector3.Distance(a, b);
        }

        // ---------- 统计与收尾 ----------

        void LogStats()
        {
            float elapsed = Mathf.Max(0.01f, Time.time - startTime);
            Log($"[AMMO] shots={weapon.ShotsFired} hits={shotsHit} in {elapsed:F0} s ({weapon.ShotsFired / (elapsed / 60f):F0}/min) " +
                $"mag={weapon.MagAmmo} reserve={weapon.Reserve}");
            foreach (var mate in FindObjectsByType<SquadMate>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var hp = mate.GetComponent<Health>();
                Log($"[SQUAD] {mate.name} hp={hp.currentHP:F0}/{hp.maxHP:F0} state={mate.State} shots={mate.ShotsFired} hits={mate.ShotsHit} " +
                    $"distToLeader={FlatDistance(mate.transform.position, player.transform.position):F1} m");
            }
        }

        void Finish(string result, string detail)
        {
            finished = true;
            if (motor != null) { motor.ExternalMove = Vector3.zero; motor.ExternalSprint = false; }
            if (current != null) current.ExternalHold = false;
            if (ExfilController.Instance != null) ExfilController.Instance.ExternalHold = false;

            if (player != null)
            {
                LogStats();
                var director = Director.AIDirector.Instance;
                Log($"[BOT] hp={playerHP.currentHP:F0} damageTaken={damageTaken:F0} hitsTaken={hitsTaken} " +
                    $"stimsUsed={(stim != null ? stim.Used : 0)} cratesOpened={cratesOpened} downed={timesDowned} matesDowned={matesDowned} matesDied={matesDied} " +
                    $"revives={(aid != null ? aid.Revives : 0)} assistOrders={assistOrders} ordersIssued={SquadOrders.Issued} " +
                    $"parryAttempts={parryAttempts} perfectSlams={(melee != null ? melee.PerfectSlams : 0)}");
                Log($"[BOT] kills={enemiesKilled} (dogs {dogsKilled}, drones {dronesKilled}, gunners {gunnersKilled}) enemiesAlive={EnemyRegistry.All.Count} " +
                    $"empThrown={(grenades != null ? grenades.Thrown : 0)} empDamage={EmpGrenade.DamageDealtTotal:F0} empKills={EmpGrenade.KillsTotal} airdrops={AirDrop.TakenTotal}/{AirDrop.LandedTotal} lastBullet={(LastBullet.Starts == 0 ? "none" : LastBullet.Hits > 0 ? "hit" : LastBullet.Misses > 0 ? "missed" : "not fired")} " +
                    $"blinks={(blink != null ? blink.Blinks : 0)}/{(blink != null ? blink.Thrown : 0)} thrown enemyBullets={EnemyBullet.HitCount}/{EnemyBullet.FiredCount} hit " +
                    $"elapsed={Time.time - startTime:F0} s");
                if (director != null)
                    Log($"[BOT] director: peaks={director.PeakCount} cards=[{string.Join(",", director.CardHistory)}] trickleGroups={director.TrickleGroups} " +
                        $"spawned dogs={director.DogsSpawned} drones={director.DronesSpawned} gunners={director.GunnersSpawned}");
                Log($"[BOT] elite={eliteOutcome} damage: player {eliteDamagePlayer:F0} / mate {eliteDamageMate:F0} / other {eliteDamageOther:F0}; " +
                    $"shells={MortarShell.HitCount} hit / {MortarShell.FiredCount} fired (mortar + stomp), rings dodged {mortarsDodged} " +
                    $"charges={EliteAI.ChargeHitsTotal} hit / {EliteAI.ChargesTotal}, dodged {chargesDodged}, crashes {EliteAI.CrashesTotal} " +
                    $"cannonBursts={EliteAI.CannonBurstsTotal} stomps={EliteAI.StompsTotal} ventShots={ventShots}");
            }
            Log($"[RESULT] {result} {detail}".TrimEnd());
            Flush();
            if (DevFlags.QuitWhenDone) Application.Quit(); // 打包后的冒烟测试：-autoplay -quitwhendone
        }

        // ---------- 日志 API ----------

        /// <summary>记录一个可验证节点（如 "cut relay A"）。</summary>
        public void ReportCheckpoint(string name) => Log($"[CHECKPOINT] {name}");

        /// <summary>整局通关（M2c 接入撤离登船后使用）。</summary>
        public void ReportWin() { Log("[RESULT] WIN"); Flush(); }

        /// <summary>整局失败。</summary>
        public void ReportLose() { Log("[RESULT] LOSE"); Flush(); }

        void Save()
        {
            if (logPath != null) File.WriteAllText(logPath, log.ToString());
        }

        void Flush()
        {
            if (!pathLineWritten)
            {
                pathLineWritten = true;
                Log($"[AutoPlayBot] log -> {logPath}");
            }
            Save();
        }

        void OnDestroy() => Flush();

#if UNITY_EDITOR
        [UnityEditor.MenuItem("FPSGan/Autoplay/Toggle Enabled")]
        public static void Toggle()
        {
            Enabled = !Enabled;
            Debug.Log("[AutoPlayBot] Enabled = " + Enabled);
        }
#endif
    }
}
