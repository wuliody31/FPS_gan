using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using FPSGan.AI;
using FPSGan.Core;
using FPSGan.Gameplay;
using FPSGan.Objectives;

namespace FPSGan.Director
{
    /// <summary>
    /// AI Director（SPEC §6）。数值来自 CombatConfig.director（节奏与内容）和 CombatConfig.alarm（威胁点、硬上限、公平距离）。
    ///
    /// 它读"小队有多狼狈"，编排 紧张 → 高潮 → 喘息 的节奏：
    ///   压力值 P   每 sampleInterval 秒采样一次：最近掉了多少血、弹药见不见底、有没有人倒下、多久没拿到补给。
    ///   三态机     build-up（散兵慢慢多起来）→ peak（预兆 3 s 后发一张遭遇卡）→ relax（几乎不刷）→ build-up…
    ///              进 peak 的触发点：第一次开始读某个 relay、精英启动，或者 build-up 拖得太久。
    ///              出 peak：这张卡的敌人清完了、超时，或者 P 太高（紧急退出）。
    ///   散兵预算   Cap = capBase[已切 relay 数] × 状态系数 × 压力系数，与硬上限取小；低于 Cap 就补一小组。
    ///   遭遇卡     peak 的内容。整张卡放得进"硬上限 − 场上已察觉的威胁点"才发；不连发同一张，本局没见过的优先。
    ///
    /// 潜行开场期间冻结（SPEC §4.1 步骤 0）。三个 relay 全部切断之后也停手，直到小队走到撤离信标：
    /// 那时 ExfilController 把它切到防守模式（SPEC §6.7：按时间表的脉冲 + 脉冲之间的散兵，没有 relax）。
    /// 公平规则（SPEC §6.4）：不在小队成员 spawnMinDistance 内刷、优先不在玩家视野内刷；只刷怪，不扣血、不传送。
    /// 每次采样往 Autoplay log 写一行 [DIRECTOR]（格式见 SPEC §6.5），状态切换、发卡、补散兵各写一行。
    ///
    /// 这个物体同时拿着狗 / 无人机 / 枪兵 / 精英四个未激活的模板，刷怪时克隆它们（自检也从这里取模板）。
    /// </summary>
    public class AIDirector : MonoBehaviour
    {
        public enum DirectorState { Frozen, BuildUp, Peak, Relax }

        [Tooltip("数值来源，由 SceneBuilder 赋值；为空时用代码默认值")]
        public CombatConfig config;
        [Tooltip("刷怪点（来自 LevelConfig.enemySpawnPoints）")]
        public Vector3[] spawnPoints = new Vector3[0];
        [Tooltip("未激活的狗模板，刷怪时克隆它")]
        public GameObject dogTemplate;
        [Tooltip("未激活的无人机模板")]
        public GameObject droneTemplate;
        [Tooltip("未激活的精英模板。Director 不刷精英（它是岗位上的脚本事件）；模板放在这里和另外几个一起管，自检从这里克隆")]
        public GameObject eliteTemplate;
        [Tooltip("未激活的枪兵模板")]
        public GameObject gunnerTemplate;

        public static AIDirector Instance { get; private set; }
        /// <summary>预兆开始：(触发它的 relay，不是 relay 触发的为 null；预兆秒数)。</summary>
        public static event System.Action<RelayObjective, float> TellStarted;
        /// <summary>一张遭遇卡落地：(触发它的 relay，可能为 null；这次刷出的数量)。</summary>
        public static event System.Action<RelayObjective, int> WaveSpawned;
        public static event System.Action<DirectorState> StateChanged;

        public DirectorState State { get; private set; } = DirectorState.Frozen;
        /// <summary>进入当前状态多久了。</summary>
        public float StateTime => Time.time - stateStart;
        /// <summary>上一次状态切换的原因（日志和自检用）。</summary>
        public string StateReason { get; private set; } = "";

        /// <summary>压力值和它的四项（都是 0–1），上一次采样的结果。</summary>
        public float P { get; private set; }
        public float PLoss { get; private set; }
        public float PLowAmmo { get; private set; }
        public float PDowned { get; private set; }
        public float PNoSupply { get; private set; }
        /// <summary>散兵的威胁点上限（已经和硬上限取过小）。</summary>
        public float Cap { get; private set; }

        public int PeakCount { get; private set; }
        /// <summary>这次 peak 发的卡的 id；还没发 / 没有卡放得下是空串。</summary>
        public string CurrentCard { get; private set; } = "";
        /// <summary>正在放预兆 / 刚落地的这张卡是不是暗伏（敌人刷出来时还没察觉）。HUD 和音效据此换一套说法。</summary>
        public bool CardIsAmbush { get; private set; }
        /// <summary>本局发过的卡，按先后。</summary>
        public readonly List<string> CardHistory = new List<string>();
        public int TrickleGroups { get; private set; }
        public int DogsSpawned { get; private set; }
        public int DronesSpawned { get; private set; }
        public int GunnersSpawned { get; private set; }
        /// <summary>撤离防守模式（SPEC §6.7）。</summary>
        public bool DefenseMode { get; private set; }
        /// <summary>防守期间真的刷出来了的脉冲数。</summary>
        public int PulsesPlayed { get; private set; }

