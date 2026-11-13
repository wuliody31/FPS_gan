using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.AI;
using FPSGan.AI;
using FPSGan.Core;
using FPSGan.Gameplay;
using FPSGan.Objectives;

namespace FPSGan
{
    /// <summary>
    /// 玩法反馈闭环：自动试玩 + 帧率监控 + 关卡日志。
    ///
    /// 用法：菜单 FPSGan/Autoplay/Toggle Enabled 开启后进 Play，bot 自动推进，
    /// 把"是否通关 / 帧率 / 卡点 / 弹药消耗"写进 &lt;项目&gt;/Autoplay/run_*.log。
    /// agent 读该 log 判断玩法是否跑通，再针对性修。
    ///
    /// bot 只覆盖主路径（SPEC §13）：走向下一个可切的 relay → 有已察觉的敌人就先打 → 到位后按住交互。
    /// 它用的是和玩家相同的移动、开火、读条逻辑（PlayerMotor.ExternalMove / Weapon.FireAt /
    /// RelayObjective.ExternalHold），带反应时间和瞄准误差，但不会闪避、不会猛击、不会用掩体，
    /// 所以它的战绩只能当作"主路径走得通"的证据，不代表真人难度。
    ///
    /// 日志行：[FPS] 每 5 s；[PHASE] 阶段切换；[CHECKPOINT] 每切一个 relay；
    /// [AMMO] 开火数与每分钟消耗；[RESULT] 结束原因（ALL_RELAYS_CUT / LOSE / TIMEOUT / STUCK）。
    /// </summary>
    public class AutoPlayBot : MonoBehaviour
    {
        /// <summary>开关存 EditorPrefs：静态字段进 Play Mode 会被域重载重置，EditorPrefs 不会。</summary>
        public static bool Enabled
        {
            get => DevFlags.AutoPlay;
            set => DevFlags.AutoPlay = value;
        }

        public float fpsLogInterval = 5f;

