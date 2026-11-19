using UnityEngine;
using UnityEngine.InputSystem;
using FPSGan.AI;
using FPSGan.Core;
using FPSGan.Director;
using FPSGan.Gameplay;
using FPSGan.Squad;

namespace FPSGan.Objectives
{
    /// <summary>
    /// 撤离防守与终局登船（SPEC §4.2、§4.3、§6.7）。数值在 CombatConfig.exfil；位置来自 LevelConfig（由 SceneBuilder 赋值）。
    ///   Travel    三个 relay 切完之后：走到撤离信标。这一段 Director 停手。
    ///   Prep      小队到了信标：prepSeconds 后开始计时——这几秒就是第一波的预警。Director 切到防守模式。
    ///   Hold      守 holdSeconds 秒。按 pulseTimes 来几次脉冲，每次点名一个入口，提前 pulseWarnSeconds 预警。
    ///             玩家走出信标周围 holdRadius，计时暂停（脉冲也跟着停）。结束前 shipDescendSeconds 撤离船开始降落。
    ///   Boarding  船落地，登船窗口 boardWindowSeconds：Director 发终局卡；站到着陆台上按住 E boardHoldSeconds 登船 = 胜利。
    ///             窗口超时 = 船离开 = 失败。队友的指令自动收回到"跟随"。
    /// 船和着陆台的样子是运行时生成的占位（一个从天上落下来的盒子、一块会亮的圆盘）。
    /// </summary>
    public class ExfilController : MonoBehaviour
    {
        public enum Stage { Idle, Travel, Prep, Hold, Boarding, Done }

        [System.Serializable]
        public struct Entrance
        {
            [Tooltip("\"West\" / \"North\" / \"East\"：HUD 预警和日志里用")]
            public string label;
            public Vector3 position;
            [Tooltip("这个入口外面的刷怪点：点名它的脉冲从这里进来")]
            public Vector3[] spawnPoints;
        }

        /// <summary>结算（SPEC §4.3）。</summary>
        public struct Result
        {
            public float seconds;
            public int matesAlive, matesTotal;
            public int timesDowned;
            public bool eliteKilled;
            public int score;
            public string grade;
        }

        [Tooltip("数值来源，由 SceneBuilder 赋值；为空时用代码默认值")]
        public CombatConfig config;
        public Vector3 beacon;
        public Vector3 landingPad;
        public Entrance[] entrances = new Entrance[0];

        public static ExfilController Instance { get; private set; }
        public static event System.Action<Stage> StageChanged;
        /// <summary>下一波的预警开始：(从哪个入口来, 还有几秒)。</summary>
        public static event System.Action<Entrance, float> PulseWarned;
        /// <summary>一次脉冲到了：(入口, 刷出了几个；0 = 这一波没来)。</summary>
        public static event System.Action<Entrance, int> PulseLanded;
        public static event System.Action<Result> Extracted;

        public Stage Current { get; private set; } = Stage.Idle;
        /// <summary>防守计时：到信标时从 −prepSeconds 开始走，0 起是正式防守，到 holdSeconds 结束。</summary>
        public float HoldTime { get; private set; }
        public float HoldRemaining => Mathf.Max(0f, E.holdSeconds - Mathf.Max(0f, HoldTime));
        public bool PlayerInZone { get; private set; }
        /// <summary>已经到点的脉冲数（包括因为压力太高没来的）。</summary>
        public int PulsesDue { get; private set; }
        public int PulseCount => E.pulseTimes != null ? E.pulseTimes.Length : 0;
        /// <summary>现在是不是在预警下一波；是的话 NextEntrance / NextPulseIn 有效。</summary>
        public bool HasWarning { get; private set; }
        public Entrance NextEntrance { get; private set; }
        public float NextPulseIn { get; private set; }
        /// <summary>撤离船：正在降落 / 已经落地。</summary>
        public bool ShipDescending => Current == Stage.Hold && HoldTime >= E.holdSeconds - E.shipDescendSeconds;
        public bool ShipLanded => Current == Stage.Boarding;
        public float BoardRemaining { get; private set; }
        public float BoardProgress { get; private set; }
        public bool PlayerOnPad { get; private set; }
        public bool FinalePlayed { get; private set; }
        public Result LastResult { get; private set; }
        public bool HasResult { get; private set; }