        /// <summary>预兆还剩多少秒；不在预兆中为 0。</summary>
        public float TellRemaining => Mathf.Max(0f, tellEndTime - Time.time);
        /// <summary>硬上限的倍率：精英在场（已启动、还没退场）时是 eliteCapMultiplier（SPEC §6.2），否则 1。</summary>
        public float CapMultiplier => EliteAI.Engaged != null ? A.eliteCapMultiplier : 1f;
        /// <summary>当前生效的已察觉威胁点硬上限。</summary>
        public int ThreatCap => Mathf.Max(0, Mathf.RoundToInt(A.maxAwareThreat * CapMultiplier));

        AlarmTuning A => config != null ? config.alarm : AlarmTuning.Default;
        DirectorTuning T => config != null ? config.director : DirectorTuning.Default;

        // 三种会被 Director 刷出来的敌人，下面的数组都按这个顺序
        const int Dog = 0, Drone = 1, Gunner = 2;
        static readonly string[] KindNames = { "dogs", "drones", "gunners" };

        struct TriggerInfo
        {
            public string reason;
            public RelayObjective relay;
            public Vector3 focus;
        }

        float stateStart;
        float sampleTimer, checkTimer;
        float tellEndTime;
        float nextGroupTime;
        float supplyTime;
        TriggerInfo? pendingTrigger;

        // 当前这次 peak
        RelayObjective peakRelay;
        Vector3 peakFocus;
        EncounterCard plannedCard;   // 已经抽好、正在放预兆的那张
        bool tellGiven;
        bool cardPlayed;
        bool noFitLogged;
        string lastCard = "";
        readonly List<IEnemy> cardEnemies = new List<IEnemy>();
        // 暗伏卡刷出来、还没醒的敌人。它们不算"已察觉"，但随时会醒，所以算预算时要给它们留着位置
        readonly List<IEnemy> lurkers = new List<IEnemy>();
        string debugForcedCard;
        Vector3[] defensePoints;

        // 压力值的输入
        readonly List<Health> squad = new List<Health>();   // 见过的所有小队成员，阵亡的也留在里面
        readonly List<(float time, float amount)> losses = new List<(float, float)>();
        Weapon playerWeapon;
        Transform player;

        bool debugFrozen;
        bool debugAnyPhase;
        bool trickleEnabled = true;
        int serial;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
            TellStarted = null;
            WaveSpawned = null;
            StateChanged = null;
        }

        void OnEnable()
        {
            Instance = this;
            RelayObjective.AlarmRaised += OnAlarm;
            RelayObjective.Completed += OnRelayCut;
            EliteAI.Woke += OnEliteWoke;
            SupplyCrate.Opened += OnSupply;
            LootCrate.Taken += OnLoot;
        }

        void OnDisable()
        {
            RelayObjective.AlarmRaised -= OnAlarm;
            RelayObjective.Completed -= OnRelayCut;
            EliteAI.Woke -= OnEliteWoke;
            SupplyCrate.Opened -= OnSupply;
            LootCrate.Taken -= OnLoot;
            foreach (var m in squad)
                if (m != null) m.DamagedBy -= OnSquadDamaged;
            if (Instance == this) Instance = null;
        }

        // ---------- 触发点 ----------

        void OnAlarm(RelayObjective relay)
        {
            // 拉响警报本身就结束潜行（哪怕一路没被发现）
            GameState.Instance?.NotifyDetected($"relay {relay.relayId} alarm");
            Trigger($"relay {relay.relayId}", relay, relay.transform.position);
        }

        /// <summary>精英启动。它在场时硬上限只有三成，多半没有卡放得下——这次 peak 的内容就是它（它自己有号角）。</summary>
        void OnEliteWoke(EliteAI elite) => Trigger("elite", null, elite.transform.position);

        void Trigger(string reason, RelayObjective relay, Vector3 focus)
        {
            if (debugFrozen) return;
            pendingTrigger = new TriggerInfo { reason = reason, relay = relay, focus = focus };
        }

        /// <summary>触发这次 peak 的 relay 被切断了，而卡还没发出来：这张卡作废（硬撑着读完是避开这一波的办法）。</summary>
        void OnRelayCut(RelayObjective relay)
        {
            if (State != DirectorState.Peak || cardPlayed || peakRelay != relay) return;
            SetState(DirectorState.Relax, $"relay {relay.relayId} cut before the card");
        }

        void OnSupply(SupplyCrate crate) => supplyTime = Time.time;
        void OnLoot(LootCrate crate) => supplyTime = Time.time;

        // ---------- 主循环 ----------

