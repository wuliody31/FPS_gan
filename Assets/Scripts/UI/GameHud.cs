using System.Collections.Generic;
using UnityEngine;
using FPSGan.AI;
using FPSGan.Core;
using FPSGan.Director;
using FPSGan.Gameplay;
using FPSGan.Objectives;
using FPSGan.Squad;

namespace FPSGan.UI
{
    /// <summary>
    /// 占位 HUD（IMGUI）：准星与击中标记、血量 / 治疗针 / 弹药、任务目标与 relay 方位、
    /// 警觉度与威胁方向、受伤方向与低血量、警报倒计时、各种按键提示、失败界面。
    ///
    /// 所有坐标按 1080 高的虚拟屏幕写，再整体缩放，所以任何分辨率下大小一致。
    /// 正式 UI 在 M3 换成 UI Toolkit；这里只求信息齐全、读得清。
    /// </summary>
    public class GameHud : MonoBehaviour
    {
        const float VH = 1080f;

        GameObject player;
        Weapon weapon;
        Health hp;
        StimPack stim;
        GrenadeThrower grenades;
        BlinkThrower blink;
        MeleeSlam melee;
        PlayerMotor motor;
        Flashlight flashlight;
        Camera cam;
        CombatFeedback feedback;
        readonly List<SquadMate> mates = new List<SquadMate>();
        CommandWheel wheel;
        Downable playerDown;
        MateAid aid;

        Texture2D pixel;
        Texture2D vignette;
        readonly Dictionary<int, GUIStyle> styles = new Dictionary<int, GUIStyle>();

        struct DamagePing
        {
            public Vector3 from;
            public float time;
        }

        readonly List<DamagePing> pings = new List<DamagePing>();
        float damageFlash;
        float exposedFlashUntil;
        float waveBannerUntil;
        int waveBannerCount;
        bool waveBannerAmbush;
        float blinkFlashUntil;
        float blinkFizzleUntil;
        float interruptedUntil;
        float orderBannerUntil;
        float airdropBannerUntil;
        string airdropBanner = "";
        string orderBanner = "";
        int ordersSeen;
        float fps;
        float vw; // 虚拟屏幕宽度

        void OnEnable()
        {
            AIDirector.WaveSpawned += OnWaveSpawned;
            RelayObjective.Interrupted += OnInterrupted;
            BlinkThrower.Blinked += OnBlinked;
            BlinkThrower.Fizzled += OnBlinkFizzled;
            AirDrop.Called += OnAirdropCalled;
            AirDrop.Taken += OnAirdropTaken;
            SquadOrders.Changed += OnSquadOrder;
            LastBullet.Started += OnLastBulletStarted;
            LastBullet.Resolved += OnLastBulletResolved;
            LastBullet.Cancelled += OnLastBulletCancelled;
        }

        void OnDisable()
        {
            LastBullet.Started -= OnLastBulletStarted;
            LastBullet.Resolved -= OnLastBulletResolved;
            LastBullet.Cancelled -= OnLastBulletCancelled;
            AIDirector.WaveSpawned -= OnWaveSpawned;
            RelayObjective.Interrupted -= OnInterrupted;
            BlinkThrower.Blinked -= OnBlinked;
            BlinkThrower.Fizzled -= OnBlinkFizzled;
            AirDrop.Called -= OnAirdropCalled;
            AirDrop.Taken -= OnAirdropTaken;
            SquadOrders.Changed -= OnSquadOrder;
            if (hp != null) hp.DamagedFrom -= OnDamaged;
            if (GameState.Instance != null) GameState.Instance.PhaseChanged -= OnPhase;
        }

        void Start()
        {
            pixel = new Texture2D(1, 1) { hideFlags = HideFlags.DontSave };
            pixel.SetPixel(0, 0, Color.white);
            pixel.Apply();

            // 径向渐变：中心透明、边缘不透明，用来画受伤红晕
            const int n = 96;
            vignette = new Texture2D(n, n, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float a = Mathf.SmoothStep(0.45f, 1.25f, Mathf.Sqrt(dx * dx + dy * dy));
                vignette.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            vignette.Apply();

            if (GameState.Instance != null) GameState.Instance.PhaseChanged += OnPhase;
        }

        void Update()
        {
            if (player == null) Bind();
            damageFlash = Mathf.MoveTowards(damageFlash, 0f, Time.deltaTime * 1.6f);
            fps = Mathf.Lerp(fps, 1f / Mathf.Max(0.0001f, Time.unscaledDeltaTime), 0.05f);
            for (int i = pings.Count - 1; i >= 0; i--)
                if (Time.time - pings[i].time > 1.4f) pings.RemoveAt(i);
        }

        void Bind()
        {
            player = GameObject.FindGameObjectWithTag("Player");
            if (player == null) return;
            weapon = player.GetComponent<Weapon>();
            hp = player.GetComponent<Health>();
            stim = player.GetComponent<StimPack>();
            grenades = player.GetComponent<GrenadeThrower>();
            blink = player.GetComponent<BlinkThrower>();
            melee = player.GetComponent<MeleeSlam>();
            motor = player.GetComponent<PlayerMotor>();
            flashlight = player.GetComponent<Flashlight>();
            cam = weapon != null ? weapon.cam : Camera.main;
            feedback = FindFirstObjectByType<CombatFeedback>();
            mates.Clear();
            mates.AddRange(FindObjectsByType<SquadMate>(FindObjectsInactive.Include, FindObjectsSortMode.None));
            mates.Sort((a, b) => a.role.CompareTo(b.role)); // 突击位在上，支援位在下
            wheel = player.GetComponent<CommandWheel>();
            playerDown = player.GetComponent<Downable>();
            aid = player.GetComponent<MateAid>();
            if (hp != null) hp.DamagedFrom += OnDamaged;
        }

        void OnDamaged(float amount, Vector3 from)
        {
            damageFlash = Mathf.Clamp01(damageFlash + amount / 40f);
            pings.Add(new DamagePing { from = from, time = Time.time });
        }

        void OnPhase(GameState.Phase phase)
        {
            if (phase == GameState.Phase.Relay && GameState.Instance.StealthBrokenTime >= 0f)
                exposedFlashUntil = Time.time + 3f;
        }

        void OnWaveSpawned(RelayObjective relay, int count)
        {
            waveBannerAmbush = AIDirector.Instance != null && AIDirector.Instance.CardIsAmbush;
            waveBannerUntil = Time.time + (waveBannerAmbush ? 4f : 2.5f);
            waveBannerCount = count;
        }

        void OnInterrupted(RelayObjective relay) => interruptedUntil = Time.time + 1f;

        SquadTuning SQ => weapon != null && weapon.config != null ? weapon.config.squad : SquadTuning.Default;
        MateTuning MT => weapon != null && weapon.config != null ? weapon.config.mate : MateTuning.Default;

        /// <summary>
        /// 指令变了：屏幕下方写 3 秒"现在是哪条指令、队友会怎么做"——既是"收到了"的回执，也是这个模式的规则。
        /// 不是玩家下的（集火到时间、relay 切断、登船窗口打开）标"自动"。
        /// </summary>
        void OnSquadOrder(SquadOrder order)
        {
            bool byPlayer = SquadOrders.Issued != ordersSeen;
            ordersSeen = SquadOrders.Issued;
            orderBanner = $"{(byPlayer ? "指令" : "指令（自动）")}：{OrderTitle(order)} — {OrderEffect(order)}";
            orderBannerUntil = Time.time + 3f;
        }

        /// <summary>一句话：下了这条指令之后队友马上会做什么。</summary>
        string OrderEffect(SquadOrder order)
        {
            switch (order)
            {
                case SquadOrder.Hold: return $"队友去守准星指的位置，到位后追击不离开那里 {SQ.holdLeash:F0} 米";
                case SquadOrder.Focus: return $"队友集中打你点名的敌人 {SQ.focusSeconds:F0} 秒";
                case SquadOrder.Assist: return "队友过来帮你读条，期间不开火";
                case SquadOrder.Protect: return $"队友守在你身边 {SQ.protectRadius:F0} 米内，只清小怪，不打精英";
                default: return $"队友待在你身边 {SQ.followRadius:F0} 米内，交战时也不出这个圈";
            }
        }

        void OnAirdropCalled(AirDrop d)
        {
            airdropBanner = $"空投正在落下：{d.Title} — 跟着青色光柱走";
            airdropBannerUntil = Time.time + 4f;
        }

        void OnAirdropTaken(AirDrop d)
        {
            airdropBanner = $"拿到 {d.Title} ×{d.Payload.ammo} — 数字键换枪（[1] 步枪），打完自动换回步枪";
            airdropBannerUntil = Time.time + 5f;
        }

        /// <summary>空投（SPEC §5.6）：下落中和落地之后的箱子各挂一个带距离的标记；呼叫和拿到的时候屏幕上方写一行。</summary>
        void DrawAirdrops(float scale)
        {
            var cyan = new Color(0.45f, 0.95f, 1f);
            foreach (var d in AirDrop.All)
            {
                if (d == null || d.Used) continue;
                WorldMarker(d.GroundPoint + Vector3.up * 1.2f, d.HasLanded ? $"空投 {d.Title}" : $"空投 {Mathf.CeilToInt(d.FallRemaining)} 秒后落地", cyan, scale);
            }
            if (Time.time < airdropBannerUntil)
            {
                float fade = Mathf.Clamp01((airdropBannerUntil - Time.time) / 0.5f);
                Label(new Rect(0f, 196f, vw, 30f), airdropBanner, 24, new Color(cyan.r, cyan.g, cyan.b, fade), TextAnchor.UpperCenter);
            }
        }

        const float BlinkFlashTime = 0.35f;
        void OnBlinked(Vector3 from, Vector3 to) => blinkFlashUntil = Time.time + BlinkFlashTime;
        void OnBlinkFizzled(Vector3 at) => blinkFizzleUntil = Time.time + 2.5f;

        // ---------- 绘制 ----------

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || pixel == null) return;
            var gs = GameState.Instance;
            if (gs == null || player == null || cam == null) return;