        /// <summary>bot / 测试用：等同于在着陆台上按住 E。</summary>
        public bool ExternalHold { get; set; }

        ExfilTuning E => config != null ? config.exfil : ExfilTuning.Default;

        Transform player;
        Health playerHealth;
        Downable playerDown;
        bool automated;
        int[] pulseOrder = new int[0];
        int warnedPulse = -1;
        float finaleAt;
        int eliteKills;

        GameObject ship, pad, beaconBeam;
        Light shipLight;
        Renderer padRenderer;
        MaterialPropertyBlock mpb;
        static readonly int EmissiveId = Shader.PropertyToID("_EmissiveColor");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
            StageChanged = null;
            PulseWarned = null;
            PulseLanded = null;
            Extracted = null;
        }

        void Awake() => automated = DevFlags.Automated;

        void OnEnable()
        {
            Instance = this;
            EliteAI.Died += OnEliteDied;
        }

        void OnDisable()
        {
            EliteAI.Died -= OnEliteDied;
            if (Instance == this) Instance = null;
        }

        void OnEliteDied(EliteAI elite) => eliteKills++;

        void Start() => BuildProps();

        void Update()
        {
            var gs = GameState.Instance;
            if (gs == null) return;
            if (gs.IsOver)
            {
                if (Current != Stage.Done) Finish();
                return;
            }
            if (!BindPlayer()) return;
            float dt = Time.deltaTime;

            switch (Current)
            {
                case Stage.Idle:
                    if (gs.CurrentPhase == GameState.Phase.Defense) SetStage(Stage.Travel);
                    break;
                case Stage.Travel:
                    PlayerInZone = InZone();
                    if (PlayerInZone) BeginPrep();
                    break;
                case Stage.Prep:
                case Stage.Hold:
                    TickHold(gs, dt);
                    break;
                case Stage.Boarding:
                    TickBoarding(gs, dt);
                    break;
            }
            UpdateProps();
        }

        bool BindPlayer()
        {
            if (player != null) return true;
            var go = GameObject.FindGameObjectWithTag("Player");
            if (go == null) return false;
            player = go.transform;
            playerHealth = go.GetComponent<Health>();
            playerDown = go.GetComponent<Downable>();
            return true;
        }

        bool InZone() => Flat(player.position, beacon) <= E.holdRadius;

        void SetStage(Stage next)
        {
            if (next == Current) return;
            Current = next;
            Report($"[EXFIL] stage -> {next}");
            StageChanged?.Invoke(next);
        }

        // ---------- 防守 ----------

        void BeginPrep()
        {
            HoldTime = -Mathf.Max(0f, E.prepSeconds);
            PulsesDue = 0;
            warnedPulse = -1;
            HasWarning = false;
            FinalePlayed = false;
            BoardProgress = 0f;

            // 每一波点名哪个入口：打乱一次，轮着来，所以三波是三个不同的入口
            pulseOrder = new int[entrances.Length];
            for (int i = 0; i < pulseOrder.Length; i++) pulseOrder[i] = i;
            for (int i = pulseOrder.Length - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (pulseOrder[i], pulseOrder[j]) = (pulseOrder[j], pulseOrder[i]);
            }

            var all = new System.Collections.Generic.List<Vector3>();
            foreach (var e in entrances)
                if (e.spawnPoints != null) all.AddRange(e.spawnPoints);
            if (AIDirector.Instance != null) AIDirector.Instance.BeginDefense(all.ToArray());
            SetStage(Stage.Prep);
        }

        Entrance EntranceFor(int pulse) =>
            pulseOrder.Length == 0 ? default : entrances[pulseOrder[pulse % pulseOrder.Length]];