        void Update()
        {
            var gs = GameState.Instance;
            if (gs == null || debugFrozen) return;

            bool active = gs.CurrentPhase == GameState.Phase.Relay || debugAnyPhase || (DefenseMode && !gs.IsOver);
            if (!active)
            {
                // 潜行开场、三个 relay 切完之后走去信标的那一段、已经结束：都停手
                if (State != DirectorState.Frozen) SetState(DirectorState.Frozen, $"phase {gs.CurrentPhase}");
                pendingTrigger = null;
                return;
            }

            if (State == DirectorState.Frozen) Begin(DefenseMode ? "defense" : "stealth broken");

            float dt = Time.deltaTime;
            sampleTimer -= dt;
            if (sampleTimer <= 0f)
            {
                sampleTimer = T.sampleInterval;
                Sample();
                Cap = ComputeCap(gs);
                LogSample(gs);
            }
            Cap = ComputeCap(gs);

            if (DefenseMode)
            {
                // 防守：一直是 build-up。不接触发点、不自己发起 peak、没有 relax；脉冲由 ExfilController 叫
                pendingTrigger = null;
                checkTimer -= dt;
                if (checkTimer <= 0f)
                {
                    checkTimer = T.checkInterval;
                    TickTrickle(gs);
                }
                return;
            }

            if (pendingTrigger.HasValue)
            {
                var t = pendingTrigger.Value;
                pendingTrigger = null;
                if (State == DirectorState.BuildUp || (State == DirectorState.Relax && StateTime >= T.relaxMinBeforePeak))
                    StartPeak(gs, t);
                else
                    Report($"[DIRECTOR] trigger '{t.reason}' ignored: {State} for {StateTime:F0} s");
            }

            checkTimer -= dt;
            bool check = checkTimer <= 0f;
            if (check) checkTimer = T.checkInterval;

            switch (State)
            {
                case DirectorState.BuildUp:
                    if (StateTime >= T.buildUpMax && P < T.buildUpPeakBelowP)
                        StartPeak(gs, new TriggerInfo { reason = "build-up timeout", focus = PlayerPosition() });
                    break;
                case DirectorState.Peak:
                    TickPeak(gs, check);
                    break;
                case DirectorState.Relax:
                    if ((StateTime >= T.relaxMin && P < T.relaxExitBelowP) || StateTime >= T.relaxMax)
                        SetState(DirectorState.BuildUp, StateTime >= T.relaxMax ? "relax timeout" : "relaxed");
                    break;
            }

            if (check) TickTrickle(gs);
        }

        void Begin(string reason)
        {
            losses.Clear();
            supplyTime = Time.time;
            sampleTimer = 0f;
            checkTimer = T.checkInterval;
            nextGroupTime = Time.time + T.groupCooldown; // 刚打起来的头几秒不补散兵
            // 不动 pendingTrigger：解冻的那一帧可能已经排着一个触发点（读 relay 打破的潜行）
            SetState(DirectorState.BuildUp, reason);
        }

        void SetState(DirectorState next, string reason)
        {
            var prev = State;
            State = next;
            StateReason = reason;
            stateStart = Time.time;
            if (next != DirectorState.Peak)
            {
                tellEndTime = 0f;
                cardEnemies.Clear();
            }
            Report($"[DIRECTOR] {prev} -> {next} ({reason}) P={P:F2}");
            StateChanged?.Invoke(next);
        }

        // ---------- 压力值 ----------

        void TrackSquad()
        {
            foreach (var m in SquadRegistry.Members)
            {
                if (m == null || squad.Contains(m)) continue;
                squad.Add(m);
                m.DamagedBy += OnSquadDamaged;
            }
            if (player == null)
            {
                var go = GameObject.FindGameObjectWithTag("Player");
                if (go != null)
                {
                    player = go.transform;
                    playerWeapon = go.GetComponent<Weapon>();
                }
            }
        }

        void OnSquadDamaged(float lost, GameObject source) => losses.Add((Time.time, lost));

        /// <summary>算一次 P（SPEC §6.1）。</summary>
        void Sample()
        {
            TrackSquad();
            float now = Time.time;
            losses.RemoveAll(l => now - l.time > T.window);

            float lost = 0f;
            foreach (var l in losses) lost += l.amount;
            float fullHP = 0f;
            int members = 0, dead = 0;
            foreach (var m in squad)
            {
                if (m == null) continue;
                members++;
                fullHP += m.maxHP;
                if (m.IsOut) dead++; // 倒地的和阵亡的都算（SPEC §6.1 c 项）
            }

            // a 失血：窗口内掉的血 ÷ (小队满血总和 × lossFullAt)
            PLoss = fullHP > 0f ? Mathf.Clamp01(lost / (fullHP * Mathf.Max(0.01f, T.lossFullAt))) : 0f;

            // b 低弹药：弹药见底的成员 ÷ 带弹药的成员。队友目前弹药无限，所以分母只有玩家一个
            // （SPEC 写的是 ÷ 3；那样在队友不耗弹药时 b 最多 1/3，P 永远到不了紧急退出的 0.8）
            int carriers = 0, low = 0;
            if (playerWeapon != null)
            {
                carriers++;
                float full = playerWeapon.MagSize + playerWeapon.ReserveMax;
                if (playerWeapon.MagAmmo + playerWeapon.Reserve < full * T.lowAmmoBelow) low++;
            }
            PLowAmmo = carriers > 0 ? (float)low / carriers : 0f;

            // c 倒地：倒下的成员 ÷ 小队人数
            PDowned = members > 0 ? (float)dead / members : 0f;

            // d 断补给：距上次拿到补给的秒数 ÷ noSupplySeconds（从 Director 解冻的那一刻算起）
            PNoSupply = Mathf.Clamp01((now - supplyTime) / Mathf.Max(1f, T.noSupplySeconds));

            P = T.weightLoss * PLoss + T.weightLowAmmo * PLowAmmo + T.weightDowned * PDowned + T.weightNoSupply * PNoSupply;
        }