            float s = Screen.height / VH;
            vw = Screen.width / s;
            var saved = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));

            DrawAimVignette();
            DrawDamage();
            DrawBlink();
            if (gs.CurrentPhase != GameState.Phase.Lost)
            {
                DrawRelayMarkers(gs, s);
                DrawExfil(gs, s);
                DrawAirdrops(s);
                DrawDowned(s);
                DrawAwareness(gs);
                DrawCrosshair();
                DrawVitals();
                DrawAmmo();
                DrawPrompts(gs);
                DrawWheel();
                DrawAlarm();
                DrawDroneWarning();
                DrawElite();
                DrawLastBullet();
            }
            DrawObjective(gs);
            DrawEndScreens(gs);

            Label(new Rect(vw - 170f, 14f, 150f, 26f), $"{fps:F0} fps", 18, new Color(1f, 1f, 1f, 0.45f), TextAnchor.UpperRight);
            DrawSensitivity();

            GUI.matrix = saved;
            GUI.color = Color.white;
        }

        /// <summary>
        /// 鼠标灵敏度（v0.9.7）：右上角常驻一行小字（现在是多少、按什么键调）；刚调过的 2.5 秒里在右下角（弹药数的上面）亮出调节条——
        /// 一条从下限到上限的刻度、当前的位置、两头的数，玩家看得见自己在范围里的哪儿。
        /// </summary>
        void DrawSensitivity()
        {
            var pt = weapon != null && weapon.config != null ? weapon.config.player : PlayerTuning.Default;
            float value = LookSettings.Multiplier(pt);
            Label(new Rect(vw - 330f, 72f, 310f, 22f), $"灵敏度 {value:F1}×   [ [ ] 降   [ ] ] 升", 15, new Color(1f, 1f, 1f, 0.38f), TextAnchor.UpperRight);

            float age = Time.unscaledTime - LookSettings.ChangedAt;
            if (age > 2.5f) return;
            float alpha = Mathf.Clamp01((2.5f - age) / 0.5f);
            const float w = 420f, h = 10f;
            float x = vw - 60f - w, y = VH - 250f;   // 右下角、弹药数的上面：屏幕上方和正下方那几行是预警横幅、指令回执和血条那一排的位置
            float t = Mathf.InverseLerp(pt.sensitivityMin, pt.sensitivityMax, value);
            Box(new Rect(x - 16f, y - 44f, w + 32f, 92f), new Color(0f, 0f, 0f, 0.55f * alpha));
            Label(new Rect(x, y - 38f, w, 28f), $"鼠标灵敏度  {value:F1}×", 22, new Color(1f, 1f, 1f, alpha), TextAnchor.UpperCenter);
            Box(new Rect(x, y, w, h), new Color(1f, 1f, 1f, 0.18f * alpha));
            Box(new Rect(x, y, w * t, h), new Color(0.35f, 0.85f, 1f, 0.9f * alpha));
            Box(new Rect(x + w * t - 3f, y - 5f, 6f, h + 10f), new Color(1f, 1f, 1f, alpha));
            // 基准值（1×）的位置：一道细线
            float one = Mathf.InverseLerp(pt.sensitivityMin, pt.sensitivityMax, 1f);
            Box(new Rect(x + w * one - 1f, y - 3f, 2f, h + 6f), new Color(1f, 1f, 1f, 0.5f * alpha));
            var dim = new Color(1f, 1f, 1f, 0.7f * alpha);
            Label(new Rect(x, y + 16f, 120f, 22f), $"{pt.sensitivityMin:F1}×  [ [ ]", 16, dim, TextAnchor.UpperLeft);
            Label(new Rect(x + w - 120f, y + 16f, 120f, 22f), $"[ ] ]  {pt.sensitivityMax:F1}×", 16, dim, TextAnchor.UpperRight);
            Label(new Rect(x, y + 16f, w, 22f), "[ \\ ] 回到 1.0×", 16, dim, TextAnchor.UpperCenter);
        }

        /// <summary>开镜时压暗画面四周，把注意力收到中间。</summary>
        void DrawAimVignette()
        {
            if (weapon == null || weapon.AimBlend <= 0.01f) return;
            GUI.color = new Color(0f, 0f, 0f, 0.5f * weapon.AimBlend);
            GUI.DrawTexture(new Rect(0f, 0f, vw, VH), vignette, ScaleMode.StretchToFill);
        }

        /// <summary>瞬移信标：传送的那一下画面四周闪一圈紫光；落点站不了人时说一声"已返还"。</summary>
        void DrawBlink()
        {
            if (Time.time < blinkFlashUntil)
            {
                GUI.color = new Color(0.7f, 0.45f, 1f, 0.75f * (blinkFlashUntil - Time.time) / BlinkFlashTime);
                GUI.DrawTexture(new Rect(0f, 0f, vw, VH), vignette, ScaleMode.StretchToFill);
            }
            if (Time.time < blinkFizzleUntil)
                Label(new Rect(0f, VH * 0.6f, vw, 30f), "瞬移信标：落点站不了人 — 已返还", 22, new Color(0.85f, 0.7f, 1f), TextAnchor.UpperCenter);
        }

        void DrawCrosshair()
        {
            if (weapon == null) return;
            float cx = vw * 0.5f, cy = VH * 0.5f;

            // 准星张开的程度就是当前散布：屏幕上的像素数 = tan(散布角) / tan(半视野) × 半屏高
            float halfFov = cam.fieldOfView * 0.5f * Mathf.Deg2Rad;
            float gap = Mathf.Max(3f, Mathf.Tan(weapon.CurrentSpreadDeg * Mathf.Deg2Rad) / Mathf.Tan(halfFov) * VH * 0.5f);
            float aim = weapon.AimBlend;
            float ready = weapon.IsReloading || weapon.Suppressed ? 0.35f : 1f;

            // 腰射：四段线；开镜时淡出，换成准镜里的红点 + 一圈表示当前散布的短线
            var c = new Color(1f, 1f, 1f, 0.9f * ready * (1f - aim));
            if (c.a > 0.01f)
            {
                Box(new Rect(cx - gap - 9f, cy - 1f, 9f, 2f), c);
                Box(new Rect(cx + gap, cy - 1f, 9f, 2f), c);
                Box(new Rect(cx - 1f, cy - gap - 9f, 2f, 9f), c);
                Box(new Rect(cx - 1f, cy + gap, 2f, 9f), c);
                Box(new Rect(cx - 1f, cy - 1f, 2f, 2f), c);
            }
            if (aim > 0.01f)
            {
                var dot = new Color(1f, 0.16f, 0.1f, aim * ready);
                Box(new Rect(cx - 3f, cy - 3f, 6f, 6f), dot);
                var tick = new Color(1f, 0.16f, 0.1f, 0.55f * aim * ready);
                Box(new Rect(cx - gap - 5f, cy - 1f, 5f, 2f), tick);
                Box(new Rect(cx + gap, cy - 1f, 5f, 2f), tick);
                Box(new Rect(cx - 1f, cy + gap, 2f, 5f), tick);
            }

            if (feedback != null && feedback.HitMarker01 > 0f)
            {
                var hc = feedback.LastHitKill ? new Color(1f, 0.3f, 0.25f) : Color.white;
                hc.a = feedback.HitMarker01;
                float r = feedback.LastHitKill ? 16f : 12f;
                Rotated(new Rect(cx - r, cy - 1.5f, r * 2f, 3f), 45f, new Vector2(cx, cy), hc);
                Rotated(new Rect(cx - r, cy - 1.5f, r * 2f, 3f), -45f, new Vector2(cx, cy), hc);
            }
        }

        void DrawVitals()
        {
            if (hp == null) return;
            float x = 60f, y = VH - 96f, w = 380f, h = 22f;
            float t = hp.Normalized;
            var col = t > 0.6f ? new Color(0.35f, 0.9f, 0.45f) : t > 0.35f ? new Color(1f, 0.8f, 0.2f) : new Color(1f, 0.25f, 0.2f);
            if (t <= 0.35f) col.a = 0.65f + 0.35f * Mathf.Sin(Time.time * 9f);

            Box(new Rect(x - 3f, y - 3f, w + 6f, h + 6f), new Color(0f, 0f, 0f, 0.55f));
            Box(new Rect(x, y, w * t, h), col);
            Label(new Rect(x, y - 38f, 200f, 34f), $"{Mathf.CeilToInt(hp.currentHP)}", 30, Color.white, TextAnchor.LowerLeft);

            if (stim != null)
            {
                var sc = stim.Count > 0 ? Color.white : new Color(1f, 1f, 1f, 0.4f);
                Label(new Rect(x + 120f, y - 34f, 300f, 28f), $"治疗针 ×{stim.Count}   [H]", 20, sc, TextAnchor.LowerLeft);
                if (grenades != null)
                {
                    var gc = grenades.Count > 0 ? new Color(0.55f, 0.85f, 1f) : new Color(1f, 1f, 1f, 0.4f);
                    string raising = grenades.IsRaising ? "  投掷中…" : "";
                    Label(new Rect(x + 330f, y - 34f, 300f, 28f), $"EMP ×{grenades.Count}   [G]{raising}", 20, gc, TextAnchor.LowerLeft);
                }
                if (blink != null)
                {
                    var bc = blink.Count > 0 || blink.InFlight ? new Color(0.8f, 0.62f, 1f) : new Color(1f, 1f, 1f, 0.4f);
                    string state = blink.IsRaising ? "  投掷中…" : blink.InFlight ? "  飞行中…" : "";
                    Label(new Rect(x + 570f, y - 34f, 300f, 28f), $"瞬移 ×{blink.Count}   [T]{state}", 20, bc, TextAnchor.LowerLeft);
                }
                if (flashlight != null)
                {
                    var fc = flashlight.IsOn ? new Color(1f, 0.92f, 0.6f) : new Color(1f, 1f, 1f, 0.55f);
                    Label(new Rect(x + 820f, y - 34f, 300f, 28f), flashlight.IsOn ? "手电 开   [L]" : "手电 关   [L]", 20, fc, TextAnchor.LowerLeft);
                }
                if (stim.IsUsing)
                {
                    Box(new Rect(x - 3f, y - 66f, w + 6f, 14f), new Color(0f, 0f, 0f, 0.55f));
                    Box(new Rect(x, y - 63f, w * stim.Progress, 8f), new Color(0.4f, 0.9f, 1f));
                    Label(new Rect(x, y - 96f, w, 26f), "注射中…不能开火", 20, new Color(0.6f, 0.95f, 1f), TextAnchor.LowerLeft);
                }
            }

            // 队友：一人一行（角色、状态、血条），下面是小队当前的指令
            float my = 60f;
            bool anyMate = false;
            foreach (var m in mates)
            {
                if (m == null || !m.gameObject.activeInHierarchy) continue;
                anyMate = true;
                var mh = m.GetComponent<Health>();
                string state = mh.IsDead ? "阵亡" : MateStateName(m);
                Label(new Rect(x, my, 360f, 24f), $"{m.RoleName}  {state}", 18, mh.IsOut ? new Color(1f, 0.4f, 0.35f) : Color.white, TextAnchor.UpperLeft);
                Box(new Rect(x - 2f, my + 28f, 204f, 10f), new Color(0f, 0f, 0f, 0.55f));
                Box(new Rect(x, my + 30f, 200f * mh.Normalized, 6f), new Color(0.4f, 0.85f, 0.5f));
                my += 46f;
            }
            if (anyMate && wheel != null)
            {
                var oc = SquadOrders.Current == SquadOrder.Follow ? new Color(1f, 1f, 1f, 0.7f) : new Color(1f, 0.85f, 0.4f);
                Label(new Rect(x, my + 2f, 560f, 24f), $"指令：{OrderStatus()}   [Q] 轮盘 / [Z] [X] [C] [V] [B]", 18, oc, TextAnchor.UpperLeft);
            }
        }

        /// <summary>
        /// 倒地（SPEC §5.5）。自己倒地：屏幕中间写流血还剩几秒、有没有人在扶、没人能救时的判负倒计时。
        /// 队友倒地：在他身上（或者屏幕边缘）挂一个标记，写流血秒数和距离——要不要去救，得先知道他在哪、还剩多久。
        /// </summary>
        void DrawDowned(float scale)
        {
            if (playerDown != null && playerDown.IsDowned)
            {
                var red = new Color(1f, 0.35f, 0.3f, 0.85f + 0.15f * Mathf.Sin(Time.time * 8f));
                Label(new Rect(0f, VH * 0.4f, vw, 50f), $"你倒下了 — 流血 {Mathf.CeilToInt(playerDown.BleedRemaining)} s", 38, red, TextAnchor.UpperCenter);
                if (playerDown.BeingRevived)
                {
                    Label(new Rect(0f, VH * 0.4f + 56f, vw, 30f), "队友正在扶你…", 24, new Color(0.6f, 1f, 0.65f), TextAnchor.UpperCenter);
                    Bar(VH * 0.4f + 92f, playerDown.ReviveProgress, new Color(0.6f, 1f, 0.65f));
                }
                else if (playerDown.HopelessRemaining >= 0f)
                    Label(new Rect(0f, VH * 0.4f + 56f, vw, 30f), $"没有人能来救你 — {playerDown.HopelessRemaining:F1} s 后任务失败", 24, red, TextAnchor.UpperCenter);
                else
                    Label(new Rect(0f, VH * 0.4f + 56f, vw, 30f), "只能爬行 — 等队友来扶", 24, new Color(1f, 1f, 1f, 0.8f), TextAnchor.UpperCenter);
            }

            foreach (var d in Downable.All)
            {
                if (d == null || !d.IsDowned || d.IsPlayer) continue;
                Vector3 sp = cam.WorldToScreenPoint(d.transform.position + Vector3.up * 1.2f);
                float x = sp.x / scale, y = (Screen.height - sp.y) / scale;
                bool behind = sp.z <= 0f;
                if (behind) { x = vw - x; y = VH - y; }
                const float m = 90f;
                if (behind || x < m || x > vw - m || y < m || y > VH - m)
                {
                    // 不在画面里：压到屏幕边缘
                    Vector2 c = new Vector2(vw * 0.5f, VH * 0.5f);
                    Vector2 dir = new Vector2(x, y) - c;
                    if (dir.sqrMagnitude < 1f) dir = Vector2.down;
                    dir.Normalize();
                    float kx = dir.x != 0f ? (vw * 0.5f - m) / Mathf.Abs(dir.x) : float.MaxValue;
                    float ky = dir.y != 0f ? (VH * 0.5f - m) / Mathf.Abs(dir.y) : float.MaxValue;
                    Vector2 p = c + dir * Mathf.Min(kx, ky);
                    x = p.x; y = p.y;
                }
                var col = new Color(1f, 0.3f, 0.25f, 0.9f);
                Box(new Rect(x - 9f, y - 3f, 18f, 6f), col);
                Box(new Rect(x - 3f, y - 9f, 6f, 18f), col);
                float dist = Vector3.Distance(player.transform.position, d.transform.position);
                var mate = d.GetComponent<SquadMate>();
                string who = mate != null ? mate.RoleName : d.name;
                string what = d.BeingRevived ? $"扶起中 {d.ReviveProgress * 100f:F0}%" : $"倒地 {Mathf.CeilToInt(d.BleedRemaining)} s";
                Label(new Rect(x - 120f, y - 38f, 240f, 24f), $"{who} {what}  {dist:F0} m", 18, col, TextAnchor.LowerCenter);
            }
        }

        static string MateStateName(SquadMate m)
        {
            switch (m.State)
            {
                case SquadMate.MateState.Combat: return "交战";
                case SquadMate.MateState.Hold: return m.AtPost ? "坚守" : "前往坚守点";
                case SquadMate.MateState.Cover: return m.AtPost ? "掩护" : "前往掩护位";
                case SquadMate.MateState.Assist: return m.AtPost ? "协助读条" : "前往中继器";
                case SquadMate.MateState.Revive: return "扶人";
                case SquadMate.MateState.Downed: return "倒地";
                case SquadMate.MateState.Rally: return "归队";
                case SquadMate.MateState.Protect: return "保护";
                default: return "跟随";
            }
        }

        static string OrderTitle(SquadOrder order)
        {
            switch (order)
            {
                case SquadOrder.Hold: return "坚守";
                case SquadOrder.Focus: return "集火";
                case SquadOrder.Assist: return "协助";
                case SquadOrder.Protect: return "保护";
                default: return "跟随";
            }
        }

        string OrderStatus()
        {
            if (SquadOrders.Current != SquadOrder.Focus) return OrderTitle(SquadOrders.Current);
            // 集火只对够得着的人有用（射程 × 1.3 内）：两个人都够不着就写出来，不然看着像指令没生效
            bool engaged = false;
            foreach (var m in mates)
                if (m != null && m.isActiveAndEnabled && ReferenceEquals(m.Target, SquadOrders.FocusTarget)) engaged = true;
            return $"集火 {Mathf.CeilToInt(SquadOrders.FocusRemaining)} s{(engaged ? "" : "（目标太远，队友够不着）")}";
        }

        /// <summary>
        /// 指令轮盘（按住 Q）：上 集火 / 右 坚守 / 下 跟随 / 左 协助。鼠标往哪边移就选哪项，松开确认。
        /// 每一项下面两行写的是这个模式的规则（和 SquadOrders 的注释是同一套，数字取自配置）。
        /// 下不了的指令（没指着敌人、旁边没有 relay）松开后在屏幕中间说明原因。
        /// 轮盘关着的时候，刚下的指令在屏幕下方留 3 秒（OnSquadOrder）。
        /// </summary>
        void DrawWheel()
        {
            if (wheel == null) return;
            float cx = vw * 0.5f, cy = VH * 0.5f;
            if (!wheel.IsOpen)
            {
                if (Time.time - wheel.RefusedAt < 2f)
                    Label(new Rect(0f, VH * 0.56f, vw, 28f), wheel.Refusal, 22, new Color(1f, 0.7f, 0.4f), TextAnchor.UpperCenter);
                if (Time.time < orderBannerUntil)
                {
                    float fade = Mathf.Clamp01((orderBannerUntil - Time.time) / 0.5f);
                    Label(new Rect(0f, VH * 0.78f, vw, 30f), orderBanner, 22, new Color(1f, 0.85f, 0.4f, fade), TextAnchor.UpperCenter);
                }
                return;
            }

            Box(new Rect(cx - 530f, cy - 230f, 1060f, 460f), new Color(0f, 0f, 0f, 0.55f));
            Label(new Rect(cx - 530f, cy - 226f, 1060f, 26f), "小队指令 — 移动鼠标选择，松开 [Q] 确认；不开轮盘也可以直接按方括号里的键。「协助」要站在中继器旁边才有", 18, new Color(1f, 1f, 1f, 0.75f), TextAnchor.UpperCenter);
            for (int i = 0; i < CommandWheel.Slots.Length; i++)
            {
                var order = CommandWheel.Slots[i];
                bool available = order != SquadOrder.Assist || wheel.AssistAvailable;
                bool selected = wheel.Selected == i;
                if (order == SquadOrder.Assist && !available) continue; // 协助只在中继器旁边才出现在轮盘上
                // 顺序：上 / 右 / 下 / 左 / 左下（屏幕坐标 y 向下）
                float ox = i == 1 ? 300f : i == 3 ? -300f : i == 4 ? -330f : 0f;
                float oy = i == 0 ? -140f : i == 2 ? 140f : i == 4 ? 150f : i == 3 ? -20f : 0f;
                var c = !available ? new Color(1f, 1f, 1f, 0.35f) : selected ? new Color(1f, 0.85f, 0.3f) : Color.white;
                string rule1, rule2;
                switch (order)
                {
                    case SquadOrder.Focus:
                        rule1 = "两人优先打准星上的敌人，没察觉的也打";
                        rule2 = $"{SQ.focusSeconds:F0} 秒后或目标倒下，回到上一条指令";
                        break;
                    case SquadOrder.Hold:
                        rule1 = "先到准星指的位置站定，路上只打射程内的";
                        rule2 = $"到位后追击不离开那里 {SQ.holdLeash:F0} 米；你走远也不跟";
                        break;
                    case SquadOrder.Assist:
                        rule1 = "两人到中继器旁帮你读条，读得更快";
                        rule2 = "期间不开火、没人掩护；切断后回到跟随";
                        break;
                    case SquadOrder.Protect:
                        rule1 = "只清小怪（狗 / 无人机 / 枪兵），不打精英";
                        rule2 = $"先打离你最近的；守在你身边 {SQ.protectRadius:F0} 米内";
                        break;
                    default:
                        rule1 = $"待在你身边 {SQ.followRadius:F0} 米内，交战时也不出这个圈";
                        rule2 = "出了圈马上回来，边走边打；没敌人时站在你身后";
                        break;
                }
                var rc = new Color(c.r, c.g, c.b, c.a * 0.8f);
                Label(new Rect(cx + ox - 220f, cy + oy - 46f, 440f, 40f), $"{OrderTitle(order)}  [{CommandWheel.Hotkey(order)}]", selected ? 34 : 28, c, TextAnchor.MiddleCenter);
                Label(new Rect(cx + ox - 220f, cy + oy - 6f, 440f, 22f), rule1, 16, rc, TextAnchor.MiddleCenter);
                Label(new Rect(cx + ox - 220f, cy + oy + 16f, 440f, 22f), rule2, 16, rc, TextAnchor.MiddleCenter);
            }
            if (wheel.Selected < 0)
                Label(new Rect(cx - 70f, cy - 12f, 140f, 24f), "松开 = 取消", 16, new Color(1f, 1f, 1f, 0.5f), TextAnchor.MiddleCenter);
        }

        void DrawAmmo()
        {
            if (weapon == null) return;
            float x = vw - 60f, y = VH - 96f;
            bool heavy = weapon.UsingPower;
            bool low = heavy ? weapon.PowerAmmo <= 2 : weapon.MagAmmo <= 8;
            bool empty = !heavy && weapon.MagAmmo <= 0 && weapon.Reserve <= 0;
            var cyan = new Color(0.45f, 0.95f, 1f);

            bool last = weapon.LastBulletMode;
            if (last)
            {
                // 最后一颗子弹：别的枪都锁着，只画这一发
                var gold = new Color(1f, 0.82f, 0.3f);
                Label(new Rect(x - 330f, y - 60f, 220f, 80f), "1", 64, gold, TextAnchor.LowerRight);
                Label(new Rect(x - 100f, y - 22f, 200f, 40f), "最后一颗", 24, gold, TextAnchor.LowerLeft);
            }
            else if (heavy)
            {
                // 强力武器（空投）：没有弹匣，只有一个总数
                Label(new Rect(x - 330f, y - 60f, 220f, 80f), $"{weapon.PowerAmmo}", 64, low ? new Color(1f, 0.35f, 0.3f) : cyan, TextAnchor.LowerRight);
                Label(new Rect(x - 100f, y - 22f, 160f, 40f), weapon.PowerTitle, 24, cyan, TextAnchor.LowerLeft);
            }
            else
            {
                Label(new Rect(x - 330f, y - 60f, 220f, 80f), $"{weapon.MagAmmo}", 64, low ? new Color(1f, 0.35f, 0.3f) : Color.white, TextAnchor.LowerRight);
                Label(new Rect(x - 100f, y - 22f, 100f, 40f), $"/ {weapon.Reserve}", 28, new Color(1f, 1f, 1f, 0.75f), TextAnchor.LowerLeft);
            }
            // 身上有强力武器时，写出没拿在手里的那几把是什么、按哪个键换
            if (weapon.HasPower && !last)
            {
                string others = heavy ? $"[1] 步枪 {weapon.MagAmmo} / {weapon.Reserve}" : "";
                for (int i = 0; i < weapon.SlotCount; i++)
                    if (i != weapon.HeldSlot && weapon.SlotAmmo(i) > 0)
                        others += $"{(others.Length > 0 ? "    " : "")}[{i + 2}] {weapon.SlotTitle(i)} ×{weapon.SlotAmmo(i)}";
                Label(new Rect(x - 600f, y - 126f, 600f, 26f), others, 20, cyan, TextAnchor.LowerRight);
            }

            if (last) { }
            else if (weapon.IsReloading)
            {
                Box(new Rect(x - 303f, y + 25f, 306f, 12f), new Color(0f, 0f, 0f, 0.55f));
                Box(new Rect(x - 300f, y + 28f, 300f * weapon.ReloadProgress, 6f), Color.white);
                Label(new Rect(x - 300f, y - 96f, 300f, 26f), "换弹中", 20, Color.white, TextAnchor.LowerRight);
            }
            else if (empty) Label(new Rect(x - 400f, y - 96f, 400f, 26f), "弹药耗尽 — 找补给箱，或处决回弹", 20, new Color(1f, 0.4f, 0.35f), TextAnchor.LowerRight);
            else if (!heavy && low && weapon.Reserve > 0) Label(new Rect(x - 300f, y - 96f, 300f, 26f), "[R] 换弹", 20, new Color(1f, 0.8f, 0.3f), TextAnchor.LowerRight);

            if (melee != null)
            {
                float ready = 1f - Mathf.Clamp01(melee.CooldownRemaining / Mathf.Max(0.01f, melee.Cooldown));
                Label(new Rect(x - 300f, y + 44f, 190f, 24f), "猛击 [F]", 18, ready >= 1f ? Color.white : new Color(1f, 1f, 1f, 0.45f), TextAnchor.UpperRight);
                Box(new Rect(x - 102f, y + 51f, 104f, 10f), new Color(0f, 0f, 0f, 0.55f));
                Box(new Rect(x - 100f, y + 53f, 100f * ready, 6f), ready >= 1f ? new Color(0.5f, 0.9f, 1f) : new Color(1f, 1f, 1f, 0.5f));
            }
        }

        void DrawObjective(GameState gs)
        {
            string text;
            Color col = Color.white;
            switch (gs.CurrentPhase)
            {
                case GameState.Phase.Infiltration:
                    text = "潜入：切断中继器 A";
                    break;
                case GameState.Phase.Relay:
                    text = gs.Alert ? $"切断中继器 B、C（任意顺序）  {gs.RelaysCut}/3" : "切断中继器 A";
                    break;
                case GameState.Phase.Defense:
                case GameState.Phase.Boarding:
                    text = ExfilObjective();
                    col = new Color(0.5f, 1f, 0.6f);
                    break;
                default:
                    return;
            }
            Label(new Rect(0f, 22f, vw, 34f), text, 26, col, TextAnchor.UpperCenter);

            if (gs.Blackout && !gs.IsOver)
            {
                // 断电后手电是个取舍（SPEC §7.4）：说清楚现在敌人按哪个距离看你
                bool torch = flashlight != null && flashlight.IsOn;
                bool zone = !torch && SquadLight.InZone(player.transform.position);
                string dark = torch ? "已断电 — 手电开着，敌人老远就看得见你   [L] 关灯"
                    : zone ? "已断电 — 你站在信标的光圈里，敌人老远就看得见你"
                    : "已断电 — 摸黑中，敌人视野缩短   [L] 手电";
                var dc = torch || zone ? new Color(1f, 0.85f, 0.45f, 0.95f) : new Color(0.6f, 0.8f, 1f, 0.9f);
                Label(new Rect(vw - 720f, 44f, 700f, 24f), dark, 18, dc, TextAnchor.UpperRight);
            }

            if (gs.CurrentPhase == GameState.Phase.Infiltration)
                Label(new Rect(0f, 58f, vw, 26f), "未被发现 — 蹲下 [Ctrl] 更安静，贴近背后按住 [F] 处决", 18, new Color(0.55f, 1f, 0.6f, 0.9f), TextAnchor.UpperCenter);
            else if (Time.time < exposedFlashUntil)
            {
                var c = new Color(1f, 0.3f, 0.25f, 0.6f + 0.4f * Mathf.Sin(Time.time * 14f));
                Label(new Rect(0f, 58f, vw, 30f), "已暴露！", 24, c, TextAnchor.UpperCenter);
            }
        }

        /// <summary>撤离阶段顶部那一行目标文字。</summary>
        static string ExfilObjective()
        {
            var ex = ExfilController.Instance;
            if (ex == null) return "三个中继器已全部切断";
            switch (ex.Current)
            {
                case ExfilController.Stage.Prep:
                    return $"撤离信标启动中 — {Mathf.CeilToInt(-ex.HoldTime)} 秒后开始防守";
                case ExfilController.Stage.Hold:
                    return ex.ShipDescending ? $"守住撤离信标  {Mathf.CeilToInt(ex.HoldRemaining)} 秒 — 撤离船正在降落"
                        : $"守住撤离信标  {Mathf.CeilToInt(ex.HoldRemaining)} 秒";
                case ExfilController.Stage.Boarding:
                    return $"登船！撤离船 {Mathf.CeilToInt(ex.BoardRemaining)} 秒后离开";
                default:
                    return "三个中继器已全部切断 — 前往撤离信标";
            }
        }

        static string EntranceName(string label)
        {
            switch (label)
            {
                case "West": return "西侧入口";
                case "North": return "北侧入口";
                case "East": return "东侧入口";
                case "South": return "南侧入口";
                default: return label + " 入口";
            }
        }

        /// <summary>
        /// 撤离防守与登船（SPEC §4.2）：去信标的路标；每一波的预警（哪个入口、还有几秒，入口上挂一个标记）；
        /// 走出信标周围时提醒计时暂停了；登船窗口里着陆台的路标和"按住 E 登船"。
        /// </summary>
        void DrawExfil(GameState gs, float scale)
        {
            var ex = ExfilController.Instance;
            if (ex == null) return;
            var green = new Color(0.45f, 1f, 0.6f);
            var red = new Color(1f, 0.3f, 0.25f);

            switch (ex.Current)
            {
                case ExfilController.Stage.Travel:
                    WorldMarker(ex.beacon + Vector3.up * 2.5f, "撤离信标", green, scale);
                    break;
                case ExfilController.Stage.Prep:
                case ExfilController.Stage.Hold:
                    if (!ex.PlayerInZone)
                    {
                        var warn = new Color(1f, 0.8f, 0.3f, 0.7f + 0.3f * Mathf.Sin(Time.time * 10f));
                        Label(new Rect(0f, 58f, vw, 30f), "离信标太远 — 计时暂停，回到信标旁边", 24, warn, TextAnchor.UpperCenter);
                        WorldMarker(ex.beacon + Vector3.up * 2.5f, "撤离信标", green, scale);
                    }
                    if (ex.HasWarning)
                    {
                        var col = new Color(red.r, red.g, red.b, 0.65f + 0.35f * Mathf.Sin(Time.time * 16f));
                        string name = EntranceName(ex.NextEntrance.label);
                        Label(new Rect(0f, 150f, vw, 44f), $"{name} — 敌人 {Mathf.CeilToInt(ex.NextPulseIn)} 秒后抵达", 34, col, TextAnchor.UpperCenter);
                        WorldMarker(ex.NextEntrance.position + Vector3.up * 2f, name, red, scale);
                    }
                    break;
                case ExfilController.Stage.Boarding:
                    WorldMarker(ex.landingPad + Vector3.up * 1.5f, "着陆台", green, scale);
                    float y = VH * 0.66f;
                    if (ex.PlayerOnPad)
                    {
                        Label(new Rect(0f, y, vw, 30f), ex.BoardProgress > 0f ? "登船中…" : "按住 [E] 登船", 24, green, TextAnchor.UpperCenter);
                        if (ex.BoardProgress > 0f) Bar(y + 36f, ex.BoardProgress, green);
                    }
                    break;
            }
        }

        /// <summary>世界里一个点的路标：菱形 + 名字 + 距离。不在画面里就压到屏幕边缘。</summary>
        void WorldMarker(Vector3 world, string name, Color col, float scale)
        {
            Vector3 sp = cam.WorldToScreenPoint(world);
            float x = sp.x / scale, y = (Screen.height - sp.y) / scale;
            bool behind = sp.z <= 0f;
            if (behind) { x = vw - x; y = VH - y; }
            const float m = 90f;
            if (behind || x < m || x > vw - m || y < m || y > VH - m)
            {
                Vector2 c = new Vector2(vw * 0.5f, VH * 0.5f);
                Vector2 d = new Vector2(x, y) - c;
                if (d.sqrMagnitude < 1f) d = Vector2.down;
                d.Normalize();
                float kx = d.x != 0f ? (vw * 0.5f - m) / Mathf.Abs(d.x) : float.MaxValue;
                float ky = d.y != 0f ? (VH * 0.5f - m) / Mathf.Abs(d.y) : float.MaxValue;
                Vector2 p = c + d * Mathf.Min(kx, ky);
                x = p.x; y = p.y;
            }
            else y -= 46f; // 画面里的抬高一截，正对着它时不盖住准星
            Rotated(new Rect(x - 9f, y - 9f, 18f, 18f), 45f, new Vector2(x, y), col);
            float dist = Vector3.Distance(player.transform.position, world);
            Label(new Rect(x - 120f, y - 40f, 240f, 24f), $"{name}  {dist:F0} m", 18, col, TextAnchor.LowerCenter);
        }

        void DrawRelayMarkers(GameState gs, float scale)
        {
            foreach (var r in RelayObjective.All)
            {
                if (r == null || r.IsCut || r.IsLocked) continue; // B、C 的位置要切断 A 之后才知道
                Vector3 world = r.transform.position + Vector3.up * 3.2f;
                Vector3 sp = cam.WorldToScreenPoint(world);
                float x = sp.x / scale, y = (Screen.height - sp.y) / scale;
                bool behind = sp.z <= 0f;
                if (behind) { x = vw - x; y = VH - y; }

                const float m = 90f;
                bool off = behind || x < m || x > vw - m || y < m || y > VH - m;
                if (off)
                {
                    // 压到屏幕边缘：沿中心到目标的方向推出去
                    Vector2 c = new Vector2(vw * 0.5f, VH * 0.5f);
                    Vector2 d = new Vector2(x, y) - c;
                    if (behind && d.sqrMagnitude < 1f) d = Vector2.down;
                    d.Normalize();
                    float kx = d.x != 0f ? (vw * 0.5f - m) / Mathf.Abs(d.x) : float.MaxValue;
                    float ky = d.y != 0f ? (VH * 0.5f - m) / Mathf.Abs(d.y) : float.MaxValue;
                    Vector2 p = c + d * Mathf.Min(kx, ky);
                    x = p.x; y = p.y;
                }

                // 画面内的标记抬高一截、文字放在菱形上方：正对着 relay 瞄准时不能盖住准星
                if (!off) y -= 46f;
                float fromCenter = Vector2.Distance(new Vector2(x, y), new Vector2(vw * 0.5f, VH * 0.5f));
                float alpha = off ? 0.75f : Mathf.Lerp(0.3f, 0.95f, Mathf.InverseLerp(40f, 130f, fromCenter));
                var col = new Color(1f, 0.65f, 0.15f, alpha);
                Rotated(new Rect(x - 9f, y - 9f, 18f, 18f), 45f, new Vector2(x, y), col);
                float dist = Vector3.Distance(player.transform.position, r.transform.position);
                Label(new Rect(x - 80f, y - 40f, 160f, 24f), $"{r.relayId}  {dist:F0} m", 18, col, TextAnchor.LowerCenter);
            }
        }

        /// <summary>警觉度（黄 → 红的弧段，指向正在注意你的狗）和画面外已察觉的狗（红色短条）。</summary>
        void DrawAwareness(GameState gs)
        {
            Vector2 c = new Vector2(vw * 0.5f, VH * 0.5f);
            Vector3 fwd = cam.transform.forward;
            fwd.y = 0f;

            foreach (var dog in EnemyRegistry.All)
            {
                if (dog == null || (dog as Object) == null || !dog.IsAlive) continue;
                Vector3 to = dog.AimPoint - player.transform.position;
                float dist = to.magnitude;
                to.y = 0f;
                float angle = Vector3.SignedAngle(fwd, to, Vector3.up);

                if (dog.IsUnaware)
                {
                    if (dog.Suspicion < 0.03f) continue;
                    var col = Color.Lerp(new Color(1f, 0.9f, 0.2f), new Color(1f, 0.25f, 0.15f), dog.Suspicion);
                    col.a = 0.5f + 0.5f * dog.Suspicion;
                    float w = Mathf.Lerp(26f, 90f, dog.Suspicion);
                    Rotated(new Rect(c.x - 45f, c.y - 176f, 90f, 10f), angle, c, new Color(0f, 0f, 0f, 0.45f));
                    Rotated(new Rect(c.x - w * 0.5f, c.y - 174f, w, 6f), angle, c, col);
                }
                else if (dist < 25f && Mathf.Abs(angle) > 40f)
                {
                    float a = Mathf.InverseLerp(25f, 6f, dist) * 0.7f + 0.3f;
                    Rotated(new Rect(c.x - 14f, c.y - 232f, 28f, 8f), angle, c, new Color(1f, 0.2f, 0.15f, a));
                }
            }
        }

        void DrawDamage()
        {
            float low = hp != null && !hp.IsDead && hp.Normalized <= 0.35f
                ? (0.22f + 0.14f * Mathf.Sin(Time.time * 6f)) * Mathf.InverseLerp(0.35f, 0.1f, hp.Normalized) + 0.12f
                : 0f;
            float a = Mathf.Max(low, damageFlash * 0.75f);
            if (hp != null && hp.IsDead) a = 0.8f;
            if (a > 0.01f)
            {
                GUI.color = new Color(0.85f, 0.05f, 0.03f, a);
                GUI.DrawTexture(new Rect(0f, 0f, vw, VH), vignette, ScaleMode.StretchToFill);
            }

            // 受伤方向：红色弧段指向打你的东西
            Vector2 c = new Vector2(vw * 0.5f, VH * 0.5f);
            Vector3 fwd = cam.transform.forward;
            fwd.y = 0f;
            foreach (var p in pings)
            {
                Vector3 to = p.from - player.transform.position;
                to.y = 0f;
                if (to.sqrMagnitude < 0.01f) continue;
                float angle = Vector3.SignedAngle(fwd, to, Vector3.up);
                float fade = 1f - (Time.time - p.time) / 1.4f;
                Rotated(new Rect(c.x - 70f, c.y - 300f, 140f, 14f), angle, c, new Color(1f, 0.12f, 0.08f, fade * 0.9f));
            }
        }

        void DrawAlarm()
        {
            var ad = AIDirector.Instance;
            if (ad != null && ad.TellRemaining > 0f && ad.State == AIDirector.DirectorState.Peak)
            {
                // 预兆（SPEC §6.4）：读 relay 拉响的警报，或者 Director 自己发起的一次遭遇
                var col = new Color(1f, 0.25f, 0.2f, 0.65f + 0.35f * Mathf.Sin(Time.time * 16f));
                string what = ad.StateReason.StartsWith("relay") ? "警报已触发" : "有动静";
                if (ad.CardIsAmbush)
                    Label(new Rect(0f, 150f, vw, 44f), "黑暗里有东西在动……", 34, new Color(0.75f, 0.8f, 1f, col.a), TextAnchor.UpperCenter);
                else
                    Label(new Rect(0f, 150f, vw, 44f), $"{what} — 敌人 {Mathf.CeilToInt(ad.TellRemaining)} 秒后抵达", 34, col, TextAnchor.UpperCenter);
            }
            else if (Time.time < waveBannerUntil)
            {
                if (waveBannerAmbush)
                    Label(new Rect(0f, 150f, vw, 36f), "附近有埋伏 — 它们还没发现你：关掉手电 [L] 可以绕开，或者摸过去暗杀 / 处决", 26, new Color(0.75f, 0.8f, 1f), TextAnchor.UpperCenter);
                else
                    Label(new Rect(0f, 150f, vw, 44f), $"增援抵达  ×{waveBannerCount}", 34, new Color(1f, 0.3f, 0.25f), TextAnchor.UpperCenter);
            }
        }

        /// <summary>有无人机冲着你亮红灯 / 正在俯冲：提示横向移动（子弹只做一半预判，横着跑打不中）。</summary>
        void DrawDroneWarning()
        {
            foreach (var d in DroneAI.All)
            {
                if (d == null || d.Target != hp) continue;
                if (d.State != DroneAI.DroneState.Warn && d.State != DroneAI.DroneState.Strafe) continue;
                // 闪烁的低谷也要读得清：预警只有 0.6 s，透明度掉到 20% 的话暗色天空上根本看不见
                var col = new Color(1f, 0.38f, 0.25f, 0.85f + 0.15f * Mathf.Sin(Time.time * 30f));
                Label(new Rect(0f, VH * 0.3f, vw, 34f), "无人机俯冲 — 横向移动！", 26, col, TextAnchor.UpperCenter);
                return;
            }
            foreach (var g in GunnerAI.All)
            {
                if (g == null || !g.IsAimingAt(hp)) continue;
                var col = new Color(1f, 0.38f, 0.25f, 0.85f + 0.15f * Mathf.Sin(Time.time * 30f));
                Label(new Rect(0f, VH * 0.3f, vw, 34f), "被枪兵瞄准 — 躲到掩体后，或者横向移动！", 26, col, TextAnchor.UpperCenter);
                return;
            }
        }

        /// <summary>
        /// 精英在场时：顶部 Boss 血条（狂暴线在一半处）；散热口暴露时提示打背后；自己站在迫击炮预警圈里时提示跑出去。
        /// </summary>
        void DrawElite()
        {
            // 最要命的那一样说一句就够了：冲撞通道 > 红圈（迫击炮 / 震地）> 机炮
            string danger = null;
            if (EliteAI.ChargeThreatens(player.transform.position, 0.3f, out _)) danger = "冲撞 — 横向闪开！";
            else if (MortarShell.Threatens(player.transform.position, 0f, out _, out _)) danger = "离开红圈！";
            else if (EliteAI.CannonAimingAt(hp, out _)) danger = "机炮瞄准 — 横向移动，或者躲到掩体后！";
            if (danger != null)
            {
                var col = new Color(1f, 0.4f, 0.2f, 0.85f + 0.15f * Mathf.Sin(Time.time * 30f));
                Label(new Rect(0f, VH * 0.36f, vw, 44f), danger, 34, col, TextAnchor.UpperCenter);
            }

            var elite = EliteAI.Engaged;
            if (elite == null) return;

            const float w = 620f, h = 16f;
            float x = (vw - w) * 0.5f, y = 96f;
            float t = elite.Health.Normalized;
            var bar = elite.IsEnraged ? new Color(1f, 0.25f, 0.1f) : new Color(0.95f, 0.6f, 0.15f);
            Box(new Rect(x - 3f, y - 3f, w + 6f, h + 6f), new Color(0f, 0f, 0f, 0.6f));
            Box(new Rect(x, y, w * t, h), bar);
            Box(new Rect(x + w * 0.5f - 1f, y - 4f, 2f, h + 8f), new Color(1f, 1f, 1f, 0.6f)); // 狂暴线
            float lastLine = weapon != null && weapon.config != null ? weapon.config.elite.lastBulletBelow : EliteTuning.Default.lastBulletBelow;
            if (lastLine > 0f) Box(new Rect(x + w * lastLine - 1f, y - 4f, 2f, h + 8f), new Color(1f, 0.82f, 0.3f, 0.9f)); // 最后一颗子弹的线
            if (elite.AwaitingLastBullet)
            {
                // 血量冻在这条线上：别的提示都不说了，只说那一发（DrawLastBullet）
                Label(new Rect(x, y - 30f, w, 26f), "破城者 — 濒临停机", 20, new Color(1f, 0.82f, 0.3f), TextAnchor.LowerLeft);
                return;
            }
            string title = elite.IsEnraged ? "破城者 — 狂暴" : "破城者";
            Label(new Rect(x, y - 30f, w, 26f), title, 20, elite.IsEnraged ? new Color(1f, 0.4f, 0.3f) : Color.white, TextAnchor.LowerLeft);
            Label(new Rect(x, y - 30f, w, 26f), $"{Mathf.CeilToInt(elite.Health.currentHP)}", 18, new Color(1f, 1f, 1f, 0.8f), TextAnchor.LowerRight);

            if (elite.VentExposed)
            {
                string why;
                switch (elite.VentReason)
                {
                    case "emp": why = "已瘫痪"; break;
                    case "overheat": why = "冲撞后过热"; break;
                    case "crash": why = "撞墙眩晕"; break;
                    default: why = "正在开炮"; break;
                }
                var col = new Color(1f, 0.7f, 0.15f, 0.7f + 0.3f * Mathf.Sin(Time.time * 22f));
                Label(new Rect(0f, y + 22f, vw, 26f), $"{why} — 散热口暴露，打背后！", 20, col, TextAnchor.UpperCenter);
            }
            else
                Label(new Rect(0f, y + 22f, vw, 26f), "护甲：子弹几乎打不动。闪开它的冲撞、等它开炮，或者用 EMP [G]，然后打背后的散热口", 18, new Color(1f, 1f, 1f, 0.6f), TextAnchor.UpperCenter);
        }

        // ---------- 最后一颗子弹（规则在 Gameplay/LastBullet.cs）----------

        float lastBulletNoteUntil;
        string lastBulletNote = "";

        void OnLastBulletStarted(EliteAI elite) => lastBulletNoteUntil = 0f;

        void OnLastBulletResolved(bool hit)
        {
            if (!hit) return; // 打空了：失败界面自己会写原因
            lastBulletNote = "命中 — 破城者停机！";
            lastBulletNoteUntil = Time.time + 3f;
        }

        void OnLastBulletCancelled()
        {
            lastBulletNote = "破城者撤离 — 那一发不用打了，武器已解锁";
            lastBulletNoteUntil = Time.time + 3f;
        }

        /// <summary>
        /// 进行中：头 4 秒是队友的那句话，下面一直挂着规则——打中就赢、打空就输，不能让人不知道这一枪的分量。
        /// 它踉跄的那几秒写"现在最好打"，缓过来之后提醒那一发还在。
        /// </summary>
        void DrawLastBullet()
        {
            var gold = new Color(1f, 0.82f, 0.3f);
            if (!LastBullet.Active)
            {
                if (Time.time < lastBulletNoteUntil)
                    Label(new Rect(0f, 204f, vw, 44f), lastBulletNote, 34, gold, TextAnchor.UpperCenter);
                return;
            }

            float since = Time.time - LastBullet.StartedAt;
            var elite = LastBullet.Elite;
            bool staggered = elite != null && elite.State == EliteAI.EliteState.Stunned;
            string story = since < 4f ? "队友：「弹药打光了——最后一发，队长，交给你！」"
                : staggered ? "它在踉跄 — 现在最好打"
                : "它缓过来了 — 那一发还在，找机会";
            Label(new Rect(0f, 204f, vw, 40f), story, 30, new Color(1f, 1f, 1f, 0.95f), TextAnchor.UpperCenter);
            var pulse = new Color(gold.r, gold.g, gold.b, 0.8f + 0.2f * Mathf.Sin(Time.time * 6f));
            Label(new Rect(0f, 246f, vw, 32f), "最后一颗子弹：打中破城者（哪里都算）= 它当场停机；打空 = 任务失败。其它武器已锁定", 24, pulse, TextAnchor.UpperCenter);
        }

        void DrawPrompts(GameState gs)
        {
            float y = VH * 0.66f;

            DrawParryTiming();

            // 扶人排在最前面：倒地的队友就在 relay 旁边时，E 是先扶人
            if (aid != null && aid.Target != null)
            {
                var patient = aid.Target;
                var pm = patient.GetComponent<SquadMate>();
                string who = pm != null ? pm.RoleName : patient.name;
                var green = new Color(0.6f, 1f, 0.65f);
                Label(new Rect(0f, y, vw, 30f), aid.IsReviving ? $"正在扶起{who}…" : $"按住 [E] 扶起{who}（流血还剩 {Mathf.CeilToInt(patient.BleedRemaining)} s）", 24, green, TextAnchor.UpperCenter);
                if (patient.ReviveProgress > 0f) Bar(y + 36f, patient.ReviveProgress, green);
                return;
            }

            if (melee != null && melee.HasExecuteTarget)
            {
                Label(new Rect(0f, y, vw, 30f), "按住 [F] 处决", 24, new Color(0.5f, 0.95f, 1f), TextAnchor.UpperCenter);
                if (melee.ExecuteProgress > 0f) Bar(y + 36f, melee.ExecuteProgress, new Color(0.5f, 0.95f, 1f));
                return;
            }

            foreach (var r in RelayObjective.All)
            {
                if (r == null || r.IsCut || !r.PlayerInRange) continue;
                if (r.IsLocked)
                    Label(new Rect(0f, y, vw, 30f), "需要先切断中继器 A", 24, new Color(1f, 1f, 1f, 0.6f), TextAnchor.UpperCenter);
                else if (Time.time < interruptedUntil || r.InterruptRemaining > 0f)
                {
                    Label(new Rect(0f, y, vw, 30f), "读条被打断！", 24, new Color(1f, 0.35f, 0.3f), TextAnchor.UpperCenter);
                    Bar(y + 36f, r.Progress, new Color(1f, 0.35f, 0.3f));
                }
                else if (r.IsInteracting)
                {
                    // 读条时把"协助还是掩护"这个取舍写在进度条下面
                    int helping = r.AssistingTeammates;
                    Label(new Rect(0f, y, vw, 30f), $"切断中 {r.Progress * 100f:F0}%", 24, Color.white, TextAnchor.UpperCenter);
                    Bar(y + 36f, r.Progress, new Color(1f, 0.65f, 0.15f));
                    string squadLine = helping > 0 ? $"队友协助 ×{helping}：读条 {r.Duration:F1} s，没人掩护"
                        : SquadOrders.Current == SquadOrder.Assist ? "队友正在赶来协助…"
                        : "队友在掩护 — 按 [B]（或按住 [Q] 选「协助」）读得更快";
                    Label(new Rect(0f, y + 56f, vw, 24f), squadLine, 18, new Color(1f, 1f, 1f, 0.75f), TextAnchor.UpperCenter);
                }
                else if (r.Progress > 0f)
                {
                    Label(new Rect(0f, y, vw, 30f), "按住 [E] 继续 — 进度正在流失", 24, new Color(1f, 0.8f, 0.3f), TextAnchor.UpperCenter);
                    Bar(y + 36f, r.Progress, new Color(1f, 0.65f, 0.15f, 0.5f));
                }
                else
                {
                    string warn = r.HasRaisedAlarm ? "" : "（会触发警报）";
                    Label(new Rect(0f, y, vw, 30f), $"按住 [E] 切断中继器 {r.relayId}{warn}", 24, Color.white, TextAnchor.UpperCenter);
                }
                return;
            }

            foreach (var crate in SupplyCrate.All)
            {
                if (crate == null || crate.Used || !crate.PlayerInRange) continue;
                Label(new Rect(0f, y, vw, 30f), "按 [E] 打开补给箱：弹药补满 + 1 支治疗针", 24, new Color(0.6f, 1f, 0.65f), TextAnchor.UpperCenter);
                return;
            }
        }

        /// <summary>
        /// 弹反时机条：有狗冲着你蓄力时出现。条从左往右走，走进右侧的白色区段（= 狗头闪白）时按 V。
        /// 同时有几只在蓄力时，显示最快要扑出来的那一只。
        /// </summary>
        void DrawParryTiming()
        {
            DogAI best = null;
            foreach (var dog in DogAI.All)
            {
                if (dog == null || dog.State != DogAI.DogState.Windup || dog.Target != hp) continue;
                if (Vector3.Distance(dog.transform.position, player.transform.position) > 7f) continue;
                if (best == null || dog.WindupProgress > best.WindupProgress) best = dog;
            }
            if (best == null) return;

            const float w = 300f, h = 14f;
            float x = (vw - w) * 0.5f, y = VH * 0.5f + 96f;
            float start = best.ParryWindowStart01;
            float p = best.WindupProgress;
            bool open = best.IsParryWindow;
            bool canSlam = melee != null && melee.CooldownRemaining <= 0f && melee.isActiveAndEnabled;

            Box(new Rect(x - 3f, y - 3f, w + 6f, h + 6f), new Color(0f, 0f, 0f, 0.6f));
            Box(new Rect(x + w * start, y, w * (1f - start), h), new Color(1f, 1f, 1f, open ? 0.5f : 0.22f)); // 弹反区段
            Box(new Rect(x, y, w * p, h), open ? Color.white : new Color(1f, 0.55f, 0.1f));                   // 进度
            Box(new Rect(x + w * start - 1f, y - 5f, 2f, h + 10f), Color.white);                                // 区段起点

            Vector3 toDog = best.transform.position - player.transform.position;
            toDog.y = 0f;
            bool inFront = toDog.magnitude <= melee.ParryRange && Vector3.Angle(player.transform.forward, toDog) <= 70f;

            if (!canSlam)
                Label(new Rect(0f, y - 44f, vw, 36f), "猛击冷却中 — 变向躲开！", 26, new Color(1f, 0.55f, 0.3f), TextAnchor.UpperCenter);
            else if (!inFront)
                Label(new Rect(0f, y - 44f, vw, 36f), "面向它才能弹反 — 或者变向躲开", 26, new Color(1f, 0.55f, 0.3f), TextAnchor.UpperCenter);
            else if (open)
                Label(new Rect(0f, y - 58f, vw, 50f), "[F] 弹反！", 42, Color.white, TextAnchor.UpperCenter);
            else
                Label(new Rect(0f, y - 44f, vw, 36f), "准备弹反…", 26, new Color(1f, 0.7f, 0.25f), TextAnchor.UpperCenter);
        }

        void DrawEndScreens(GameState gs)
        {
            if (gs.CurrentPhase == GameState.Phase.Lost)
            {
                Box(new Rect(0f, 0f, vw, VH), new Color(0.12f, 0f, 0f, 0.55f));
                Label(new Rect(0f, VH * 0.36f, vw, 90f), "任务失败", 72, new Color(1f, 0.3f, 0.25f), TextAnchor.UpperCenter);
                Label(new Rect(0f, VH * 0.36f + 100f, vw, 36f), gs.LoseReason, 26, Color.white, TextAnchor.UpperCenter);
                Label(new Rect(0f, VH * 0.36f + 150f, vw, 36f), "按 [R] 重新开始", 28, Color.white, TextAnchor.UpperCenter);
            }
            else if (gs.CurrentPhase == GameState.Phase.Won)
            {
                // 结算（SPEC §4.3）
                var ex = ExfilController.Instance;
                var green = new Color(0.45f, 1f, 0.6f);
                Box(new Rect(0f, 0f, vw, VH), new Color(0f, 0.08f, 0.04f, 0.6f));
                Label(new Rect(0f, VH * 0.24f, vw, 90f), "撤离成功", 72, green, TextAnchor.UpperCenter);
                float y = VH * 0.24f + 110f;
                if (ex != null && ex.HasResult)
                {
                    var r = ex.LastResult;
                    Label(new Rect(0f, y, vw, 70f), $"评级  {r.grade}", 56, Color.white, TextAnchor.UpperCenter);
                    int minutes = Mathf.FloorToInt(r.seconds / 60f), seconds = Mathf.FloorToInt(r.seconds % 60f);
                    string[] rows =
                    {
                        $"带回队友  {r.matesAlive} / {r.matesTotal}",
                        $"自己倒地  {r.timesDowned} 次",
                        r.eliteKilled ? "击杀了破城者" : "破城者没有被击杀",
                        $"用时  {minutes}:{seconds:00}",
                        $"得分  {r.score} / 10",
                    };
                    y += 90f;
                    foreach (var row in rows)
                    {
                        Label(new Rect(0f, y, vw, 32f), row, 26, Color.white, TextAnchor.UpperCenter);
                        y += 38f;
                    }
                }
                Label(new Rect(0f, y + 20f, vw, 36f), "按 [R] 重新开始", 28, Color.white, TextAnchor.UpperCenter);
            }
        }

        // ---------- 小工具 ----------

        void Bar(float y, float t, Color col)
        {
            const float w = 320f, h = 12f;
            float x = (vw - w) * 0.5f;
            Box(new Rect(x - 3f, y - 3f, w + 6f, h + 6f), new Color(0f, 0f, 0f, 0.6f));
            Box(new Rect(x, y, w * Mathf.Clamp01(t), h), col);
        }

        void Box(Rect r, Color c)
        {
            GUI.color = c;
            GUI.DrawTexture(r, pixel);
        }

        /// <summary>绕 pivot 旋转 angle 度后画一个矩形（坐标都是虚拟屏幕坐标）。</summary>
        void Rotated(Rect r, float angle, Vector2 pivot, Color c)
        {
            var saved = GUI.matrix;
            GUI.matrix = saved
                         * Matrix4x4.TRS(pivot, Quaternion.Euler(0f, 0f, angle), Vector3.one)
                         * Matrix4x4.TRS(-pivot, Quaternion.identity, Vector3.one);
            Box(r, c);
            GUI.matrix = saved;
        }

        void Label(Rect r, string text, int size, Color c, TextAnchor anchor)
        {
            int key = size * 16 + (int)anchor;
            if (!styles.TryGetValue(key, out var style))
            {
                style = new GUIStyle(GUI.skin.label) { fontSize = size, alignment = anchor, wordWrap = false, clipping = TextClipping.Overflow };
                style.normal.textColor = Color.white;
                styles[key] = style;
            }
            // 先画一层偏移的黑字当描边，亮背景上也读得清
            GUI.color = new Color(0f, 0f, 0f, c.a * 0.8f);
            GUI.Label(new Rect(r.x + 2f, r.y + 2f, r.width, r.height), text, style);
            GUI.color = c;
            GUI.Label(r, text, style);
        }
    }
}