        void TickHold(GameState gs, float dt)
        {
            PlayerInZone = InZone();
            if (PlayerInZone) HoldTime += dt; // 走出信标周围：计时暂停
            if (Current == Stage.Prep && HoldTime >= 0f) SetStage(Stage.Hold);

            HasWarning = false;
            if (PulsesDue < PulseCount)
            {
                float inSeconds = E.pulseTimes[PulsesDue] - HoldTime;
                if (inSeconds <= E.pulseWarnSeconds)
                {
                    HasWarning = true;
                    NextEntrance = EntranceFor(PulsesDue);
                    NextPulseIn = Mathf.Max(0f, inSeconds);
                    if (warnedPulse != PulsesDue)
                    {
                        warnedPulse = PulsesDue;
                        Report($"[EXFIL] pulse {PulsesDue + 1}/{PulseCount} warning: {NextEntrance.label} entrance in {NextPulseIn:F0} s");
                        PulseWarned?.Invoke(NextEntrance, NextPulseIn);
                    }
                }
                if (inSeconds <= 0f) PlayPulse();
            }

            if (HoldTime >= E.holdSeconds) BeginBoarding(gs);
        }

        void PlayPulse()
        {
            var entrance = EntranceFor(PulsesDue);
            PulsesDue++;
            HasWarning = false;
            int spawned = 0;
            if (AIDirector.Instance != null && entrance.spawnPoints != null && entrance.spawnPoints.Length > 0)
                spawned = AIDirector.Instance.PlayPulse(entrance.spawnPoints, beacon, entrance.label);
            PulseLanded?.Invoke(entrance, spawned);
        }

        // ---------- 登船 ----------

        void BeginBoarding(GameState gs)
        {
            HasWarning = false;
            BoardRemaining = E.boardWindowSeconds;
            BoardProgress = 0f;
            finaleAt = Time.time + E.finaleDelay;
            gs.SetPhase(GameState.Phase.Boarding);
            SquadOrders.ReturnToFollow(); // 存活的队友跟着走（SPEC §4.2）
            SetStage(Stage.Boarding);
        }

        void TickBoarding(GameState gs, float dt)
        {
            PlayerInZone = InZone();
            if (!FinalePlayed && Time.time >= finaleAt)
            {
                FinalePlayed = true;
                var all = new System.Collections.Generic.List<Vector3>();
                foreach (var e in entrances)
                    if (e.spawnPoints != null) all.AddRange(e.spawnPoints);
                if (AIDirector.Instance != null)
                    AIDirector.Instance.PlayFinale(all.ToArray(), player.position, E.finaleDogs, E.finaleDrones);
            }

            PlayerOnPad = Flat(player.position, landingPad) <= E.boardRadius && (playerHealth == null || !playerHealth.IsOut);
            var kb = automated ? null : Keyboard.current; // 自检 / bot 在跑时不读真实键盘
            bool held = ExternalHold || (kb != null && kb.eKey.isPressed);
            // 正在扶人的时候 E 归扶人用：倒地的队友就躺在着陆台上时，要么先扶，要么走开两步再登船
            if (PlayerOnPad && held && !Downable.PlayerReviving) BoardProgress += dt / Mathf.Max(0.1f, E.boardHoldSeconds);
            else BoardProgress = 0f;
            if (BoardProgress >= 1f)
            {
                Win(gs);
                return;
            }

            BoardRemaining -= dt;
            if (BoardRemaining <= 0f)
            {
                BoardRemaining = 0f;
                Report("[EXFIL] boarding window closed: the ship left");
                gs.Lose("撤离船已离开");
                Finish();
            }
        }