        float ComputeCap(GameState gs)
        {
            int[] table = T.capBase;
            float baseCap = table != null && table.Length > 0 ? table[Mathf.Clamp(gs.RelaysCut, 0, table.Length - 1)] : 6f;
            float stateFactor;
            switch (State)
            {
                case DirectorState.Peak: stateFactor = T.peakFactor; break;
                case DirectorState.Relax: stateFactor = T.relaxFactor; break;
                case DirectorState.BuildUp:
                    stateFactor = Mathf.Lerp(T.buildUpStart, T.buildUpEnd, Mathf.Clamp01(StateTime / Mathf.Max(1f, T.buildUpMax)));
                    break;
                default: stateFactor = 0f; break;
            }
            float pressureFactor = 1f - 0.5f * Mathf.Clamp01((P - 0.5f) / 0.3f);
            return Mathf.Min(baseCap * stateFactor * pressureFactor, ThreatCap);
        }

        void LogSample(GameState gs)
        {
            string flags = (gs.Alert ? "A" : "-") + (gs.Blackout ? "B" : "-") + (gs.ReinforceCancel ? "C" : "-");
            string card = State == DirectorState.Peak && CurrentCard != "" ? CurrentCard : "none";
            Report($"[DIRECTOR] t={Time.time:F0} state={State}({StateTime:F0}s) P={P:F2} (a={PLoss:F2} b={PLowAmmo:F2} c={PDowned:F2} d={PNoSupply:F2}) " +
                   $"cap={Cap:F1} alive={EnemyRegistry.AwareThreatPoints()}/{ThreatCap} flags={flags} card={card}{(DefenseMode ? " mode=defense" : "")}");
        }

        // ---------- peak：预兆 → 遭遇卡 ----------

        void StartPeak(GameState gs, TriggerInfo t)
        {
            PeakCount++;
            peakRelay = t.relay;
            peakFocus = t.focus;
            plannedCard = null;
            tellGiven = false;
            cardPlayed = false;
            noFitLogged = false;
            CurrentCard = "";
            CardIsAmbush = false;
            cardEnemies.Clear();
            SetState(DirectorState.Peak, t.reason);

            // 巡逻变搜索：relay 出事了，附近还没察觉的巡逻单位往那边赶
            if (t.relay != null)
            {
                int investigating = 0;
                foreach (var e in EnemyRegistry.All.ToArray())
                {
                    if (e == null || !e.IsAlive || !e.IsUnaware) continue;
                    if (lurkers.Contains(e)) continue; // 暗伏的不挪窝
                    if (Flat(e.transform.position, t.focus) > A.investigateRadius) continue;
                    e.Investigate(t.focus);
                    investigating++;
                }
                Report($"[DIRECTOR] relay {t.relay.relayId} alarm: {investigating} patrol units investigating");
            }

            PlanCard(gs); // 放得下就立刻开始预兆；放不下的话 TickPeak 里每次检查再试
        }

        void TickPeak(GameState gs, bool check)
        {
            if (!cardPlayed)
            {
                if (plannedCard == null) { if (check) PlanCard(gs); }
                else if (Time.time >= tellEndTime) PlayCard();
            }

            if (cardPlayed && CardCleared()) SetState(DirectorState.Relax, "wave cleared");
            else if (StateTime >= T.peakTimeout) SetState(DirectorState.Relax, "peak timeout");
            else if (P >= T.peakExitAtP) SetState(DirectorState.Relax, "pressure");
        }

        /// <summary>还在潜伏的暗伏敌人合计占多少威胁点（顺手把死了的、已经醒了的从名单里去掉）。</summary>
        public int LurkingThreat()
        {
            int sum = 0;
            for (int i = lurkers.Count - 1; i >= 0; i--)
            {
                var e = lurkers[i];
                if (e == null || (e as Object) == null || !e.IsAlive || !e.IsUnaware) { lurkers.RemoveAt(i); continue; }
                sum += e.ThreatPoints;
            }
            return sum;
        }

        /// <summary>上限 cap 之下还放得进多少威胁点：已察觉的和潜伏着的都占位置。</summary>
        int Room(int cap) => cap - EnemyRegistry.AwareThreatPoints() - LurkingThreat();

        int Threat(EncounterCard c) => c.dogs * A.dogThreat + c.drones * A.droneThreat + c.gunners * A.gunnerThreat;

        /// <summary>
        /// 抽一张现在放得下的卡，并开始它的预兆（SPEC §6.4：每张卡落地前 3 s 都有预兆，给人换弹、站位、扔 EMP 的时间）。
        /// 没有卡放得下就什么都不做——不放空的预兆。
        /// </summary>
        void PlanCard(GameState gs)
        {
            int room = Room(ThreatCap);
            var card = DrawCard(gs, room);
            if (card == null)
            {
                if (!noFitLogged) Report($"[DIRECTOR] no card fits (room {room}, cap {ThreatCap}), waiting");
                noFitLogged = true;
                return;
            }

            plannedCard = card;
            CardIsAmbush = card.unaware;
            if (tellGiven)
            {
                tellEndTime = Time.time; // 这次 peak 已经放过预兆了（上一张没放成）
                return;
            }
            tellGiven = true;
            tellEndTime = Time.time + A.tellSeconds;
            Report($"[DIRECTOR] tell {A.tellSeconds:F0} s ({StateReason})");
            TellStarted?.Invoke(peakRelay, A.tellSeconds);
        }