        [Header("bot 行为")]
        [Tooltip("多近才开火。真人不会在 30 m 外点射奔跑的狗")]
        public float engageRange = 20f;
        [Tooltip("换到新目标后多久才开第一枪（反应时间）")]
        public float reactionDelay = 0.4f;
        [Tooltip("瞄准误差（度）。0 = 指哪打哪，战绩就没有参考价值了")]
        public float aimErrorDeg = 1.0f;
        public float timeoutSeconds = 300f;
        [Tooltip("朝目标走了这么久还没有靠近 0.5 m，就判定卡死")]
        public float stuckSeconds = 10f;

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
        RelayObjective[] relays;
        RelayObjective current;
        NavMeshPath path;
        int cornerIndex;
        float repathTimer;
        float startTime;
        int shots;
        int dogsAtStart;
        float scanTimer;
        DogAI threat;
        DogAI lastThreat;
        float threatSince;
        float bestDist = float.MaxValue;
        float lastProgressTime;
        bool outOfAmmoLogged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void EnsureExists()
        {
            if (FindFirstObjectByType<AutoPlayBot>() == null)
            {
                var go = new GameObject("[AutoPlayBot]");
                var bot = go.AddComponent<AutoPlayBot>();
                DontDestroyOnLoad(go);
                bot.Init();
            }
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

        /// <summary>供其他系统（如 Director 日志）写入同一份 log。</summary>
        public void AppendLine(string msg) => Log(msg);

        void Update()
        {
            fpsAccum += Time.unscaledDeltaTime;
            fpsFrames++;
            fpsTimer += Time.unscaledDeltaTime;
            if (fpsTimer >= fpsLogInterval)
            {
                Log($"[FPS] {fpsFrames / fpsAccum:F1} @ {Time.time:F0}s");
                fpsTimer = 0; fpsAccum = 0; fpsFrames = 0;
                Save(); // 边跑边落盘，Play 途中也能读
            }

            if (!Enabled || finished) return;
            if (!bound && !Bind()) return;
            Drive();
        }

        // ---------- 驱动 ----------

        bool Bind()
        {
            var gs = GameState.Instance;
            player = GameObject.FindGameObjectWithTag("Player");
            if (gs == null || player == null) return false;

            motor = player.GetComponent<PlayerMotor>();
            weapon = player.GetComponent<Weapon>();
            playerHP = player.GetComponent<Health>();
            if (motor == null || weapon == null || playerHP == null) return false;

            relays = FindObjectsByType<RelayObjective>(FindObjectsSortMode.None);
            dogsAtStart = FindObjectsByType<DogAI>(FindObjectsSortMode.None).Length;
            path = new NavMeshPath();
            startTime = Time.time;
            lastProgressTime = Time.time;

            weapon.Fired += () => shots++;
            gs.PhaseChanged += phase => Log(phase == GameState.Phase.Relay && gs.StealthBrokenTime >= 0f
                ? $"[PHASE] {phase} (stealth broken by {gs.StealthBrokenBy})"
                : $"[PHASE] {phase}");
            gs.RelayCut += id =>
            {
                ReportCheckpoint($"cut relay {id} | hp={playerHP.currentHP:F0} relaysCut={gs.RelaysCut} " +
                                 $"alert={gs.Alert} blackout={gs.Blackout} reinforce_cancel={gs.ReinforceCancel}");
                LogAmmo();
                LogSquad();
            };

            motor.UseExternalMove = true;
            bound = true;
            Log($"[BOT] driving: relays={relays.Length} dogs={dogsAtStart} phase={gs.CurrentPhase}");
            return true;
        }

        void Drive()
        {
            if (playerHP.IsDead) { Finish("LOSE", "player dead"); return; }
            if (Time.time - startTime > timeoutSeconds) { Finish("TIMEOUT", $"{timeoutSeconds:F0} s"); return; }

            scanTimer -= Time.deltaTime;
            if (scanTimer <= 0f || threat == null)
            {
                scanTimer = 0.25f;
                threat = NearestAwareDog();
            }

            bool canShoot = weapon.MagAmmo > 0 || weapon.Reserve > 0;
            if (threat != null && !canShoot && !outOfAmmoLogged)
            {
                outOfAmmoLogged = true;
                Log("[AMMO] out of ammo, ignoring threats and pushing the objective");
            }

            if (threat != null && canShoot)
            {
                Fight(threat);
                return;
            }

            if (current == null || current.IsCut) SelectNextRelay();
            if (current == null) { Finish("ALL_RELAYS_CUT", ""); return; }

            float dist = FlatDistance(player.transform.position, current.transform.position);
            if (dist <= current.interactRadius - 0.4f)
            {
                motor.ExternalMove = Vector3.zero;
                current.ExternalHold = true;
                lastProgressTime = Time.time; // 读条不算卡死
            }
            else
            {
                current.ExternalHold = false;
                MoveToward(current.transform.position);
                TrackProgress(dist);
            }
        }

        void Fight(DogAI dog)
        {
            if (current != null) current.ExternalHold = false; // 先撤下来打，进度会按规则衰减
            motor.ExternalMove = Vector3.zero;
            lastProgressTime = Time.time;

            if (dog != lastThreat)
            {
                lastThreat = dog;
                threatSince = Time.time;
            }

            Vector3 aim = Center(dog);
            Face(aim);
            if (weapon.MagAmmo <= 0) { weapon.StartReload(); return; }
            if (Time.time - threatSince < reactionDelay) return;

            Vector3 origin = weapon.cam != null ? weapon.cam.transform.position : player.transform.position + Vector3.up * 1.6f;
            Vector3 dir = Ballistics.Deviate(aim - origin, aimErrorDeg);
            weapon.FireAt(origin + dir * Vector3.Distance(origin, aim));
        }

        void SelectNextRelay()
        {
            var gs = GameState.Instance;
            RelayObjective best = null;
            float bestD = float.MaxValue;
            foreach (var r in relays)
            {
                if (r == null || r.IsCut) continue;
                if (r.relayId != "A" && !gs.Alert) continue; // A 切断前 B、C 锁定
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

        void TrackProgress(float dist)
        {
            if (dist < bestDist - 0.5f)
            {
                bestDist = dist;
                lastProgressTime = Time.time;
            }
            else if (Time.time - lastProgressTime > stuckSeconds)
            {
                Vector3 p = player.transform.position;
                Finish("STUCK", $"at ({p.x:F1}, {p.z:F1}), {dist:F1} m from relay {current.relayId}, path={path.status}");
            }
        }

        DogAI NearestAwareDog()
        {
            DogAI best = null;
            float bestD = engageRange;
            foreach (var dog in FindObjectsByType<DogAI>(FindObjectsSortMode.None))
            {
                if (dog.IsUnaware || dog.State == DogAI.DogState.Dead) continue;
                float d = FlatDistance(player.transform.position, dog.transform.position);
                if (d < bestD) { bestD = d; best = dog; }
            }
            return best;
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

        void LogAmmo()
        {
            float elapsed = Mathf.Max(0.01f, Time.time - startTime);
            Log($"[AMMO] shots={shots} in {elapsed:F0} s ({shots / (elapsed / 60f):F0}/min) " +
                $"mag={weapon.MagAmmo} reserve={weapon.Reserve}");
        }

        void LogSquad()
        {
            foreach (var mate in FindObjectsByType<Squad.SquadMate>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var hp = mate.GetComponent<Health>();
                Log($"[SQUAD] {mate.name} hp={hp.currentHP:F0}/{hp.maxHP:F0} state={mate.State} shots={mate.ShotsFired} " +
                    $"distToLeader={FlatDistance(mate.transform.position, player.transform.position):F1} m");
            }
        }

        void Finish(string result, string detail)
        {
            finished = true;
            motor.ExternalMove = Vector3.zero;
            if (current != null) current.ExternalHold = false;

            int dogsAlive = FindObjectsByType<DogAI>(FindObjectsSortMode.None).Length;
            LogAmmo();
            LogSquad();
            Log($"[BOT] hp={playerHP.currentHP:F0} dogsKilled={dogsAtStart - dogsAlive}/{dogsAtStart} " +
                $"elapsed={Time.time - startTime:F0} s");
            Log($"[RESULT] {result} {detail}".TrimEnd());
            Flush();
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