        void Win(GameState gs)
        {
            var r = new Result { seconds = Time.timeSinceLevelLoad, eliteKilled = eliteKills > 0 };
            foreach (var m in SquadMate.All)
            {
                if (m == null) continue;
                r.matesTotal++;
                // 倒在地上没扶起来的 = 丢下了，算阵亡（SPEC §4.2）
                if (m.isActiveAndEnabled && !m.GetComponent<Health>().IsOut) r.matesAlive++;
            }
            r.timesDowned = playerDown != null ? playerDown.TimesDowned : 0;
            r.score = Score(r, E);
            r.grade = Grade(r.score, E);
            LastResult = r;
            HasResult = true;

            Report($"[EXFIL] extracted: grade {r.grade} ({r.score}/10) time={r.seconds:F0} s matesAlive={r.matesAlive}/{r.matesTotal} " +
                   $"timesDowned={r.timesDowned} eliteKilled={r.eliteKilled}");
            gs.Win();
            // 船起飞了：剩下的敌人不再追着结算界面里的人打
            foreach (var e in EnemyRegistry.All.ToArray())
                if (e != null && (e as Object) != null) e.gameObject.SetActive(false);
            Finish();
            Extracted?.Invoke(r);
        }

        /// <summary>SPEC §4.3：队友存活每人 2 分；玩家没倒地 2 分、倒 1 次 1 分；击杀精英 2 分；用时不超过 par 2 分、不超过 1.5 倍 1 分。满分 10。</summary>
        public static int Score(Result r, ExfilTuning t)
        {
            int score = Mathf.Min(2, r.matesAlive) * 2;
            score += r.timesDowned == 0 ? 2 : r.timesDowned == 1 ? 1 : 0;
            if (r.eliteKilled) score += 2;
            score += r.seconds <= t.parSeconds ? 2 : r.seconds <= t.parSeconds * 1.5f ? 1 : 0;
            return score;
        }

        public static string Grade(int score, ExfilTuning t) =>
            score >= t.gradeS ? "S" : score >= t.gradeA ? "A" : score >= t.gradeB ? "B" : "C";

        void Finish()
        {
            HasWarning = false;
            ExternalHold = false;
            if (AIDirector.Instance != null) AIDirector.Instance.EndDefense();
            SetStage(Stage.Done);
        }

        // ---------- 占位表现：着陆台和撤离船 ----------

        void BuildProps()
        {
            mpb = new MaterialPropertyBlock();
            var lit = Shader.Find("HDRP/Lit");

            pad = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pad.name = "LandingPadDisc";
            Destroy(pad.GetComponent<Collider>());
            pad.transform.SetParent(transform, false);
            pad.transform.position = landingPad + Vector3.up * 0.03f;
            pad.transform.localScale = new Vector3(E.boardRadius * 2f, 0.02f, E.boardRadius * 2f);
            padRenderer = pad.GetComponent<MeshRenderer>();
            padRenderer.sharedMaterial = new Material(lit) { hideFlags = HideFlags.DontSave };
            padRenderer.sharedMaterial.SetColor("_BaseColor", new Color(0.16f, 0.2f, 0.18f));
            padRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // 信标的光柱：三个 relay 切完之后亮起来，告诉人往哪走；登船窗口打开后熄灭（那时亮的是着陆台和船）
            beaconBeam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            beaconBeam.name = "BeaconBeam";
            Destroy(beaconBeam.GetComponent<Collider>());
            beaconBeam.transform.SetParent(transform, false);
            beaconBeam.transform.position = beacon + Vector3.up * 21f;
            beaconBeam.transform.localScale = new Vector3(0.22f, 20f, 0.22f);
            var beamRenderer = beaconBeam.GetComponent<MeshRenderer>();
            beamRenderer.sharedMaterial = new Material(lit) { hideFlags = HideFlags.DontSave };
            beamRenderer.sharedMaterial.SetColor("_BaseColor", new Color(0.1f, 0.3f, 0.18f));
            beamRenderer.sharedMaterial.SetColor(EmissiveId, new Color(0.35f, 1f, 0.55f) * 5f);
            beamRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            beaconBeam.SetActive(false);

            ship = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ship.name = "ExfilShip";
            Destroy(ship.GetComponent<Collider>()); // 占位：不挡路、不挡子弹，也不在 NavMesh 上挖洞
            ship.transform.SetParent(transform, false);
            ship.transform.localScale = new Vector3(9f, 2.4f, 5f);
            var shipMat = new Material(lit) { hideFlags = HideFlags.DontSave };
            shipMat.SetColor("_BaseColor", new Color(0.2f, 0.23f, 0.27f));
            ship.GetComponent<MeshRenderer>().sharedMaterial = shipMat;

            var lightGo = new GameObject("ShipLight");
            lightGo.transform.SetParent(ship.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, -0.8f, 0f);
            // 1200 坎德拉、悬停在 4.5 m：着陆台上约 80 lux（月光的 10 倍），是整张图上最亮的一块地
            shipLight = HdLight.Add(lightGo, LightType.Point, 1200f, new Color(0.75f, 1f, 0.85f), 22f);
            ship.SetActive(false);
        }