        void PlayCard()
        {
            var card = plannedCard;
            int room = Room(ThreatCap);
            if (Threat(card) > room)
            {
                plannedCard = null; // 预兆的这几秒里场上变挤了：这张作废，下一次检查重新抽
                return;
            }

            // relay 触发的卡围着 relay 刷；别的触发点围着玩家当时的位置刷
            Vector3 focus = peakRelay != null ? peakFocus : PlayerPosition();
            var want = new[] { card.dogs, card.drones, card.gunners };
            var made = SpawnGroup(want, focus, $"c{PeakCount}", cardEnemies, !card.unaware);
            if (Sum(made) == 0)
            {
                tellEndTime = Time.time + T.checkInterval; // 没有合适的刷怪点：过一会儿再试
                return;
            }

            plannedCard = null;
            cardPlayed = true;
            CurrentCard = card.id;
            lastCard = card.id;
            CardHistory.Add(card.id);
            Report($"[DIRECTOR] card {card.id} ({Threat(card)} pts) spawned {Sum(made)}/{Sum(want)} ({Breakdown(made)}){(card.unaware ? " unaware" : "")}; " +
                   $"alive {EnemyRegistry.AwareThreatPoints()}/{ThreatCap} lurking {LurkingThreat()}");
            WaveSpawned?.Invoke(peakRelay, Sum(made));
        }

        /// <summary>按 SPEC §6.6 的规则抽一张放得下的卡；没有就返回 null。</summary>
        EncounterCard DrawCard(GameState gs, int room, bool allowUnaware = true)
        {
            var cards = T.cards;
            if (cards == null) return null;
            var pool = new List<EncounterCard>();
            var weights = new List<float>();
            float total = 0f;
            foreach (var c in cards)
            {
                if (!CardAllowed(c, gs, room)) continue;
                if (c.unaware && !allowUnaware) continue;
                if (debugForcedCard != null && c.id != debugForcedCard) continue;
                int threat = Threat(c);

                float w = 1f;
                if (!CardHistory.Contains(c.id)) w *= T.unseenBonus;
                if (P < T.lowPressureBelow && threat >= T.bigCardThreat) w *= T.bigCardBonus;
                if (P >= T.highPressureAt && threat <= T.smallCardThreat) w *= T.smallCardBonus;
                if (w <= 0f) continue;
                pool.Add(c);
                weights.Add(w);
                total += w;
            }
            if (pool.Count == 0) return null;

            float r = Random.value * total;
            for (int i = 0; i < pool.Count; i++)
            {
                r -= weights[i];
                if (r <= 0f) return pool[i];
            }
            return pool[pool.Count - 1];
        }

        /// <summary>这张卡现在能不能抽（权重另算）。</summary>
        bool CardAllowed(EncounterCard c, GameState gs, int room)
        {
            if (c == null || string.IsNullOrEmpty(c.id)) return false;
            if (c.blackoutOnly && !gs.Blackout) return false;
            if (c.drones > 0 && !gs.Alert) return false;      // 无人机要 A 切断（alert）之后才有
            int threat = Threat(c);
            if (threat <= 0 || threat > room) return false;   // 整张卡要放得下
            if (c.id == lastCard) return false;               // 不连发同一张
            return true;
        }

        bool CardCleared()
        {
            foreach (var e in cardEnemies)
                if (e != null && (e as Object) != null && e.IsAlive) return false;
            return true;
        }

        // ---------- 散兵 ----------

        /// <summary>场上已察觉的威胁点低于 Cap 就补一小组：狗 2–3 只，或者枪兵 / 无人机 2 个。</summary>
        void TickTrickle(GameState gs)
        {
            if (!trickleEnabled || Time.time < nextGroupTime) return;
            if (P >= T.pauseSpawnsAtP) return;                                   // 小队太狼狈：暂停新增
            // 精英在场：小怪由它自己召唤，Director 不再往上叠散兵。
            // 叠着的时候 bot 的一局精英战打了 222 s、掉血 331、用光了 6 支针（精英的招式 + 它的狗 + 每 12 s 一组散兵）
            if (EliteAI.Engaged != null) return;
            if (State == DirectorState.Peak && plannedCard != null) return;      // 预兆的 3 s 里不刷

            int room = Room(Mathf.FloorToInt(Cap));
            if (room <= 0) return;

            // (种类, 一组最少几个, 最多几个, 权重)
            var options = new List<(int kind, int min, int max, float weight)>();
            if (room >= A.dogThreat * 2) options.Add((Dog, 2, 3, T.trickleDogWeight));
            // 枪兵 / 无人机一组 2 个（v0.9 试玩反馈「再多一些」；原来是 1–2 个）。预算只放得下 1 个时还是只来 1 个
            if (room >= A.gunnerThreat) options.Add((Gunner, 2, 2, T.trickleGunnerWeight));
            if (gs.Alert && room >= A.droneThreat) options.Add((Drone, 2, 2, T.trickleDroneWeight));
            float total = 0f;
            foreach (var o in options) total += Mathf.Max(0f, o.weight);
            if (options.Count == 0 || total <= 0f) return;

            var pick = options[options.Count - 1];
            float r = Random.value * total;
            foreach (var o in options)
            {
                r -= Mathf.Max(0f, o.weight);
                if (r <= 0f) { pick = o; break; }
            }

            int n = Mathf.Min(Random.Range(pick.min, pick.max + 1), room / Cost(pick.kind));
            var want = new int[3];
            want[pick.kind] = n;
            var made = SpawnGroup(want, PlayerPosition(), "t", null, true);
            if (Sum(made) == 0) return;

            TrickleGroups++;
            nextGroupTime = Time.time + T.groupCooldown;
            Report($"[DIRECTOR] trickle +{Sum(made)} {KindNames[pick.kind]} (cap {Cap:F1}, alive {EnemyRegistry.AwareThreatPoints()}/{ThreatCap})");
        }