        const float ShipHoverHeight = 4.5f;   // 落地后船底离地 3 m 多：人从下面走上着陆台
        const float ShipStartHeight = 45f;

        void UpdateProps()
        {
            if (ship == null) return;
            bool beamOn = Current == Stage.Travel || Current == Stage.Prep || Current == Stage.Hold;
            if (beaconBeam != null && beaconBeam.activeSelf != beamOn) beaconBeam.SetActive(beamOn);
            bool visible = ShipDescending || Current == Stage.Boarding;
            if (ship.activeSelf != visible) ship.SetActive(visible);
            if (visible)
            {
                float t = Current == Stage.Boarding ? 1f
                    : Mathf.Clamp01((HoldTime - (E.holdSeconds - E.shipDescendSeconds)) / Mathf.Max(0.1f, E.shipDescendSeconds));
                ship.transform.position = landingPad + Vector3.up * Mathf.Lerp(ShipStartHeight, ShipHoverHeight, Mathf.SmoothStep(0f, 1f, t));
            }

            // 着陆台：登船窗口打开后亮起来，快超时的时候闪
            Color glow = Color.black;
            if (Current == Stage.Boarding)
            {
                float pulse = BoardRemaining < 6f ? 0.5f + 0.5f * Mathf.Sin(Time.time * 12f) : 1f;
                glow = new Color(0.3f, 1f, 0.5f) * (6f * pulse + 1f);
            }
            padRenderer.GetPropertyBlock(mpb);
            mpb.SetColor(EmissiveId, glow);
            padRenderer.SetPropertyBlock(mpb);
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

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.4f, 1f, 0.6f);
            Gizmos.DrawWireSphere(beacon, config != null ? config.exfil.holdRadius : 14f);
            Gizmos.DrawWireSphere(landingPad, config != null ? config.exfil.boardRadius : 4f);
            Gizmos.color = new Color(1f, 0.3f, 0.3f);
            foreach (var e in entrances)
                if (e.spawnPoints != null)
                    foreach (var p in e.spawnPoints) Gizmos.DrawLine(e.position + Vector3.up, p + Vector3.up);
        }

        // ---------- 测试入口 ----------

        /// <summary>
        /// 测试用：把防守计时直接拨到 holdTime。skipPulses = 被跳过去的那几波算作已经来过（不真的刷）；
        /// false 的话它们会在接下来的几帧里一波一波补出来。
        /// </summary>
        public void DebugJump(float holdTime, bool skipPulses)
        {
            HoldTime = holdTime;
            if (!skipPulses) return;
            while (PulsesDue < PulseCount && E.pulseTimes[PulsesDue] <= holdTime) PulsesDue++;
        }

        /// <summary>测试用：登船窗口只剩 seconds 秒。</summary>
        public void DebugSetBoardRemaining(float seconds) => BoardRemaining = seconds;

        /// <summary>测试用：回到"还没走到信标"的状态，好在同一局里再走一遍（配合 GameState.DebugReopen）。</summary>
        public void DebugReset()
        {
            if (AIDirector.Instance != null) AIDirector.Instance.EndDefense();
            HoldTime = 0f;
            PulsesDue = 0;
            warnedPulse = -1;
            HasWarning = false;
            FinalePlayed = false;
            BoardProgress = 0f;
            BoardRemaining = 0f;
            ExternalHold = false;
            HasResult = false;
            SetStage(Stage.Travel);
        }
    }
}