        // ---------- 刷怪 ----------

        int Cost(int kind) => kind == Dog ? A.dogThreat : kind == Drone ? A.droneThreat : A.gunnerThreat;

        static int Sum(int[] a) => a[Dog] + a[Drone] + a[Gunner];

        static string Breakdown(int[] made) => $"{KindNames[Dog]} {made[Dog]}, {KindNames[Drone]} {made[Drone]}, {KindNames[Gunner]} {made[Gunner]}";

        /// <summary>
        /// 在 focus 附近的刷怪点刷出最多 want[种类] 个敌人。返回每一种实际刷出了几个；into 不为空时把刷出来的敌人记进去。
        /// aware = false（暗伏）：刷出来时还没察觉，面朝 focus 原地潜伏，记进 lurkers 占住预算。
        /// 出场顺序按比例均匀穿插，所以狗、无人机、枪兵是混着来的；每出一个都要在硬上限里放得下。
        /// </summary>
        int[] SpawnGroup(int[] want, Vector3 focus, string tag, List<IEnemy> into, bool aware, Vector3[] candidates = null)
        {
            var made = new int[3];
            // 没指定候选点：平时用关卡的刷怪点，防守期间用三个入口外面的点
            var points = PickSpawnPoints(focus, candidates ?? (DefenseMode && defensePoints != null ? defensePoints : spawnPoints));
            if (points.Count == 0) return made;

            var target = NearestMember(focus);
            int room = Room(ThreatCap);
            int total = Sum(want);
            var taken = new int[3];

            for (int i = 0; i < total; i++)
            {
                int kind = -1;
                float worst = float.NegativeInfinity;
                for (int k = 0; k < 3; k++)
                {
                    if (taken[k] >= want[k]) continue;
                    float owed = want[k] * (i + 1f) / total - taken[k];
                    if (owed > worst) { worst = owed; kind = k; }
                }
                if (kind < 0) break;
                taken[kind]++;

                int cost = Cost(kind);
                if (cost > room) continue;

                // 轮流用不同的刷怪点，敌人才会从多个方向来
                Vector3 point = points[i % points.Count];
                IEnemy spawned = kind == Dog ? SpawnDog(point, focus, target, tag, want[Dog], made[Dog], aware)
                    : kind == Drone ? SpawnDrone(point, focus, target, tag, aware)
                    : SpawnGunner(point, focus, target, tag, aware);
                if (spawned == null) continue;
                if (!aware) lurkers.Add(spawned);
                room -= cost;
                made[kind]++;
                into?.Add(spawned);
            }
            return made;
        }

        /// <summary>刷怪点附近、NavMesh 上、离小队够远的一个落脚点。</summary>
        bool GroundSpawnPosition(Vector3 point, out Vector3 position)
        {
            position = point;
            Vector2 jitter = Random.insideUnitCircle * 2f;
            Vector3 p = point + new Vector3(jitter.x, 0f, jitter.y);
            if (TooCloseToSquad(p)) p = point; // 抖动不能把刷怪位置推进最小距离以内
            if (!NavMesh.SamplePosition(p, out var hit, 4f, NavMesh.AllAreas)) return false;
            if (TooCloseToSquad(hit.position)) return false;
            position = hit.position;
            return true;
        }

        IEnemy SpawnDog(Vector3 point, Vector3 focus, Health target, string tag, int groupSize, int groupIndex, bool aware)
        {
            if (dogTemplate == null || !GroundSpawnPosition(point, out var pos)) return null;

            var go = Instantiate(dogTemplate, pos + Vector3.up * 0.5f, LookAt(pos, focus), transform);
            go.name = $"Dog_dir_{tag}_{serial++}";
            var dog = go.GetComponent<DogAI>();
            dog.config = config;
            dog.groupSize = Mathf.Max(1, groupSize);
            dog.groupIndex = groupIndex;
            dog.patrolWaypoints = new Vector3[0];
            go.SetActive(true);
            if (aware) dog.ForceAware(target, "director");
            DogsSpawned++;
            return dog;
        }

        IEnemy SpawnGunner(Vector3 point, Vector3 focus, Health target, string tag, bool aware)
        {
            if (gunnerTemplate == null || !GroundSpawnPosition(point, out var pos)) return null;

            var go = Instantiate(gunnerTemplate, pos, LookAt(pos, focus), transform);
            go.name = $"Gunner_dir_{tag}_{serial++}";
            var gunner = go.GetComponent<GunnerAI>();
            gunner.config = config;
            gunner.patrolWaypoints = new Vector3[0];
            go.SetActive(true);
            if (aware) gunner.ForceAware(target, "director");
            GunnersSpawned++;
            return gunner;
        }

        /// <summary>无人机从刷怪点的上空飞进来。</summary>
        IEnemy SpawnDrone(Vector3 point, Vector3 focus, Health target, string tag, bool aware)
        {
            if (droneTemplate == null) return null;
            if (TooCloseToSquad(point)) return null;
            var tuning = config != null ? config.drone : DroneTuning.Default;
            Vector3 p = new Vector3(point.x, Random.Range(tuning.orbitHeightMin, tuning.orbitHeightMax), point.z);

            var go = Instantiate(droneTemplate, p, LookAt(p, focus), transform);
            go.name = $"Drone_dir_{tag}_{serial++}";
            var drone = go.GetComponent<DroneAI>();
            drone.config = config;
            drone.patrolWaypoints = new Vector3[0];
            go.SetActive(true);
            if (aware) drone.ForceAware(target, "director");
            DronesSpawned++;
            return drone;
        }

        static Quaternion LookAt(Vector3 from, Vector3 to)
        {
            Vector3 look = to - from;
            look.y = 0f;
            return look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look) : Quaternion.identity;
        }

        /// <summary>
        /// 选刷怪点：离 focus 不太远、离每个小队成员都够远；优先选玩家看不见的，
        /// 实在没有再放宽到看得见的。返回值按离 focus 由近到远排，最多 3 个。
        /// </summary>
        List<Vector3> PickSpawnPoints(Vector3 focus, Vector3[] candidates)
        {
            var hidden = new List<Vector3>();
            var visible = new List<Vector3>();
            var cam = Camera.main;

            foreach (var p in candidates)
            {
                if (Flat(p, focus) > A.spawnMaxDistanceFromRelay) continue;
                if (TooCloseToSquad(p)) continue;
                (SeenByCamera(cam, p) ? visible : hidden).Add(p);
            }

            var result = hidden.Count > 0 ? hidden : visible;
            result.Sort((a, b) => Flat(a, focus).CompareTo(Flat(b, focus)));
            if (result.Count > 3) result.RemoveRange(3, result.Count - 3);
            return result;
        }

        bool TooCloseToSquad(Vector3 p)
        {
            foreach (var m in SquadRegistry.Members)
            {
                if (m == null || m.IsDead) continue;
                if (Flat(p, m.transform.position) < A.spawnMinDistance) return true;
            }
            return false;
        }

        static bool SeenByCamera(Camera cam, Vector3 groundPoint)
        {
            if (cam == null) return false;
            Vector3 p = groundPoint + Vector3.up * 0.5f;
            Vector3 v = cam.WorldToViewportPoint(p);
            if (v.z <= 0f || v.x < 0f || v.x > 1f || v.y < 0f || v.y > 1f) return false;
            // 在画面里，再看有没有被场景挡住
            return !Physics.Linecast(cam.transform.position, p, out var hit, ~0, QueryTriggerInteraction.Ignore)
                   || hit.collider.GetComponentInParent<Health>() != null;
        }

        static Health NearestMember(Vector3 from)
        {
            Health best = null;
            float bestDist = float.MaxValue;
            foreach (var m in SquadRegistry.Members)
            {
                if (m == null || m.IsOut) continue; // 倒地的人不当目标
                float d = Flat(from, m.transform.position);
                if (d < bestDist) { bestDist = d; best = m; }
            }
            return best;
        }

        Vector3 PlayerPosition()
        {
            TrackSquad();
            return player != null ? player.position : transform.position;
        }

        static float Flat(Vector3 a, Vector3 b)
        {
            a.y = 0f; b.y = 0f;
            return Vector3.Distance(a, b);
        }

        static void Report(string line)
        {
            Debug.Log(line);
            AutoPlayBot.Instance?.AppendLine(line);
        }

        // ---------- 撤离防守（SPEC §6.7）----------

        /// <summary>
        /// 进入防守模式（由 ExfilController 在小队到达信标时调用）：relax 禁用，Director 不再自己发起 peak；
        /// 脉冲和终局卡由 ExfilController 按时间表来叫（PlayPulse / PlayFinale）；脉冲之间照常补散兵，P 太高照常暂停。
        /// points = 三个入口外面的全部刷怪点：防守期间的散兵只从这些点进来。
        /// </summary>
        public void BeginDefense(Vector3[] points)
        {
            DefenseMode = true;
            defensePoints = points ?? new Vector3[0];
            pendingTrigger = null;
            plannedCard = null;
            cardPlayed = false;
            tellEndTime = 0f;
            cardEnemies.Clear();
            if (State != DirectorState.Frozen) SetState(DirectorState.BuildUp, "defense");
            nextGroupTime = Time.time + T.groupCooldown;
            Report($"[DIRECTOR] defense mode on ({defensePoints.Length} spawn points): pulses on schedule, trickle between them, no relax");
        }

        public void EndDefense()
        {
            DefenseMode = false;
            defensePoints = null;
        }

        /// <summary>
        /// 一次脉冲：抽一张现在放得下的卡，从 points（被点名的那个入口外面）刷出来。返回刷出了几个。
        /// P 太高（小队太狼狈）或者没有卡放得下时这一波不来，返回 0。预警由 ExfilController 负责，这里没有预兆。
        /// </summary>
        public int PlayPulse(Vector3[] points, Vector3 focus, string label)
        {
            var gs = GameState.Instance;
            if (gs == null) return 0;
            Sample();
            if (P >= T.pauseSpawnsAtP)
            {
                Report($"[DIRECTOR] pulse {label} skipped: P={P:F2}");
                return 0;
            }
            int room = Room(ThreatCap);
            var card = DrawCard(gs, room, false); // 暗伏卡不进脉冲：预警过的一波不能蹲在外面不动
            if (card == null)
            {
                Report($"[DIRECTOR] pulse {label}: no card fits (room {room}, cap {ThreatCap})");
                return 0;
            }
            var want = new[] { card.dogs, card.drones, card.gunners };
            var made = SpawnGroup(want, focus, "p", null, true, points);
            if (Sum(made) == 0)
            {
                Report($"[DIRECTOR] pulse {label}: card {card.id} found no free spawn point");
                return 0;
            }
            CurrentCard = card.id;
            CardIsAmbush = false;
            lastCard = card.id;
            CardHistory.Add(card.id);
            PulsesPlayed++;
            Report($"[DIRECTOR] pulse {label}: card {card.id} ({Threat(card)} pts) spawned {Sum(made)}/{Sum(want)} ({Breakdown(made)}); " +
                   $"alive {EnemyRegistry.AwareThreatPoints()}/{ThreatCap}");
            WaveSpawned?.Invoke(null, Sum(made));
            return Sum(made);
        }

        /// <summary>终局卡（登船窗口里）：狗潮 + 双机俯冲。不看散兵预算和 P，只受硬上限约束——能放下多少放多少。</summary>
        public int PlayFinale(Vector3[] points, Vector3 focus, int dogs, int drones)
        {
            var want = new[] { Mathf.Max(0, dogs), Mathf.Max(0, drones), 0 };
            var made = SpawnGroup(want, focus, "f", null, true, points);
            Report($"[DIRECTOR] finale: spawned {Sum(made)}/{Sum(want)} ({Breakdown(made)}); alive {EnemyRegistry.AwareThreatPoints()}/{ThreatCap}");
            if (Sum(made) == 0) return 0;
            CurrentCard = "finale";
            CardIsAmbush = false;
            CardHistory.Add("finale");
            WaveSpawned?.Invoke(null, Sum(made));
            return Sum(made);
        }

        // ---------- 测试入口 ----------

        /// <summary>测试用：冻住 Director（不采样、不切状态、不刷怪、不接触发点）。自检的其他探针都在冻住的状态下跑。</summary>
        public void DebugFreeze(bool frozen)
        {
            debugFrozen = frozen;
            if (frozen) pendingTrigger = null;
        }

        /// <summary>测试用：从一个干净的 build-up 重新开始（压力清零、发卡记录清空）。trickle = 要不要补散兵。</summary>
        public void DebugRestart(bool trickle)
        {
            trickleEnabled = trickle;
            losses.Clear();
            squad.RemoveAll(m => m == null);
            TrackSquad();
            supplyTime = Time.time;
            pendingTrigger = null;
            CardHistory.Clear();
            lastCard = "";
            CurrentCard = "";
            CardIsAmbush = false;
            cardEnemies.Clear();
            lurkers.Clear();
            Sample();
            SetState(DirectorState.BuildUp, "debug restart");
            sampleTimer = T.sampleInterval;
            checkTimer = 0f;
            nextGroupTime = Time.time;
            if (GameState.Instance != null) Cap = ComputeCap(GameState.Instance);
        }

        /// <summary>测试用：立刻重算一次 P 和 Cap。</summary>
        public void DebugSample()
        {
            Sample();
            if (GameState.Instance != null) Cap = ComputeCap(GameState.Instance);
        }

        /// <summary>测试用：假装已经 seconds 秒没拿到补给了。</summary>
        public void DebugSupplyAge(float seconds) => supplyTime = Time.time - seconds;

        /// <summary>测试用：假装当前状态已经持续了更久（多 seconds 秒）。</summary>
        public void DebugAge(float seconds) => stateStart -= seconds;

        /// <summary>测试用：不管现在是哪个阶段都照常运转（自检跑到后半段时三个 relay 都切完了，阶段已经是撤离）。</summary>
        public void DebugAnyPhase(bool on) => debugAnyPhase = on;

        /// <summary>测试用：接下来只抽这一张卡（规则照旧：不满足条件就抽不出来）。传 null 恢复正常抽卡。</summary>
        public void DebugForceCard(string id) => debugForcedCard = string.IsNullOrEmpty(id) ? null : id;

        /// <summary>测试用：按现在的局面（断电 / alert / 预算 / 上一张），这张卡抽不抽得到。</summary>
        public bool DebugCanDraw(string id)
        {
            var gs = GameState.Instance;
            if (gs == null || T.cards == null) return false;
            int room = Room(ThreatCap);
            foreach (var c in T.cards)
                if (c != null && c.id == id && CardAllowed(c, gs, room)) return true;
            return false;
        }

        /// <summary>测试用：发一个触发点（等同于"进入了某个遭遇区"）。</summary>
        public void DebugTrigger(string reason) => Trigger(reason, null, PlayerPosition());
    }
}
