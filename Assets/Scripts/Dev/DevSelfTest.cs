using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using FPSGan.AI;
using FPSGan.Core;
using FPSGan.Director;
using FPSGan.Gameplay;
using FPSGan.Objectives;
using FPSGan.Squad;

namespace FPSGan.Dev
{
    /// <summary>
    /// 进入 Play Mode 后自动跑一遍玩法自检，结果写到 Console（搜 [SELFTEST]）。
    /// 菜单 FPSGan/Dev/Enable Self Test 开关；平时保持关闭——它会传送玩家、造狗、切 relay、最后杀死玩家并重开。
    ///
    /// 约定：
    /// - 除了"出生点"探针，其余探针都不用场景里的巡逻狗，而是在空旷的测试区（地图东侧 / 西侧）现造现用，用完清掉。
    /// - 所有循环都带上限；协程里不写不带 yield 的 while。
    /// - 走的是代码入口（FireAt / DebugSlamNow / ExternalHold…），不覆盖真实按键。
    /// - 每行日志都写明期望值，读日志的人不用翻代码。
    /// </summary>
    public class DevSelfTest : MonoBehaviour
    {
#if UNITY_EDITOR
        [UnityEditor.MenuItem("FPSGan/Dev/Enable Self Test")]
        static void Toggle()
        {
            DevFlags.SelfTest = !DevFlags.SelfTest;
            Debug.Log("[SELFTEST] enabled = " + DevFlags.SelfTest);
        }
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Ensure()
        {
            if (!DevFlags.SelfTest) return;
            if (DevFlags.AutoPlay)
            {
                Debug.Log("[SELFTEST] skipped: AutoPlayBot is enabled, the two would fight over the player");
                return;
            }
            if (FindFirstObjectByType<DevSelfTest>() == null)
                new GameObject("[DevSelfTest]").AddComponent<DevSelfTest>();
        }

        GameObject player;
        PlayerMotor motor;
        Weapon weapon;
        Health playerHP;
        MeleeSlam melee;
        StimPack stim;
        Flashlight torch;
        SquadMate mate;     // 突击位：原有的探针都只用它一个人
        SquadMate support;  // 支援位：平时禁用，只在指令探针里出场
        readonly List<DogAI> sceneDogs = new List<DogAI>();
        readonly List<DroneAI> sceneDrones = new List<DroneAI>();
        readonly List<EliteAI> sceneElites = new List<EliteAI>();
        readonly List<GunnerAI> sceneGunners = new List<GunnerAI>();
        int spawnCount;

        static void Log(string msg) => Debug.Log("[SELFTEST] " + msg);

        // 期望值跟着配置走：调了数值不用回来改自检
        PlayerTuning P => weapon.config != null ? weapon.config.player : PlayerTuning.Default;
        DogTuning D => weapon.config != null ? weapon.config.dog : DogTuning.Default;
        DroneTuning DR => weapon.config != null ? weapon.config.drone : DroneTuning.Default;
        EliteTuning E => weapon.config != null ? weapon.config.elite : EliteTuning.Default;
        MateTuning M => weapon.config != null ? weapon.config.mate : MateTuning.Default;
        SquadTuning SqT => weapon.config != null ? weapon.config.squad : SquadTuning.Default;
        GunnerTuning G => weapon.config != null ? weapon.config.gunner : GunnerTuning.Default;

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject); // 最后要测"重开"，自检物体得活过场景重载
            yield return new WaitForSeconds(1f);

            if (!BindPlayer()) { Log("FAIL no player"); yield break; }
            foreach (var m in FindObjectsByType<SquadMate>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (m.role == SquadMate.MateRole.Support) support = m;
                else mate = m;
            }
            sceneDogs.AddRange(DogAI.All);
            sceneDrones.AddRange(DroneAI.All);
            sceneElites.AddRange(EliteAI.All);
            sceneGunners.AddRange(GunnerAI.All);
            // Director 冻住：潜行一被打破它就会开始补散兵、发卡，会搅乱后面的探针。要看它的两个探针自己解冻
            if (AIDirector.Instance != null) AIDirector.Instance.DebugFreeze(true);

            Log($"setup: hp={playerHP.currentHP}/{playerHP.maxHP} mag={weapon.MagAmmo} reserve={weapon.Reserve} stims={stim.Count} " +
                $"sceneDogs={sceneDogs.Count} sceneDrones={sceneDrones.Count} sceneElites={sceneElites.Count} sceneGunners={sceneGunners.Count} mate={(mate != null)} support={(support != null)} relays={RelayObjective.All.Count} crates={SupplyCrate.All.Count} " +
                $"phase={GameState.Instance.CurrentPhase} hud={(FindFirstObjectByType<UI.GameHud>() != null)} " +
                $"audio={(FindFirstObjectByType<Audio.GameAudio>() != null)} director={(AIDirector.Instance != null)} " +
                $"combatConfig={(weapon.config != null)}");

            // 调单个探针时只跑点名的那几个（DevFlags.SelfTestOnly，逗号分隔）；留空 = 全跑
            var only = new HashSet<string>(DevFlags.SelfTestOnly.Split(',').Select(s => s.Trim().ToLowerInvariant()).Where(s => s.Length > 0));
            bool Want(string probe) => only.Count == 0 || only.Contains(probe);
            if (only.Count > 0) Log($"only: {string.Join(",", only)} (every other probe is skipped; DevSwitch.Only '[\"\"]' runs them all again)");

            if (Want("spawn") || Want("bodies")) LogBodies();
            if (Want("spawn")) yield return SpawnQuietProbe();
            foreach (var d in sceneDogs) if (d != null) d.gameObject.SetActive(false);
            foreach (var d in sceneDrones) if (d != null) d.gameObject.SetActive(false);
            foreach (var d in sceneElites) if (d != null) d.gameObject.SetActive(false);
            foreach (var d in sceneGunners) if (d != null) d.gameObject.SetActive(false);
            if (support != null) support.gameObject.SetActive(false);

            if (Want("stealth")) yield return StealthProbe();
            if (Want("sense")) yield return SenseProbe();
            if (Want("weapon")) yield return WeaponProbe();
            if (Want("look")) yield return LookSettingsProbe();
            if (Want("feel")) yield return FeelProbe();
            if (Want("airdrop")) yield return AirdropProbe();
            if (Want("dog")) yield return DogProbe();
            if (Want("dodge")) yield return DodgeProbe();
            if (Want("relay")) yield return RelayProbe();
            if (Want("alarm")) yield return AlarmProbe();
            if (Want("director")) yield return DirectorProbe();
            if (Want("squad")) yield return SquadProbe();
            if (Want("command")) yield return CommandProbe();
            if (Want("downed")) yield return DownedProbe();
            if (Want("redeploy")) yield return RedeployProbe();
            if (Want("barrel")) yield return BarrelProbe();
            if (Want("emp")) yield return EmpProbe();
            if (Want("blink")) yield return BlinkProbe();
            if (Want("drone")) yield return DroneProbe();
            if (Want("gunner")) yield return GunnerProbe();
            if (Want("elite")) yield return EliteProbe();
            if (Want("elitemoves")) yield return EliteMovesProbe();
            if (Want("lastbullet")) yield return LastBulletProbe();
            if (Want("light")) yield return LightProbe();
            if (Want("exfil")) yield return ExfilProbe();
            if (Want("survival")) yield return SurvivalProbe();
            if (Want("death")) yield return DeathAndRestartProbe();

            Log("DONE");
            if (DevFlags.QuitWhenDone) Application.Quit(); // 打包后的冒烟测试：-selftest -quitwhendone
        }

        // ---------- 工具 ----------

        bool BindPlayer()
        {
            player = GameObject.FindGameObjectWithTag("Player");
            if (player == null) return false;
            motor = player.GetComponent<PlayerMotor>();
            weapon = player.GetComponent<Weapon>();
            playerHP = player.GetComponent<Health>();
            melee = player.GetComponent<MeleeSlam>();
            stim = player.GetComponent<StimPack>();
            torch = player.GetComponent<Flashlight>();
            return motor != null && weapon != null && playerHP != null && melee != null && stim != null;
        }

        static Vector3 Ground(float x, float z) => new Vector3(x, 0f, z);

        /// <summary>截一张带 HUD 的游戏画面到 Screenshots/，给人看"长什么样"（帧末才真正写盘）。</summary>
        static void Shot(string fileName)
        {
            string dir = System.IO.Path.Combine(Application.dataPath, "..", "Screenshots");
            System.IO.Directory.CreateDirectory(dir);
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, fileName));
        }

        static Vector3 Center(Component c)
        {
            var col = c.GetComponent<Collider>();
            return col != null ? col.bounds.center : c.transform.position;
        }

        void MateActive(bool on)
        {
            if (mate != null) mate.gameObject.SetActive(on);
        }

        void PlacePlayer(Vector3 groundPos, Vector3 lookAt)
        {
            motor.Teleport(groundPos + Vector3.up * 0.1f);
            Vector3 to = lookAt - groundPos;
            to.y = 0f;
            if (to.sqrMagnitude > 0.001f) player.transform.rotation = Quaternion.LookRotation(to);
            Physics.SyncTransforms();
        }

        /// <summary>造一只全新的、未察觉的、原地不动的狗。</summary>
        DogAI Spawn(Vector3 groundPos, Vector3 forward, int groupSize = 1, int groupIndex = 0)
        {
            var template = AIDirector.Instance != null ? AIDirector.Instance.dogTemplate : null;
            if (template == null) return null;
            var go = Instantiate(template, groundPos + Vector3.up * 0.5f, Quaternion.identity);
            go.name = "Dog_test" + spawnCount++;
            var dog = go.GetComponent<DogAI>();
            dog.groupSize = groupSize;
            dog.groupIndex = groupIndex;
            dog.patrolWaypoints = new Vector3[0];
            go.SetActive(true);
            dog.DebugPlace(groundPos, forward);
            return dog;
        }

        /// <summary>造一架全新的、未察觉的、原地悬停不转头的无人机。</summary>
        DroneAI SpawnDrone(Vector3 airPos, Vector3 forward)
        {
            var template = AIDirector.Instance != null ? AIDirector.Instance.droneTemplate : null;
            if (template == null) return null;
            var go = Instantiate(template, airPos, Quaternion.identity);
            go.name = "Drone_test" + spawnCount++;
            var drone = go.GetComponent<DroneAI>();
            drone.patrolWaypoints = new Vector3[0];
            go.SetActive(true);
            drone.DebugPlace(airPos, forward);
            return drone;
        }

        /// <summary>造一名全新的、未察觉的、原地站着的枪兵。</summary>
        GunnerAI SpawnGunner(Vector3 groundPos, Vector3 forward)
        {
            var template = AIDirector.Instance != null ? AIDirector.Instance.gunnerTemplate : null;
            if (template == null) return null;
            var go = Instantiate(template, groundPos, Quaternion.identity);
            go.name = "Gunner_test" + spawnCount++;
            var gunner = go.GetComponent<GunnerAI>();
            gunner.patrolWaypoints = new Vector3[0];
            go.SetActive(true);
            gunner.DebugPlace(groundPos, forward);
            return gunner;
        }

        /// <summary>是不是 Director 刷出来的敌人（遭遇卡或散兵；按名字认）。</summary>
        static bool IsDirectorSpawn(IEnemy e)
        {
            if (e == null || (e as Object) == null) return false;
            return e.gameObject.name.Contains("_dir_");
        }

        /// <summary>造一只全新的、休眠的精英：岗位在 groundPos，守卫点在 guard（小队走进它周围就启动）。</summary>
        EliteAI SpawnElite(Vector3 groundPos, Vector3 forward, Vector3 guard)
        {
            var template = AIDirector.Instance != null ? AIDirector.Instance.eliteTemplate : null;
            if (template == null) return null;
            var go = Instantiate(template, groundPos, Quaternion.identity);
            go.name = "Elite_test" + spawnCount++;
            go.SetActive(true);
            var elite = go.GetComponent<EliteAI>();
            elite.DebugPlace(groundPos, forward, guard);
            elite.DebugLastBullet(false); // 原有的探针都按"血打光才死"写的；"最后一颗子弹"只在 LastBulletProbe 里打开
            return elite;
        }

        /// <summary>清掉场上所有活着的狗、无人机、精英，以及还没落地的炮弹（场景里的巡逻单位已被整体禁用，不在名单里）。</summary>
        void ClearEnemies()
        {
            foreach (var d in DogAI.All.ToArray())
            {
                if (d == null) continue;
                d.gameObject.SetActive(false); // 立刻从 DogAI.All 里移除
                Destroy(d.gameObject);
            }
            foreach (var d in DroneAI.All.ToArray())
            {
                if (d == null) continue;
                d.gameObject.SetActive(false);
                Destroy(d.gameObject);
            }
            foreach (var d in EliteAI.All.ToArray())
            {
                if (d == null) continue;
                d.gameObject.SetActive(false);
                Destroy(d.gameObject);
            }
            foreach (var d in GunnerAI.All.ToArray())
            {
                if (d == null) continue;
                d.gameObject.SetActive(false);
                Destroy(d.gameObject);
            }
            foreach (var s in MortarShell.Active.ToArray())
                if (s != null) Destroy(s.gameObject);
        }

        static bool Dead(Health h) => h == null || h.IsDead;

        // ---------- 0. 出生点 ----------

        /// <summary>什么都不做站 6 秒：没有巡逻狗应该发现小队，阶段保持 Infiltration。</summary>
        /// <summary>
        /// 每种角色的"身体"：根离地多高、碰撞体（所有碰撞体合起来的包围盒）多大、身上一共几个碰撞体、根有没有被缩放、
        /// NavMeshAgent 的半径 / 高 / baseOffset（乘上根的缩放之后的实际值）、外观接口里登记了哪些信号灯（各有几个 renderer）。
        /// 换外观（灰盒 → 美术模型）不许动这些数——它们是命中判定、扑咬距离、导航避让用的；信号灯少了，读招的提示就没了。
        /// 期望值是 v0.9.4 灰盒量出来的（那时狗和队友的根是缩放过的方块，agent 的三个数是按缩放折算的）。
        /// </summary>
        void LogBodies()
        {
            string Signals(Component c)
            {
                var rig = c != null ? c.GetComponent<Core.VisualRig>() : null;
                if (rig == null) return "signals=NO RIG";
                if (rig.signals.Length == 0) return "signals=none";
                return "signals=" + string.Join(",", rig.signals.Select(s => $"{s.id}:{rig.Renderers(rig.Index(s.id)).Length}"));
            }
            string Body(string label, Component c)
            {
                if (c == null) return $"{label}: missing";
                Physics.SyncTransforms();
                var cols = c.GetComponentsInChildren<Collider>();
                var b = cols.Length > 0 ? cols[0].bounds : new Bounds(c.transform.position, Vector3.zero);
                foreach (var col in cols) b.Encapsulate(col.bounds);
                float ground = 0f;
                if (UnityEngine.AI.NavMesh.SamplePosition(c.transform.position, out var hit, 12f, UnityEngine.AI.NavMesh.AllAreas)) ground = hit.position.y;
                Vector3 ls = c.transform.lossyScale;
                var ag = c.GetComponent<UnityEngine.AI.NavMeshAgent>();
                string agent = ag == null ? "" :
                    $" agent=({ag.radius * Mathf.Max(Mathf.Abs(ls.x), Mathf.Abs(ls.z)):F3}, {ag.height * Mathf.Abs(ls.y):F2}, {ag.baseOffset * Mathf.Abs(ls.y):F2})";
                return $"{label}: rootAboveNav={c.transform.position.y - ground:F2} box=({b.size.x:F2}, {b.size.y:F2}, {b.size.z:F2}) boxBottomAboveNav={b.min.y - ground:F2} " +
                       $"colliders={cols.Length} rootScale=({ls.x:F2}, {ls.y:F2}, {ls.z:F2}){agent} {Signals(c)}";
            }
            var relay = Objectives.RelayObjective.All.FirstOrDefault();
            var weapon = player.GetComponent<Weapon>();
            // 场景里的巡逻单位都是朝着正轴的（路线是南北 / 东西向），所以包围盒就是碰撞体本身的尺寸
            Log("bodies: " + string.Join("; ", new[]
            {
                Body("dog", sceneDogs.FirstOrDefault()), Body("drone", sceneDrones.FirstOrDefault()), Body("gunner", sceneGunners.FirstOrDefault()),
                Body("elite", sceneElites.FirstOrDefault()), Body("assault", mate), Body("support", support),
                Body("player", player.transform),
                "relay: " + Signals(relay), "viewmodel: " + Signals(weapon != null ? weapon.viewModel : null),
            }) + " (expect every rootScale (1.00, 1.00, 1.00); dog 0.25 box 1.10 cube bottom -0.30 agent (0.550, 1.00, 0.25) head:1,body:1; " +
                "drone box 1.10 cube eye:1,body:1; gunner 0.00 box 0.70 x 1.80 x 0.70 agent (0.350, 1.80, 0.00) head:1; " +
                "elite 0.00 box 1.80 x 2.60 x 1.65 = body + vent, 2 colliders, agent (1.000, 3.20, 0.00) eye:1,vent:1; " +
                "mates 0.81 box 0.65 x 1.80 x 0.65 bottom -0.09 agent (0.325, 1.80, 0.81) body:1; player 0.05 box 0.70 x 1.80 x 0.70; " +
                "relay lamp:1,beam:1; viewmodel body:all its parts)");
        }

        IEnumerator SpawnQuietProbe()
        {
            yield return new WaitForSeconds(1f);
            Shot("selftest_look_spawn.png"); // 画面基线：出生点看出去（月光、暖光灯、远处的 relay 光柱）
            yield return new WaitForSeconds(5f);
            int unaware = sceneDogs.Count(d => d != null && d.IsUnaware);
            int unawareDrones = sceneDrones.Count(d => d != null && d.IsUnaware);
            float maxSuspicion = sceneDogs.Where(d => d != null).Select(d => d.Suspicion)
                .Concat(sceneDrones.Where(d => d != null).Select(d => d.Suspicion))
                .Concat(sceneGunners.Where(g => g != null).Select(g => g.Suspicion)).DefaultIfEmpty(0f).Max();
            Log($"spawn: unawareDogs={unaware}/{sceneDogs.Count} unawareDrones={unawareDrones}/{sceneDrones.Count} " +
                $"unawareGunners={sceneGunners.Count(g => g != null && g.IsUnaware)}/{sceneGunners.Count} " +
                $"dormantElites={sceneElites.Count(e => e != null && e.State == EliteAI.EliteState.Dormant)}/{sceneElites.Count} maxSuspicion={maxSuspicion:F2} phase={GameState.Instance.CurrentPhase} " +
                $"mateShots={(mate != null ? mate.ShotsFired : -1)}+{(support != null ? support.ShotsFired : -1)} squadMembers={SquadRegistry.Members.Count} " +
                $"(expect all unaware, suspicion 0, Infiltration, 0+0 shots, 3 members)");
        }

        // ---------- 1. 潜行：脚步 / 枪声 / 暗杀 / 处决 ----------

        IEnumerator StealthProbe()
        {
            // 先蹲稳再靠近：姿态要等 PlayerMotor 下一次 Update 才生效
            motor.ExternalCrouch = true;
            yield return null;
            yield return null;

            Vector3 p0 = Ground(80f, -90f);
            var d0 = Spawn(p0, Vector3.forward);                    // 面朝 +z
            var d3 = Spawn(Ground(95f, -94f), Vector3.right);       // 离玩家 15 m，背对玩家
            var d4 = Spawn(Ground(40f, -94f), Vector3.left);        // 离玩家 40 m，背对玩家
            if (d0 == null) { Log("stealth: no dog template (AIDirector missing?)"); yield break; }
            PlacePlayer(Ground(80f, -94f), p0);
            MateActive(true);
            if (mate != null) mate.DebugPlace(Ground(80f, -97f));
            yield return new WaitForSeconds(1f);

            bool crouchBehindUnaware = d0.IsUnaware;
            int mateShots = mate != null ? mate.ShotsFired : -1;
            var phaseBefore = GameState.Instance.CurrentPhase;
            bool d3Before = d3.IsUnaware;

            var d0HP = d0.GetComponent<Health>();
            weapon.FireAt(Center(d0));
            yield return new WaitForSeconds(0.4f);

            Log($"stealth A: crouch4mBehindUnaware={crouchBehindUnaware} mateShots={mateShots} " +
                $"phase {phaseBefore}->{GameState.Instance.CurrentPhase} (expect True, 0, Infiltration->Relay)");
            Log($"stealth B: assassinateOneShot={Dead(d0HP)} dog15m unaware {d3Before}->{d3.IsUnaware} reason={d3.DetectReason} " +
                $"dog40mStillUnaware={d4.IsUnaware} (expect True, True->False, loud, True)");

            // 处决未察觉的狗：蹲着贴到 1.8 m
            MateActive(false);
            d3.gameObject.SetActive(false);
            Destroy(d3.gameObject);
            var d4HP = d4.GetComponent<Health>();
            PlacePlayer(Ground(41.8f, -94f), Ground(40f, -94f));
            yield return new WaitForSeconds(0.6f);
            bool closeUnaware = d4.IsUnaware;
            int reserve0 = weapon.Reserve;
            bool executed = melee.DebugExecuteNow();
            yield return null;
            Log($"stealth C: crouch1.8mBehindUnaware={closeUnaware} executed={executed} dead={Dead(d4HP)} " +
                $"reserve {reserve0}->{weapon.Reserve} (expect True, True, True, +{melee.ExecuteAmmoRefund})");

            // 站着：15 m 背后看不见；走到 4 m 背后被脚步声发现
            motor.ExternalCrouch = false;
            Vector3 p2 = Ground(80f, -40f);
            var d2 = Spawn(p2, Vector3.forward);
            PlacePlayer(Ground(80f, -55f), p2);
            yield return new WaitForSeconds(1f);
            bool behind15 = d2.IsUnaware;
            PlacePlayer(Ground(80f, -44f), p2);
            yield return new WaitForSeconds(0.5f);
            Log($"stealth D: standing15mBehindUnaware={behind15} standing4mBehind aware={!d2.IsUnaware} reason={d2.DetectReason} " +
                $"(expect True, True, footsteps)");

            ClearEnemies();
        }

        // ---------- 2. 警觉度与嚎叫 ----------

        IEnumerator SenseProbe()
        {
            MateActive(false);
            playerHP.ResetHP();

            // 22 m 正前方：看得见，但要盯 1.3 s 左右才确认
            Vector3 dp = Ground(80f, -40f);
            Vector3 pp = Ground(80f, -62f);
            PlacePlayer(pp, dp);
            var dog = Spawn(dp, pp - dp);
            yield return new WaitForSeconds(0.5f);
            float s05 = dog.Suspicion;
            bool aware05 = !dog.IsUnaware;
            yield return new WaitForSeconds(1.5f);
            Log($"sense A: at 22 m in view: after 0.5 s suspicion={s05:F2} aware={aware05}; after 2.0 s aware={!dog.IsUnaware} reason={dog.DetectReason} " +
                $"(expect ~0.4 False; True vision)");
            ClearEnemies();

            // 嚎叫：A 被脚步声惊动 → 10 m 外背对的 B 被叫来，35 m 外的 C 不受影响
            Vector3 ap = Ground(80f, -40f);
            var a = Spawn(ap, Vector3.back);
            var b = Spawn(Ground(90f, -40f), Vector3.forward);
            var c = Spawn(Ground(115f, -40f), Vector3.forward);
            PlacePlayer(Ground(80f, -44.5f), ap);
            yield return new WaitForSeconds(1.4f);
            Log($"sense B: A aware={!a.IsUnaware} ({a.DetectReason}); B 10 m away aware={!b.IsUnaware} ({b.DetectReason}); " +
                $"C 35 m away unaware={c.IsUnaware} (expect True footsteps; True pack; True)");
            ClearEnemies();
            playerHP.ResetHP();
        }

        // ---------- 鼠标灵敏度：玩家能选的范围（v0.9.7）----------

        /// <summary>
        /// LookSettings：往下调到头 = 下限，往上调到头 = 上限，出不了范围；调一格 = sensitivityStep；回到 1；存进了 PlayerPrefs。
        /// 只测这个设置本身——真实的鼠标和 [ ] \ 按键自检不碰（自检开着时游戏不读真实键鼠）。测完把玩家原来选的值放回去。
        /// </summary>
        IEnumerator LookSettingsProbe()
        {
            float original = LookSettings.Multiplier(P);
            float changedBefore = LookSettings.ChangedAt;

            LookSettings.Set(P, 1f);
            float oneUp = LookSettings.Step(P, 1);
            float low = 0f, high = 0f;
            for (int i = 0; i < 200; i++) low = LookSettings.Step(P, -1);   // 有上限的循环：到头了每一步都停在头上
            for (int i = 0; i < 200; i++) high = LookSettings.Step(P, 1);
            float beyond = LookSettings.Set(P, P.sensitivityMax * 10f);
            float reset = LookSettings.Set(P, 1f);
            float saved = PlayerPrefs.GetFloat("FPSGan.LookSensitivity", -1f);
            bool stamped = LookSettings.ChangedAt > changedBefore;

            // 给人看的：调到 1.6× 时 HUD 上的调节条长什么样
            LookSettings.Set(P, 1.6f);
            yield return null;
            yield return null;
            Shot("selftest_sensitivity.png");
            yield return null;

            LookSettings.Set(P, original);
            Log($"look: range {P.sensitivityMin:F2}..{P.sensitivityMax:F2} step {P.sensitivityStep:F2}; from 1.00 one step up={oneUp:F2}; all the way down={low:F2} up={high:F2}; " +
                $"set to {P.sensitivityMax * 10f:F0} -> {beyond:F2}; reset={reset:F2} savedInPrefs={saved:F2} changeStamped={stamped}; restored to {LookSettings.Multiplier(P):F2} " +
                $"(expect {1f + P.sensitivityStep:F2}; {P.sensitivityMin:F2} {P.sensitivityMax:F2}; -> {P.sensitivityMax:F2}; 1.00 1.00 True; the player's own setting {original:F2})");
        }

        // ---------- 3. 步枪：伤害 / 换弹 / 移动 / 开镜 / 扩散 / 后坐力 ----------

        IEnumerator WeaponProbe()
        {
            MateActive(false);
            Vector3 pp = Ground(100f, -100f);
            Vector3 tp = Ground(100f, -80f);
            PlacePlayer(pp, tp);

            // 场景里已经没有静态靶，现造一个 60 血的
            var target = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            target.name = "Target_Test";
            target.transform.position = tp + Vector3.up;
            var th = target.AddComponent<Health>();
            th.maxHP = 60f;
            th.ResetHP();
            yield return new WaitForSeconds(0.3f);

            var fb = FindFirstObjectByType<CombatFeedback>();
            int decals0 = fb != null ? fb.DecalCount : 0;
            int mag0 = weapon.MagAmmo;
            float hp0 = th.currentHP;
            for (int i = 0; i < 3; i++)
            {
                weapon.FireAt(Center(th));
                yield return new WaitForSeconds(0.12f);
            }
            int decalsBody = fb != null ? fb.DecalCount - decals0 : -1;
            weapon.FireAt(pp + Vector3.forward * 6f - Vector3.up * 0.1f); // 打地面
            yield return new WaitForSeconds(0.12f);
            int decalsGround = fb != null ? fb.DecalCount - decals0 : -1;
            Log($"rifle: target {hp0}->{th.currentHP} dead={th.IsDead} mag {mag0}->{weapon.MagAmmo} " +
                $"decals after 3 body hits +{decalsBody}, after 1 ground hit +{decalsGround} (expect 60->0, mag -4, +0 then +1)");
            Destroy(target);

            for (int guard = 0; weapon.MagAmmo > 0 && guard < 60; guard++)
            {
                weapon.FireAt(tp + Vector3.up * 8f);
                yield return new WaitForSeconds(60f / weapon.RoundsPerMinute + 0.02f);
            }
            int reserve0 = weapon.Reserve;
            weapon.StartReload();
            yield return new WaitForSeconds(weapon.ReloadTime + 0.3f);
            Log($"reload: mag={weapon.MagAmmo} reserve {reserve0}->{weapon.Reserve} (expect mag={weapon.MagSize}, reserve -{weapon.MagSize})");

            Vector3 start = player.transform.position;
            motor.UseExternalMove = true;
            motor.ExternalMove = Vector3.forward;
            yield return new WaitForSeconds(1f);
            motor.ExternalMove = Vector3.zero;
            Log($"move: {Vector3.Distance(start, player.transform.position):F2} m in 1 s (expect ~{motor.WalkSpeed})");

            // 跳跃：原地跳一次，量高度、滞空、空中的散布，空中不能再跳；再顶着一块和矮掩体一样高（1.1 m）的盒子往前跳，上不去
            yield return new WaitForSeconds(0.5f);
            float jumpY0 = player.transform.position.y;
            float standSpread = weapon.CurrentSpreadDeg;
            bool jumped = motor.Jump();
            bool secondJump = false, leftGround = false;
            float peak = 0f, airSpread = 0f, airTime = -1f, j0 = Time.time;
            while (Time.time - j0 < 2f)
            {
                yield return null;
                peak = Mathf.Max(peak, player.transform.position.y - jumpY0);
                if (!motor.IsGrounded)
                {
                    if (!leftGround) secondJump = motor.Jump();
                    leftGround = true;
                    airSpread = Mathf.Max(airSpread, weapon.CurrentSpreadDeg);
                }
                else if (leftGround)
                {
                    airTime = Time.time - j0;
                    break;
                }
            }
            Vector3 jp = player.transform.position;
            var lowCover = GameObject.CreatePrimitive(PrimitiveType.Cube);
            lowCover.name = "TestLowCover";
            lowCover.transform.position = new Vector3(jp.x, 0.55f, jp.z + 1.5f);
            lowCover.transform.localScale = new Vector3(3f, 1.1f, 0.6f);
            Physics.SyncTransforms();
            motor.ExternalMove = Vector3.forward;
            yield return new WaitForSeconds(0.25f);   // 先走到贴着它
            motor.Jump();
            float coverPeak = 0f, c0 = Time.time;
            while (Time.time - c0 < 1.2f)
            {
                yield return null;
                coverPeak = Mathf.Max(coverPeak, player.transform.position.y - jumpY0);
            }
            motor.ExternalMove = Vector3.zero;
            float endHeight = player.transform.position.y - jumpY0;
            float advanced = player.transform.position.z - jp.z;
            Destroy(lowCover);
            yield return null;
            Log($"jump: accepted={jumped} peak={peak:F2} m airTime={airTime:F2} s secondJumpInTheAir={secondJump} spread standing {standSpread:F2} -> in the air {airSpread:F2} deg; " +
                $"walking into a 1.1 m low cover and jumping: peak={coverPeak:F2} m, ended {endHeight:F2} m above the ground after advancing {advanced:F2} m " +
                $"(expect True, ~{P.jumpHeight:F2}, ~{2f * Mathf.Sqrt(2f * P.jumpHeight / -motor.gravity):F2}, False, {P.hipSpreadDeg:F2} -> {P.hipSpreadDeg * P.airSpreadMultiplier:F2}; " +
                $"~{P.jumpHeight:F2}, ~0.00 = it cannot be climbed, < 1.2 = stopped by it)");

            // 开镜。前方 18 m 放一个不参与玩法的柱子，截图时有个参照物
            var marker = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            marker.name = "AimMarker";
            marker.transform.position = player.transform.position + player.transform.forward * 18f + Vector3.up;
            Destroy(marker.GetComponent<Collider>());
            yield return new WaitForSeconds(1.5f); // 等扩散恢复
            float hipSpread = weapon.CurrentSpreadDeg;
            float hipFov = weapon.cam.fieldOfView;
            Shot("selftest_hip.png");
            yield return null;
            weapon.ExternalAim = true;
            yield return new WaitForSeconds(0.4f);
            float adsSpread = weapon.CurrentSpreadDeg;
            float adsFov = weapon.cam.fieldOfView;
            Shot("selftest_ads.png");
            yield return null;
            start = player.transform.position;
            motor.ExternalMove = Vector3.forward;
            yield return new WaitForSeconds(1f);
            motor.ExternalMove = Vector3.zero;
            float adsMove = Vector3.Distance(start, player.transform.position);
            weapon.ExternalAim = false;
            yield return new WaitForSeconds(0.4f);
            Log($"ads: spread {hipSpread:F2}->{adsSpread:F2} deg, fov {hipFov:F0}->{adsFov:F0}, aimBlend back to {weapon.AimBlend:F1}, " +
                $"moved {adsMove:F2} m in 1 s while aiming (expect {P.hipSpreadDeg:F2}->{P.hipSpreadDeg * P.adsSpreadMultiplier:F2}, 60->{P.adsFov:F0}, 0.0, ~{motor.AimMoveSpeed})");

            // 连射：扩散变大、镜头上跳；停火后都恢复。
            // 逐帧取峰值：两发之间扩散和后坐力都在回落，只在某一刻采一次会低估
            float burstSpread = 0f, burstRecoil = 0f;
            int burstShots = 0;
            float burstEnd = Time.time + 1.5f;
            while (Time.time < burstEnd && burstShots < 8)
            {
                if (weapon.FireAt(tp + Vector3.up * 8f) && ++burstShots == 6) Shot("selftest_burst.png");
                yield return null;
                burstSpread = Mathf.Max(burstSpread, weapon.CurrentSpreadDeg);
                burstRecoil = Mathf.Max(burstRecoil, motor.RecoilPitchDeg);
            }
            float tailEnd = Time.time + 0.15f; // 镜头是"先顶上去再回落"，峰值出现在最后一发之后
            while (Time.time < tailEnd)
            {
                yield return null;
                burstSpread = Mathf.Max(burstSpread, weapon.CurrentSpreadDeg);
                burstRecoil = Mathf.Max(burstRecoil, motor.RecoilPitchDeg);
            }
            yield return new WaitForSeconds(1.5f);
            Log($"burst: {burstShots} shots, peak spread={burstSpread:F2} deg, peak recoilPitch={burstRecoil:F2} deg; 1.5 s later spread={weapon.CurrentSpreadDeg:F2} " +
                $"recoilPitch={motor.RecoilPitchDeg:F2} (expect 8 shots, spread well above {hipSpread:F2}, recoil > 2, then back to {hipSpread:F2} and ~0)");

            motor.UseExternalMove = false;
            Destroy(marker);
        }

        // ---------- 4. 狗：视觉发现 → 绕侧 → 扑咬 → 弹反 → 处决 ----------

        IEnumerator DogProbe()
        {
            MateActive(false);       // 否则狗还没扑到就被队友打死
            playerHP.ResetHP();

            // 狗在玩家正前方 13 m、面朝玩家：超出脚步声半径，只能靠视觉发现。组里排第 2，应该走绕侧
            Vector3 pp = Ground(100f, -60f);
            Vector3 dp = Ground(100f, -47f);
            PlacePlayer(pp, dp);
            var dog = Spawn(dp, pp - dp, groupSize: 2, groupIndex: 1);

            var seen = new List<string>();
            bool parrySeen = false;
            int pounces = 0;
            float hp0 = playerHP.currentHP;
            var last = dog.State;

            for (int i = 0; i < 350 && dog != null; i++)   // 最多约 7 s
            {
                var s = dog.State;
                if (!seen.Contains(s.ToString())) seen.Add(s.ToString());
                if (s == DogAI.DogState.Pounce && last != DogAI.DogState.Pounce) pounces++;
                if (dog.IsParryWindow) parrySeen = true;
                last = s;
                yield return new WaitForSeconds(0.02f);
            }

            Log($"dogs: states=[{string.Join(",", seen)}] detectedBy={(dog != null ? dog.DetectReason : "?")} parryWindow={parrySeen} " +
                $"pounces={pounces} playerHP {hp0}->{playerHP.currentHP} " +
                $"(expect Patrol,Alert,Chase,Flank,Windup,Pounce,Recover; vision; True; HP loss = {D.pounceDamage} per pounce that lands)");

            if (dog != null) yield return ParryProbe(dog);
            ClearEnemies();
            yield return LateParryProbe();
            ClearEnemies();
        }

        /// <summary>
        /// "按晚了"的弹反：等到弹反窗口快结束（离起跳不到 0.06 s）才按 V。猛击有 0.15 s 前摇，等它落下狗早就起跳了；
        /// 弹反在按下的那一刻就生效，所以狗应该当场被打翻，玩家不掉血。
        /// </summary>
        IEnumerator LateParryProbe()
        {
            yield return new WaitForSeconds(P.slamCooldown + 0.2f); // 上一个探针刚用过猛击
            playerHP.ResetHP();
            Vector3 pp = Ground(100f, -60f);
            Vector3 dp = Ground(100f, -50f);
            PlacePlayer(pp, dp);
            var dog = Spawn(dp, pp - dp);
            int perfect0 = melee.PerfectSlams;

            bool pressed = false, launchedBeforeResolve = false, shot = false;
            float distAtWindow = -1f;
            float deadline = Time.time + 8f;
            while (Time.time < deadline && dog != null)
            {
                if (dog.IsParryWindow && !shot)
                {
                    shot = true;
                    distAtWindow = Vector3.Distance(dog.transform.position, player.transform.position);
                    Shot("selftest_parry.png");
                }
                if (dog.IsParryWindow && dog.WindupProgress >= 0.93f)
                {
                    Vector3 to = dog.transform.position - player.transform.position;
                    to.y = 0f;
                    player.transform.rotation = Quaternion.LookRotation(to);
                    pressed = melee.TrySlam();
                    break;
                }
                yield return null;
            }
            float waitEnd = Time.time + 0.6f;
            while (Time.time < waitEnd && dog != null)
            {
                if (melee.IsWindup && dog.State == DogAI.DogState.Pounce) launchedBeforeResolve = true;
                yield return null;
            }

            Log($"parry late: firstWindupDistance={distAtWindow:F2} m pressed={pressed} dogLeaptBeforeSlamLanded={launchedBeforeResolve} " +
                $"knockedDown={(dog != null && dog.IsKnockedDown)} perfectSlams +{melee.PerfectSlams - perfect0} playerHP {playerHP.currentHP} " +
                $"(expect ~{D.windupCloseDistance} m, True, False = knocked down the instant V was pressed, True, +1, HP 100)");
        }

        /// <summary>等到弹反窗口出现的那一帧，在原地出猛击：验证"够得着 → 打翻 → 可处决 → 处决返弹"。</summary>
        IEnumerator ParryProbe(DogAI dog)
        {
            var dogHP = dog.GetComponent<Health>();
            playerHP.ResetHP();

            bool caught = false;
            float deadline = Time.time + 8f;
            while (Time.time < deadline && dog != null)
            {
                if (dog.IsParryWindow) { caught = true; break; }
                yield return null;
            }
            if (!caught || dog == null) { Log("parry: window not caught within 8 s"); yield break; }

            Vector3 to = dog.transform.position - player.transform.position;
            to.y = 0f;
            float distAtWindow = to.magnitude;
            player.transform.rotation = Quaternion.LookRotation(to);
            Physics.SyncTransforms();

            int reserve0 = weapon.Reserve;
            float dogHP0 = dogHP.currentHP;
            int reachHits = melee.DebugSlamNow(); // 在原地出手：这就是真实游玩时的距离
            bool knocked = dog.IsKnockedDown;
            int reserve1 = weapon.Reserve;
            float dogHP1 = dogHP.currentHP;

            Vector3 close = dog.transform.position - to.normalized * 1.2f;
            PlacePlayer(Ground(close.x, close.z), dog.transform.position);
            bool executed = melee.DebugExecuteNow();
            yield return null;

            Log($"parry: distAtWindow={distAtWindow:F2} m reachFromThere={(reachHits > 0)} knockedDown={knocked} dogHP {dogHP0}->{dogHP1} " +
                $"reserve {reserve0}->{reserve1} | executed={executed} dogDead={Dead(dogHP)} reserve ->{weapon.Reserve} " +
                $"(expect reach True, knocked True, +{melee.PerfectSlamAmmo}, executed True, dead True, +{melee.ExecuteAmmoRefund})");
        }

        // ---------- 5. 躲扑咬：闪白后变向躲得掉，一直朝一个方向跑躲不掉 ----------

        IEnumerator DodgeProbe()
        {
            MateActive(false);

            // A：站着不动，等弹反窗口（方向已锁定）出现的那一帧横移 3.5 m
            playerHP.ResetHP();
            Vector3 pp = Ground(100f, -60f);
            Vector3 dp = Ground(100f, -50f);
            PlacePlayer(pp, dp);
            var dog = Spawn(dp, pp - dp);
            bool caught = false;
            float deadline = Time.time + 8f;
            while (Time.time < deadline && dog != null)
            {
                if (dog.IsParryWindow) { caught = true; break; }
                yield return null;
            }
            if (caught)
            {
                Vector3 side = Vector3.Cross(Vector3.up, (player.transform.position - dog.transform.position).normalized);
                Vector3 to = player.transform.position + side * 3.5f;
                motor.Teleport(new Vector3(to.x, 0.1f, to.z));
                yield return new WaitForSeconds(D.parryWindowLast + D.pounceDuration + 0.4f);
            }
            Log($"dodge A: windowCaught={caught} sidestep 3.5 m after the flash -> playerHP {playerHP.currentHP} (expect True, 100 = pounce missed)");
            ClearEnemies();

            // B：从头到尾朝一个方向匀速横移，狗按速度预判落点，应该还是会被扑中
            playerHP.ResetHP();
            pp = Ground(80f, -80f);
            dp = Ground(80f, -72f);
            PlacePlayer(pp, dp);
            dog = Spawn(dp, pp - dp);
            motor.UseExternalMove = true;
            motor.ExternalMove = Vector3.right;
            bool pounced = false;
            var last = dog.State;
            deadline = Time.time + 10f;
            while (Time.time < deadline && dog != null)
            {
                if (last == DogAI.DogState.Pounce && dog.State != DogAI.DogState.Pounce) { pounced = true; break; }
                last = dog.State;
                yield return null;
            }
            motor.ExternalMove = Vector3.zero;
            motor.UseExternalMove = false;
            Log($"dodge B: strafing in a straight line, pounceHappened={pounced} playerHP {playerHP.currentHP} " +
                $"(expect True, {100f - D.pounceDamage} = the pounce led the target and landed)");
            ClearEnemies();
            playerHP.ResetHP();
        }

        // ---------- 6. relay：锁定 / 衰减 / 切断 ----------

        IEnumerator RelayProbe()
        {
            var a = RelayObjective.All.FirstOrDefault(r => r.relayId == "A");
            var b = RelayObjective.All.FirstOrDefault(r => r.relayId == "B");
            var gs = GameState.Instance;
            if (a == null || b == null) { Log($"relay: a={(a != null)} b={(b != null)}"); yield break; }

            b.DebugHold(1f);
            bool bLocked = b.Progress <= 0f && !b.IsCut && b.IsLocked;

            // alert（切断 A）：还没察觉的巡逻单位离开路线去搜索。放在 50 m 外、背对玩家，不会自己发现玩家
            ClearEnemies();
            var patrolDog = Spawn(Ground(115f, -35f), Vector3.right);
            var patrolDrone = SpawnDrone(new Vector3(120f, DR.patrolHeight, -35f), Vector3.right);
            yield return new WaitForSeconds(0.2f); // 它们在 Start 里才订阅"relay 切断"
            string before = $"{(patrolDog != null ? patrolDog.State.ToString() : "?")},{(patrolDrone != null ? patrolDrone.State.ToString() : "?")}";

            float half = a.Duration * 0.5f;
            a.DebugHold(half);
            float mid = a.Progress;
            a.DebugRelease(2f);
            float afterDecay = a.Progress;
            a.DebugHold(a.Duration);
            yield return new WaitForSeconds(0.1f);

            Log($"relay: duration={a.Duration:F1} s bLockedBeforeA={bLocked} A progress {mid:F2}->{afterDecay:F2} after 2 s released " +
                $"aCut={a.IsCut} alert={gs.Alert} relaysCut={gs.RelaysCut} bUnlocked={!b.IsLocked} alarmRaisedByDebugHold={a.HasRaisedAlarm} " +
                $"(expect True, 0.50->0.30, True, True, 1, True, False)");
            Log($"alert: patrol dog,drone {before} -> {(patrolDog != null ? patrolDog.State.ToString() : "?")},{(patrolDrone != null ? patrolDrone.State.ToString() : "?")} " +
                $"stillUnaware={(patrolDog != null && patrolDog.IsUnaware && patrolDrone != null && patrolDrone.IsUnaware)} " +
                $"(expect Patrol,Patrol -> Investigate,Search, True)");
            ClearEnemies();
        }

        // ---------- 7. relay 警报：预兆 / 巡逻变搜索 / 打断 / 遭遇卡 ----------

        IEnumerator AlarmProbe()
        {
            var b = RelayObjective.All.FirstOrDefault(r => r.relayId == "B");
            var director = AIDirector.Instance;
            if (b == null || director == null) { Log($"alarm: relayB={(b != null)} director={(director != null)}"); yield break; }
            var tuning = director.config != null ? director.config.alarm : AlarmTuning.Default;

            MateActive(false);
            ClearEnemies();
            playerHP.ResetHP();

            Vector3 rp = b.transform.position;
            PlacePlayer(Ground(rp.x, rp.z - 2f), rp);
            // 35 m 外一只背对玩家的巡逻狗：警报响起后应该转为向 relay 搜索（investigateRadius 内）
            var patrol = Spawn(Ground(rp.x + 35f, rp.z), Vector3.right);
            yield return new WaitForSeconds(0.3f);

            // 这个探针要看 Director 的真实反应：解冻，从干净的 build-up 开始，不补散兵
            director.DebugFreeze(false);
            director.DebugRestart(false);

            int cards0 = director.CardHistory.Count;
            int spawned = -1;
            float minSpawnDist = float.MaxValue;
            System.Action<RelayObjective, int> onWave = (relay, count) =>
            {
                spawned = count;
                foreach (var e in EnemyRegistry.All)
                {
                    if (!IsDirectorSpawn(e)) continue;
                    Vector3 to = e.transform.position - player.transform.position;
                    to.y = 0f;
                    minSpawnDist = Mathf.Min(minSpawnDist, to.magnitude);
                }
            };
            AIDirector.WaveSpawned += onWave;

            b.ExternalHold = true;
            yield return new WaitForSeconds(0.4f);
            bool interacting = b.IsInteracting;
            bool raised = b.HasRaisedAlarm;
            var stateAfterAlarm = director.State;
            float tell = director.TellRemaining;
            var patrolState = patrol != null ? patrol.State.ToString() : "?";
            float progress0 = b.Progress;

            // 读条时挨打：打断
            playerHP.TakeDamage(5f, player.transform.position, Vector3.up, gameObject);
            yield return null;
            yield return null;
            bool interrupted = b.InterruptRemaining > 0f && !b.IsInteracting;

            yield return new WaitForSeconds(director.TellRemaining + 0.4f);
            AIDirector.WaveSpawned -= onWave;
            b.ExternalHold = false;

            int aware = EnemyRegistry.All.Count(e => IsDirectorSpawn(e) && !e.IsUnaware);
            string card = director.CardHistory.Count > cards0 ? director.CardHistory[director.CardHistory.Count - 1] : "none";
            Log($"alarm A: holding={interacting} alarmRaised={raised} director={stateAfterAlarm} tellRemaining={tell:F1} s patrolDog={patrolState} progress={progress0:F2} " +
                $"interruptedByDamage={interrupted} (expect True, True, Peak, ~2.6, Investigate, ~0.05, True)");
            Log($"alarm B: cards +{director.CardHistory.Count - cards0} ({card}) spawned={spawned} awareOnSpawn={aware} " +
                $"minSpawnDistance={minSpawnDist:F1} m awareThreat={EnemyRegistry.AwareThreatPoints()} " +
                $"(expect +1, a card id, > 0, all aware, >= {tuning.spawnMinDistance}, <= {tuning.maxAwareThreat})");

            director.DebugFreeze(true); // 后面的探针都在 Director 冻住的状态下跑
            ClearEnemies();
            playerHP.ResetHP();
        }

        // ---------- Director：压力值 / 三态机 / 遭遇卡 / 散兵预算 ----------

        IEnumerator DirectorProbe()
        {
            var dir = AIDirector.Instance;
            if (dir == null) { Log("director: no AIDirector"); yield break; }
            var DT = dir.config != null ? dir.config.director : DirectorTuning.Default;
            var AT = dir.config != null ? dir.config.alarm : AlarmTuning.Default;
            var mateHP = mate != null ? mate.GetComponent<Health>() : null;
            int capIndex = Mathf.Clamp(GameState.Instance.RelaysCut, 0, DT.capBase.Length - 1);
            float capBase = DT.capBase[capIndex];
            // 测试区里离刷怪点（B1、B4）够近的一个位置：Director 只用玩家 60 m 内的刷怪点
            Vector3 spot = Ground(80f, -60f), mateSpot = Ground(78f, -62f);

            ClearEnemies();
            MateActive(true);
            yield return null;
            if (mateHP != null && mateHP.IsDead) mate.Redeploy(mateSpot);
            yield return null;
            if (mateHP != null) mateHP.ResetHP();
            playerHP.ResetHP();
            weapon.RefillAll();
            PlacePlayer(spot, Ground(80f, -40f));
            if (mate != null) mate.DebugPlace(mateSpot);
            yield return null;

            // A：压力值的四项，一项一项地加。Director 冻着，只手动采样
            dir.DebugFreeze(true);
            dir.DebugRestart(false);
            dir.DebugSample();
            string p0 = Terms(dir);

            float fullHP = playerHP.maxHP + (mateHP != null ? mateHP.maxHP : 0f);
            playerHP.TakeDamage(40f, player.transform.position, Vector3.up, gameObject);
            dir.DebugSample();
            float a1 = dir.PLoss, expectA = 40f / (fullHP * DT.lossFullAt);

            weapon.DebugSetAmmo(5, 0);
            dir.DebugSample();
            float b1 = dir.PLowAmmo;

            float c1 = 0f;
            if (mateHP != null)
            {
                mateHP.TakeDamage(9999f, mate.transform.position, Vector3.up, gameObject);
                yield return null;
                dir.DebugSample();
                c1 = dir.PDowned;
            }

            dir.DebugSupplyAge(DT.noSupplySeconds * 0.5f);
            dir.DebugSample();
            float d1 = dir.PNoSupply;
            float pAll = dir.P;
            // 队友倒下时掉的血也算进了 a：按现在的四项重新加权，核对 P 的算法
            float expectP = DT.weightLoss * dir.PLoss + DT.weightLowAmmo * b1 + DT.weightDowned * c1 + DT.weightNoSupply * d1;
            Log($"director A: fresh {p0}; player -40 hp -> a={a1:F2}; ammo 5/120 -> b={b1:F2}; mate down -> c={c1:F2}; no supply for {DT.noSupplySeconds * 0.5f:F0} s -> d={d1:F2}; " +
                $"P={pAll:F2} (expect all 0; a={expectA:F2}; b=1.00; c=0.50; d=0.50; P={expectP:F2} = weighted sum of the four)");

            // 把小队恢复原样
            if (mateHP != null && mateHP.IsDead) mate.Redeploy(mateSpot);
            yield return null;
            if (mateHP != null) mateHP.ResetHP();
            playerHP.ResetHP();
            weapon.RefillAll();

            // B：三态机走一整圈。build-up → 触发点 → peak（预兆 → 发卡）→ 卡清完 → relax → build-up
            var seen = new List<string>();
            System.Action<AIDirector.DirectorState> onState = s => seen.Add($"{s}({dir.StateReason})");
            AIDirector.StateChanged += onState;
            int tells = 0;
            System.Action<RelayObjective, float> onTell = (r, s) => tells++;
            AIDirector.TellStarted += onTell;

            dir.DebugFreeze(false);
            dir.DebugRestart(false);
            seen.Clear();
            float cap0 = dir.Cap;
            dir.DebugAge(DT.buildUpMax * 0.5f);
            yield return null;
            float capMid = dir.Cap;

            int cards0 = dir.CardHistory.Count;
            dir.DebugTrigger("probe");
            yield return null;
            yield return null;
            var afterTrigger = dir.State;
            float tell = dir.TellRemaining;
            float capPeak = dir.Cap;

            float deadline = Time.time + AT.tellSeconds + 3f;
            while (dir.CardHistory.Count == cards0 && Time.time < deadline) yield return null;
            float cardAfter = dir.StateTime;
            string card = dir.CardHistory.Count > cards0 ? dir.CardHistory[dir.CardHistory.Count - 1] : "none";
            int cardEnemies = EnemyRegistry.All.Count(e => IsDirectorSpawn(e));
            int threatAfterCard = EnemyRegistry.AwareThreatPoints();
            yield return null;

            ClearEnemies(); // 这张卡的敌人"打完了"
            yield return null;
            yield return null;
            var afterClear = dir.State;
            float capRelax = dir.Cap;

            dir.DebugTrigger("too early"); // relax 的头 10 s：不算数
            yield return null;
            yield return null;
            var afterEarly = dir.State;

            dir.DebugAge(DT.relaxMin + 1f);
            yield return null;
            yield return null;
            var afterRelax = dir.State;
            Log($"director B: {string.Join(" > ", seen)}; after trigger={afterTrigger} tell={tell:F1} s tells={tells}; card '{card}' after {cardAfter:F1} s with {cardEnemies} enemies, threat {threatAfterCard}; " +
                $"card cleared -> {afterClear}; trigger in early relax -> {afterEarly}; relax aged -> {afterRelax} " +
                $"(expect Peak(probe) > Relax(wave cleared) > BuildUp(relaxed); Peak ~{AT.tellSeconds:F1} 1; a card ~{AT.tellSeconds:F1} s, > 0, <= {AT.maxAwareThreat}; Relax; Relax; BuildUp)");
            Log($"director C: cap build-up 0 s={cap0:F1}, {DT.buildUpMax * 0.5f:F0} s={capMid:F1}, peak={capPeak:F1}, relax={capRelax:F1} " +
                $"(expect {capBase * DT.buildUpStart:F1}, {capBase * (DT.buildUpStart + DT.buildUpEnd) * 0.5f:F1}, {capBase * DT.peakFactor:F1}, {capBase * DT.relaxFactor:F1} " +
                $"= capBase[{capIndex}] {capBase:F0} x state factor)");

            // D：抽卡规则。连着走 4 次 peak：相邻两张不重复；每张落地后威胁点都在硬上限以内
            dir.DebugRestart(false);
            var chain = new List<string>();
            bool fits = true;
            for (int i = 0; i < 4; i++)
            {
                dir.DebugTrigger("chain " + i);
                deadline = Time.time + AT.tellSeconds + 3f;
                int n0 = dir.CardHistory.Count;
                while (dir.CardHistory.Count == n0 && Time.time < deadline) yield return null;
                if (dir.CardHistory.Count > n0) chain.Add(dir.CardHistory[dir.CardHistory.Count - 1]);
                if (EnemyRegistry.AwareThreatPoints() > AT.maxAwareThreat) fits = false;
                ClearEnemies();
                yield return null;
                yield return null;              // 卡清完 → relax
                dir.DebugAge(DT.relaxMin + 1f); // relax 熬过去 → build-up
                yield return null;
                yield return null;
            }
            bool noRepeat = true;
            for (int i = 1; i < chain.Count; i++) if (chain[i] == chain[i - 1]) noRepeat = false;
            Log($"director D: 4 peaks in a row drew [{string.Join(",", chain)}] distinct={chain.Distinct().Count()} noBackToBackRepeat={noRepeat} threatWithinCap={fits} " +
                $"blackout={GameState.Instance.Blackout} ambushDrawable={dir.DebugCanDraw("ambush")} ambushDrawn={chain.Contains("ambush")} " +
                $"(expect 4 cards, True, True; distinct is usually 3-4 because unseen cards are favoured, at least 2; False, False, False = the ambush card needs the blackout)");

            // E：散兵。build-up 里场上低于 Cap 就补一组，然后进冷却；P 高的时候不补
            dir.DebugRestart(true);
            int groups0 = dir.TrickleGroups;
            deadline = Time.time + DT.checkInterval + 1.5f;
            while (dir.TrickleGroups == groups0 && Time.time < deadline) yield return null;
            int groups1 = dir.TrickleGroups - groups0;
            int trickled = EnemyRegistry.All.Count(e => IsDirectorSpawn(e));
            int threat = EnemyRegistry.AwareThreatPoints();
            float capNow = dir.Cap;
            ClearEnemies(); // 马上清掉：别让它们跑过来咬人
            yield return new WaitForSeconds(DT.checkInterval + 0.5f);
            int groups2 = dir.TrickleGroups - groups0; // 场上又空了，但还在冷却里：不会马上补第二组

            // 把 P 顶到暂停线以上：玩家重伤、弹药见底、队友倒下、很久没补给
            playerHP.ResetHP();
            dir.DebugRestart(true);
            playerHP.TakeDamage(playerHP.maxHP * 0.9f, player.transform.position, Vector3.up, gameObject);
            weapon.DebugSetAmmo(3, 0);
            if (mateHP != null) mateHP.TakeDamage(9999f, mate.transform.position, Vector3.up, gameObject);
            dir.DebugSupplyAge(DT.noSupplySeconds);
            dir.DebugSample();
            float pHigh = dir.P;
            int groups3 = dir.TrickleGroups;
            yield return new WaitForSeconds(DT.checkInterval + 0.5f);
            int heldGroups = dir.TrickleGroups - groups3;
            Log($"director E: build-up with nothing alive: trickle groups +{groups1} ({trickled} enemies, threat {threat}, cap {capNow:F1}); cleared, {DT.checkInterval + 0.5f:F1} s later +{groups2}; " +
                $"P={pHigh:F2} -> trickle groups +{heldGroups} (expect +1, 1-3 enemies, threat <= cap; still +1 = group cooldown; P >= {DT.pauseSpawnsAtP:F2} -> +0)");

            AIDirector.StateChanged -= onState;
            AIDirector.TellStarted -= onTell;
            dir.DebugFreeze(true);
            ClearEnemies();
            if (mateHP != null && mateHP.IsDead) mate.Redeploy(mateSpot);
            yield return null;
            if (mateHP != null) mateHP.ResetHP();
            playerHP.ResetHP();
            weapon.RefillAll();
            MateActive(false);
        }

        static string Terms(AIDirector d) => $"P={d.P:F2} (a={d.PLoss:F2} b={d.PLowAmmo:F2} c={d.PDowned:F2} d={d.PNoSupply:F2})";

        // ---------- 4b. 打击感：镜头震动 / 枪口闪光 / 火花（v0.9.2）----------

        /// <summary>
        /// A 朝 8 m 外的地面开一枪：枪口闪光和那盏灯亮起、约 0.05 s 后熄灭，落点溅火花；镜头在抖，但准星指的方向一点没变。
        /// B 连射 10 发：震动量不超过 fireShakeCap；停火 1 s 后归零，相机回到原位。
        /// C 8 m 外 / 45 m 外各落一发炮弹（人不在圈里）；自己挨 15 点伤害。
        /// </summary>
        IEnumerator FeelProbe()
        {
            var fb = FindFirstObjectByType<CombatFeedback>();
            if (fb == null) { Log("feel: no CombatFeedback"); yield break; }
            var F = weapon.config != null ? weapon.config.feel : FeelTuning.Default;

            ClearEnemies();
            MateActive(false);
            Vector3 pp = Ground(100f, -100f);
            PlacePlayer(pp, pp + Vector3.forward);
            playerHP.ResetHP();
            weapon.RefillAll();
            yield return new WaitForSeconds(1.2f);     // 之前留下的震动先掉光
            Transform eye = motor.cameraPivot, camT = weapon.cam.transform;
            Vector3 ground = pp + Vector3.forward * 8f;

            // A
            float trauma0 = fb.Trauma;
            bool fired = weapon.FireAt(ground);
            bool flashOn = fb.MuzzleFlashOn, lightOn = fb.MuzzleLightOn;
            float traumaShot = fb.Trauma - trauma0;
            float flashFor = 0f, aimError = 0f, peakRoll = 0f, peakOffset = 0f, t0 = Time.time;
            int sparks = 0;
            while (Time.time - t0 < 0.4f)
            {
                yield return null;
                if (fb.MuzzleFlashOn) flashFor = Time.time - t0;
                aimError = Mathf.Max(aimError, Vector3.Angle(camT.forward, eye.forward));
                peakRoll = Mathf.Max(peakRoll, Mathf.Abs(fb.ShakeRollDeg));
                peakOffset = Mathf.Max(peakOffset, fb.ShakeOffset.magnitude);
                sparks = Mathf.Max(sparks, fb.SparksAlive);
            }
            fb.DebugHoldFlash(weapon.muzzle.position, weapon.muzzle.forward, 0.5f);
            yield return null;
            Shot("selftest_feel_muzzle.png");
            yield return new WaitForSeconds(0.6f);
            Log($"feel A: one shot at the ground 8 m ahead: fired={fired} muzzleFlash={flashOn} muzzleLight={lightOn} flash lasted {flashFor:F2} s sparks={sparks} shake +{traumaShot:F2}; " +
                $"while shaking: roll up to {peakRoll:F2} deg, offset up to {peakOffset * 100f:F1} cm, crosshair direction off by {aimError:F3} deg " +
                $"(expect True True True ~{F.muzzleFlashLife:F2} {F.impactSparks} +{F.fireShake:F2}; roll and offset > 0; 0.000 = the shake never moves where the bullets go)");

            // B
            float peakTrauma = 0f, burstRoll = 0f;
            for (int i = 0; i < 10; i++)
            {
                weapon.FireAt(ground);
                float next = Time.time + 60f / weapon.RoundsPerMinute + 0.01f;
                while (Time.time < next)
                {
                    peakTrauma = Mathf.Max(peakTrauma, fb.Trauma);
                    burstRoll = Mathf.Max(burstRoll, Mathf.Abs(fb.ShakeRollDeg));
                    yield return null;
                }
            }
            yield return new WaitForSeconds(1f);
            float camDrift = camT.localPosition.magnitude * 100f + Quaternion.Angle(camT.localRotation, Quaternion.identity);
            Log($"feel B: 10-shot burst: shake peaks at {peakTrauma:F2}, roll up to {burstRoll:F2} deg; 1 s after the last shot shake={fb.Trauma:F2} camera off its rest pose by {camDrift:F2} " +
                $"(expect <= {F.fireShakeCap:F2} = firing alone never builds past the cap, roll > 0; 0.00 and 0.00)");

            // C
            float before = fb.Trauma;
            MortarShell.Spawn(pp + Vector3.forward * 8f, 3f, 0f, 0.2f, gameObject);
            yield return new WaitForSeconds(0.35f);
            float nearBlast = fb.Trauma - before;
            yield return new WaitForSeconds(1.2f);
            before = fb.Trauma;
            MortarShell.Spawn(pp + Vector3.forward * 45f, 3f, 0f, 0.2f, gameObject);
            yield return new WaitForSeconds(0.35f);
            float farBlast = fb.Trauma - before;
            yield return new WaitForSeconds(0.5f);
            before = fb.Trauma;
            playerHP.TakeDamage(15f, player.transform.position + Vector3.forward, Vector3.back, gameObject);
            float hurt = fb.Trauma - before;
            playerHP.ResetHP();
            Log($"feel C: shell landing 8 m away: shake +{nearBlast:F2}; 45 m away: +{farBlast:F2}; taking 15 damage: +{hurt:F2} " +
                $"(expect roughly +{F.blastShake * (1f - 8f / F.blastShakeRange) - F.shakeDecay * 0.15f:F2} = {F.blastShake:F1} falling off to 0 at {F.blastShakeRange:F0} m, minus a little decay; +0.00; +{F.hurtShake + 15f * F.hurtShakePerDamage:F2})");
            yield return new WaitForSeconds(0.8f);
        }

        // ---------- 4c. 空投与强力武器（v0.9.2）----------

        /// <summary>
        /// A 投一个箱子：下落时拿不了，落地后走到跟前自动到手——第一把（重机枪），直接换上；步枪的弹匣和备弹不动。
        /// B 重机枪：伤害、射速；打精英正面时护甲只挡一半；换回步枪 / 再换过去；打完自动回到步枪。
        /// C 第二个箱子是磁轨炮：一发打穿排成一条线的两只狗；打精英正面是全额。
        /// D 三个 relay 各找一次落点：都在露天、能走到的地方（自检开着时切 relay 不会自动投，所以这里直接问落点）。
        /// </summary>
        IEnumerator AirdropProbe()
        {
            var service = AirDropService.Instance;
            if (service == null) { Log("airdrop: no AirDropService (RuntimeServices should have created it)"); yield break; }
            var A = weapon.config != null ? weapon.config.airdrop : AirdropTuning.Default;
            if (A.weapons == null || A.weapons.Length < 2) { Log("airdrop: needs at least 2 weapons in CombatConfig.airdrop.weapons"); yield break; }
            PowerWeapon first = A.weapons[service.Dropped % A.weapons.Length], second = A.weapons[(service.Dropped + 1) % A.weapons.Length];

            ClearEnemies();
            MateActive(false);
            Vector3 pp = Ground(100f, -100f);
            PlacePlayer(pp, pp + Vector3.forward);
            playerHP.ResetHP();
            weapon.RefillAll();
            yield return null;
            int mag0 = weapon.MagAmmo, reserve0 = weapon.Reserve;

            // A
            Vector3 dropAt = Ground(100f, -92f);
            var drop = service.DropAt(dropAt);
            float called = Time.time;
            PlacePlayer(pp, dropAt);                           // 先从 8 m 外看一眼：光柱、下落中的箱子、HUD 的标记
            yield return new WaitForSeconds(A.fallSeconds * 0.45f);
            Shot("selftest_airdrop.png");
            yield return new WaitForSeconds(0.3f);
            PlacePlayer(dropAt, dropAt + Vector3.forward);     // 再站到光柱底下等
            yield return new WaitForSeconds(0.3f);
            bool takenWhileFalling = drop == null || drop.Used || weapon.HasPower;
            float t0 = Time.time;
            while (Time.time - t0 < A.fallSeconds + 2f && !weapon.HasPower) yield return null;
            float gotAfter = Time.time - called;
            Log($"airdrop A: crate falling over the player's head: takenWhileFalling={takenWhileFalling}; in hand after {gotAfter:F1} s: {weapon.PowerId} x{weapon.PowerAmmo} using={weapon.UsingPower} " +
                $"rifle mag {mag0}->{weapon.MagAmmo} reserve {reserve0}->{weapon.Reserve} cratesLeft={AirDrop.All.Count} " +
                $"(expect False; ~{A.fallSeconds:F1} s: {first.id} x{first.ammo} True, rifle untouched, 0)");

            // B
            PlacePlayer(pp, pp + Vector3.forward);
            var dummy = Spawn(Ground(100f, -88f), Vector3.forward);
            var dummyHP = dummy.GetComponent<Health>();
            dummyHP.maxHP = 1000f;
            dummyHP.ResetHP();
            dummy.ForceAware(playerHP, "test");            // 已察觉：没有暗杀 ×3
            dummy.OnEmp(dummy.transform.position);         // 瘫痪：站着不动
            yield return new WaitForSeconds(A.switchTime + 0.1f);
            Shot("selftest_airdrop_lmg.png");                  // 手里是重机枪时的 HUD 和枪模
            yield return null;
            int ammoB0 = weapon.PowerAmmo;
            float tB = Time.time;
            int shotsB = 0;
            while (shotsB < 10 && Time.time - tB < 3f)
            {
                if (weapon.FireAt(Center(dummy))) shotsB++;
                yield return null;
            }
            float took = Time.time - tB;
            float perShot = (1000f - dummyHP.currentHP) / Mathf.Max(1, shotsB);
            ClearEnemies();
            var boss = SpawnElite(Ground(100f, -70f), Vector3.back, Ground(100f, -70f));
            boss.DebugAbilities(false, false, false, false);
            yield return new WaitForSeconds(0.4f);
            boss.DebugDelaySummon(999f);
            boss.DebugChargeNow();                         // 冲撞关着：只是把迫击炮往后推
            float bossHP0 = boss.Health.currentHP;
            yield return new WaitForSeconds(0.1f);
            weapon.FireAt(boss.AimPoint);
            float onArmor = bossHP0 - boss.Health.currentHP;
            bool toRifle = weapon.Select(false);
            yield return new WaitForSeconds(A.switchTime + 0.1f);
            bossHP0 = boss.Health.currentHP;
            int magB = weapon.MagAmmo;
            weapon.FireAt(boss.AimPoint);
            float rifleOnArmor = bossHP0 - boss.Health.currentHP;
            bool rifleUsedMag = weapon.MagAmmo == magB - 1;
            bool back = weapon.Select(true);
            string holding = weapon.PowerId;
            int firstLeft = weapon.PowerAmmo;
            Log($"airdrop B: {first.id}: 10 shots in {took:F2} s, {perShot:F0} per shot, ammo {ammoB0}->{ammoB0 - shotsB}; on the elite's armour {onArmor:F1}; switch to the rifle={toRifle}: {rifleOnArmor:F1} on armour, usesItsOwnMag={rifleUsedMag}; " +
                $"switch back={back} holding={holding} " +
                $"(expect ~{9f * 60f / first.roundsPerMinute:F2} s, {first.damage:F0}, -10; {first.damage * Mathf.Lerp(E.armorMultiplier, 1f, first.armorPierce):F1}; True: {P.rifleDamage * E.armorMultiplier:F1}, True; True {first.id})");

            // C
            var drop2 = service.DropAt(pp);
            t0 = Time.time;
            while (Time.time - t0 < A.fallSeconds + 2f && drop2 != null && !drop2.Used) yield return null; // 手里已经有第一把了，不能拿 HasPower 当"拿到了"
            yield return new WaitForSeconds(A.switchTime + 0.1f);
            string heldNow = $"{weapon.PowerId} in slot {weapon.HeldSlot}, the first one still has {weapon.SlotAmmo(0)} rounds";
            bossHP0 = boss.Health.currentHP;
            weapon.FireAt(boss.AimPoint);
            float railOnArmor = bossHP0 - boss.Health.currentHP;
            ClearEnemies();
            yield return null;
            // 两只狗前后排在 20 m 和 22 m 外：从眼睛的高度瞄前面那只的中心，弹道到后面那只时还在它身体里
            var d1 = Spawn(Ground(100f, -80f), Vector3.forward);
            var d2 = Spawn(Ground(100f, -78f), Vector3.forward);
            d1.ForceAware(playerHP, "test");
            d2.ForceAware(playerHP, "test");
            d1.OnEmp(d1.transform.position);
            d2.OnEmp(d2.transform.position);
            yield return new WaitForSeconds(60f / second.roundsPerMinute + 0.1f);
            int ammoC0 = weapon.PowerAmmo;
            bool firedC = weapon.FireAt(Center(d1));
            yield return null;
            yield return null;
            int ammoC1 = weapon.PowerAmmo;
            // 把手里这把打到最后一发：打完自动回到步枪，但另一把还在，按键能换过去
            weapon.DebugSetPowerAmmo(1);
            yield return new WaitForSeconds(60f / second.roundsPerMinute + 0.1f);
            weapon.FireAt(pp + Vector3.forward * 5f + Vector3.up * 30f);
            yield return null;
            bool usingAfter = weapon.UsingPower, hasAfter = weapon.HasPower;
            bool reselect = weapon.Select(true);
            Log($"airdrop C: second crate (taken={(drop2 == null || drop2.Used)}): {heldNow}; on the elite's armour {railOnArmor:F0}; one shot along two dogs in a line: fired={firedC} " +
                $"dog1Dead={!d1.IsAlive} dog2Dead={!d2.IsAlive} ammo {ammoC0}->{ammoC1}; its last round fired: using={usingAfter} hasPower={hasAfter}, switch to what is left={reselect} -> {weapon.PowerId} " +
                $"(expect True: {second.id} in slot 1, {firstLeft} = picking up another gun does not throw the first one away; {second.damage:F0} = armour ignored; True True True, -1; False True, True -> {first.id})");
            ClearEnemies();
            weapon.DebugClearPower();

            // D
            string points = "";
            bool allFound = true;
            foreach (var id in new[] { "A", "B", "C" })
            {
                var relay = RelayObjective.All.FirstOrDefault(r => r.relayId == id);
                if (relay == null) continue;
                PlacePlayer(Ground(relay.transform.position.x, relay.transform.position.z - 2f), relay.transform.position);
                yield return null;
                bool found = service.TryFindDropPoint(relay.transform.position, out var p);
                allFound &= found;
                bool openSky = !Physics.Raycast(p + Vector3.up * 0.3f, Vector3.up, 60f, ~0, QueryTriggerInteraction.Ignore);
                points += $"{id}: found={found} {FlatDist(p, relay.transform.position):F0} m from the relay, openSky={openSky}; ";
            }
            PlacePlayer(pp, pp + Vector3.forward);
            Log($"airdrop D: drop points with the player standing at each relay: {points}hasPowerAfterProbe={weapon.HasPower} " +
                $"(expect every found=True, {A.dropMinDistance:F0}-{A.dropMaxDistance + 1.5f:F0} m, openSky=True; False)");
        }

        // ---------- 8. 队友 ----------

        IEnumerator SquadProbe()
        {
            if (mate == null) { Log("squad: no mate"); yield break; }

            ClearEnemies();
            MateActive(true);
            playerHP.ResetHP();

            Vector3 pp = Ground(100f, -90f);
            PlacePlayer(pp, pp + Vector3.forward);
            mate.DebugPlace(Ground(100f, -106f));        // 16 m 外，应当跟上来
            yield return new WaitForSeconds(3.5f);
            var followState = mate.State;
            float followDist = Vector3.Distance(mate.transform.position, player.transform.position);

            // 一只已经发现小队的狗，从 12 m 外冲过来
            Vector3 dp = Ground(100f, -78f);
            var dog = Spawn(dp, pp - dp);
            dog.ForceAware(playerHP, "test");
            var dh = dog.GetComponent<Health>();
            int shots0 = mate.ShotsFired, hits0 = mate.ShotsHit;
            float dogHP1 = dh.currentHP;
            bool combatSeen = false;
            for (int i = 0; i < 40; i++) // 4 s；狗死后队友会回到 Follow，所以要在过程中采样
            {
                if (mate.State == SquadMate.MateState.Combat) combatSeen = true;
                if (dh != null) dogHP1 = dh.currentHP;
                yield return new WaitForSeconds(0.1f);
            }

            Log($"squad: followState={followState} dist={followDist:F1} (expect Follow, <= {SqT.followRadius:F0}) combatSeen={combatSeen} " +
                $"shots +{mate.ShotsFired - shots0} hits +{mate.ShotsHit - hits0} dogHP 60->{dogHP1} (expect True, shots > 0, hits > 0, HP drops)");
            ClearEnemies();

            // 队友站在正前方 1.2 m：队长照直走，不会被他的身体挡住（两名队友并排停在门口时把 bot 堵死过）
            yield return null;
            PlacePlayer(pp, pp + Vector3.forward);
            mate.DebugPlace(pp + Vector3.forward * 1.2f);
            yield return null;
            yield return null;
            Vector3 w0 = player.transform.position;
            motor.UseExternalMove = true;
            motor.ExternalMove = Vector3.forward;
            yield return new WaitForSeconds(1f);
            motor.ExternalMove = Vector3.zero;
            motor.UseExternalMove = false;
            float walked = FlatDist(player.transform.position, w0);
            Log($"squad pass: mate standing 1.2 m straight ahead, leader walks into him for 1 s: moved {walked:F2} m (expect ~{P.walkSpeed:F1} = not blocked by a teammate's body)");
        }

        // ---------- 8b. 小队指令：跟随 / 坚守 / 集火 / 轮盘 / 掩护 / 协助（SPEC §5.3）----------

        /// <summary>
        /// 两名队友一起出场（别的探针里只有突击位，支援位是禁用的）。
        /// A 跟随：两个人都跟上来；支援位的血量按 CombatConfig.support。
        /// B 坚守：守在坚守点，队长走远了也不跟；点名远处的目标时追出去打，但不离开坚守点 holdLeash 以外。
        /// C 集火：没下令时不打没察觉的敌人；点名之后两个人都打那一只，哪怕有更近的；目标死了 / 到时间，自动回到上一条指令。
        /// D 轮盘：四个方向各选一次。走的是和按键同一套"选中 → 按准星下指令"的代码，不含按键本身。
        /// E 掩护：指令是"跟随"、玩家读 relay C 时，两个人各占一个掩护位；玩家走开就回到跟随。
        /// F 协助：两个人走到 relay 旁边，读条变快；协助期间不开火。
        /// </summary>
        IEnumerator CommandProbe()
        {
            var wheel = player.GetComponent<CommandWheel>();
            var c = RelayObjective.All.FirstOrDefault(r => r.relayId == "C");
            if (mate == null || support == null || wheel == null || c == null || c.IsCut)
            {
                Log($"command: skipped: mate={(mate != null)} support={(support != null)} wheel={(wheel != null)} " +
                    $"relayCUncut={(c != null && !c.IsCut)} (rebuild the scene: BakeNav.Run)");
                yield break;
            }
            var SQ = weapon.config != null ? weapon.config.squad : SquadTuning.Default;
            var SU = weapon.config != null ? weapon.config.support : SupportTuning.Default;
            var RT = weapon.config != null ? weapon.config.relay : RelayTuning.Default;
            var mateHP = mate.GetComponent<Health>();
            var supportHP = support.GetComponent<Health>();
            const SquadMate.MateState Cover = SquadMate.MateState.Cover;

            ClearEnemies();
            MateActive(true);
            support.gameObject.SetActive(true);
            motor.ExternalCrouch = false;
            yield return null;
            if (mateHP.IsDead) mate.Redeploy(Ground(98f, -106f));
            if (supportHP.IsDead) support.Redeploy(Ground(102f, -106f));
            yield return null;

            // A
            SquadOrders.Follow();
            playerHP.ResetHP(); mateHP.ResetHP(); supportHP.ResetHP();
            Vector3 pp = Ground(100f, -90f);
            PlacePlayer(pp, pp + Vector3.forward);
            mate.DebugPlace(Ground(98f, -106f));      // 两个人都在 16 m 外
            support.DebugPlace(Ground(102f, -106f));
            yield return new WaitForSeconds(3.5f);
            Log($"command A: order={SquadOrders.Current}: assault {mate.State} {FlatDist(mate.transform.position, pp):F1} m, " +
                $"support {support.State} {FlatDist(support.transform.position, pp):F1} m from the leader; " +
                $"support maxHP={supportHP.maxHP} squadMembers={SquadRegistry.Members.Count} " +
                $"(expect Follow: Follow <= {SQ.followRadius}, Follow <= {SQ.followRadius}; {SU.maxHP}, 3)");

            // B
            Vector3 hold = Ground(100f, -70f);
            SquadOrders.Hold(hold);
            float deadline = Time.time + 7f;
            while (Time.time < deadline && !(mate.AtPost && support.AtPost)) yield return null;
            bool reached = mate.AtPost && support.AtPost;
            bool realCover = mate.PostIsCover || support.PostIsCover;
            PlacePlayer(Ground(80f, -100f), hold);    // 队长走到 36 m 外
            yield return new WaitForSeconds(2f);
            string stayed = $"{mate.State} {FlatDist(mate.transform.position, hold):F1} m, {support.State} {FlatDist(support.transform.position, hold):F1} m";
            float apart = FlatDist(mate.transform.position, support.transform.position);

            // 31 m 外一只打不死的、还没察觉的狗：点名之后追出去打
            var far = Spawn(Ground(100f, -39f), Vector3.forward);
            var farHP = far.GetComponent<Health>();
            farHP.maxHP = 9999f;
            farHP.ResetHP();
            yield return null;
            int shotsB0 = mate.ShotsFired + support.ShotsFired;
            SquadOrders.Focus(far, SQ.focusSeconds);
            var positioning = SquadOrders.Positioning;
            float maxOut = 0f;
            deadline = Time.time + 3f;
            while (Time.time < deadline)
            {
                maxOut = Mathf.Max(maxOut, Mathf.Max(FlatDist(mate.transform.position, hold), FlatDist(support.transform.position, hold)));
                yield return null;
            }
            int shotsB = mate.ShotsFired + support.ShotsFired - shotsB0;
            ClearEnemies();
            yield return null;
            yield return null;
            Log($"command B: hold at 20 m: bothAtPost={reached} onRealCoverPoints={realCover}; leader 36 m away for 2 s: {stayed} from the hold point, {apart:F1} m apart; " +
                $"focus on a dog 31 m out: standing order={positioning} shots +{shotsB} farthest from the hold point {maxOut:F1} m; target gone -> order={SquadOrders.Current} " +
                $"(expect True False = no cover points in the test area; Hold and Hold within 2.5 m, > 1 m apart; Hold, > 0, more than 4 and at most {SQ.holdLeash + 1f:F0} m; Hold)");

            // C
            SquadOrders.Follow();
            PlacePlayer(pp, pp + Vector3.forward);
            mate.DebugPlace(Ground(98f, -93f));
            support.DebugPlace(Ground(102f, -93f));
            playerHP.ResetHP(); mateHP.ResetHP(); supportHP.ResetHP();
            // 等 B 里的枪声过去，不然新造的狗是被"听见"惊动的
            yield return new WaitForSeconds(Mathf.Max(0f, D.loudMemory - (Time.time - SquadNoise.LastLoudTime)) + 0.5f);
            var near = Spawn(Ground(94f, -80f), Vector3.forward);
            var target = Spawn(Ground(104f, -70f), Vector3.forward);
            var nearHP = near.GetComponent<Health>();
            var targetHP = target.GetComponent<Health>();
            nearHP.maxHP = 600f;                      // 两只都加厚：要看的是"打谁"，不是"打不打得死"
            nearHP.ResetHP();
            targetHP.maxHP = 600f;
            targetHP.ResetHP();
            int shotsC0 = mate.ShotsFired + support.ShotsFired;
            yield return new WaitForSeconds(1f);
            int idleShots = mate.ShotsFired + support.ShotsFired - shotsC0;
            bool unawareBefore = near.IsUnaware && target.IsUnaware;

            bool accepted = SquadOrders.Focus(target, SQ.focusSeconds);
            float remaining = SquadOrders.FocusRemaining;
            bool assaultOn = false, supportOn = false;
            int strayFrames = 0;
            deadline = Time.time + 2f;
            while (Time.time < deadline)
            {
                if (ReferenceEquals(mate.Target, target)) assaultOn = true;
                if (ReferenceEquals(support.Target, target)) supportOn = true;
                if (ReferenceEquals(mate.Target, near) || ReferenceEquals(support.Target, near)) strayFrames++;
                yield return null;
            }
            float targetLeft = targetHP.currentHP;
            bool nearAwake = !near.IsUnaware;
            targetHP.TakeDamage(99999f, target.transform.position, Vector3.up, gameObject);
            yield return null;
            yield return null;
            var afterKill = SquadOrders.Current;
            bool again = near.IsAlive && SquadOrders.Focus(near, 0.5f);
            yield return new WaitForSeconds(0.8f);
            var afterExpiry = SquadOrders.Current;
            bool nearStillAlive = near != null && near.IsAlive;
            ClearEnemies();
            Log($"command C: two unaware dogs in range, no order for 1 s: shots +{idleShots} stillUnaware={unawareBefore}; focus on the farther one: accepted={accepted} " +
                $"remaining={remaining:F1} s assaultOnIt={assaultOn} supportOnIt={supportOn} framesAimedAtTheNearerDog={strayFrames} its HP 600->{targetLeft:F0} nearerDogAwake={nearAwake}; " +
                $"it dies -> order={afterKill}; 0.5 s focus on the other: accepted={again}, 0.8 s later order={afterExpiry} thatDogStillAlive={nearStillAlive} " +
                $"(expect +0 True; True {SQ.focusSeconds:F1} True True 0, HP drops, True; Follow; True, Follow, True = the focus timed out)");

            // D
            SquadOrders.Follow();
            PlacePlayer(pp, pp + Vector3.forward);
            mate.DebugPlace(Ground(98f, -96f));       // 都在队长身后，不挡准星
            support.DebugPlace(Ground(102f, -96f));
            playerHP.ResetHP(); mateHP.ResetHP(); supportHP.ResetHP();
            yield return null;
            yield return null;
            int issued0 = SquadOrders.Issued;
            bool centre = wheel.DebugWheel(Vector2.zero, out bool locked);
            var afterCentre = SquadOrders.Current;
            bool right = wheel.DebugWheel(new Vector2(100f, 0f), out _);
            var afterRight = SquadOrders.Current;
            float holdAhead = FlatDist(SquadOrders.HoldPoint, pp);
            bool upEmpty = wheel.DebugWheel(new Vector2(0f, 100f), out _);
            bool refused = Time.time - wheel.RefusedAt < 0.1f;
            var afterUpEmpty = SquadOrders.Current;
            var dogD = Spawn(Ground(100f, -70f), Vector3.forward);   // 正前方 20 m
            Physics.SyncTransforms();
            bool up = wheel.DebugWheel(new Vector2(0f, 100f), out _);
            bool onDog = ReferenceEquals(SquadOrders.FocusTarget, dogD);
            bool left = wheel.DebugWheel(new Vector2(-100f, 0f), out _);
            var afterLeft = SquadOrders.Current;
            bool downLeft = wheel.DebugWheel(new Vector2(-80f, -80f), out _);   // 不在 relay 旁边：没有"协助"这一项，这一片归跟随
            var afterDownLeft = SquadOrders.Current;
            wheel.Issue(SquadOrder.Protect);
            bool down = wheel.DebugWheel(new Vector2(0f, -100f), out _);
            var afterDown = SquadOrders.Current;
            ClearEnemies();
            Log($"command D: wheel: centre -> issued={centre} order={afterCentre} lookLockedWhileOpen={locked} openAfter={wheel.IsOpen}; right -> {right} {afterRight} {holdAhead:F1} m ahead; " +
                $"up with nothing under the crosshair -> {upEmpty} refused={refused} order={afterUpEmpty}; up with a dog 20 m ahead -> {up} focusOnThatDog={onDog}; " +
                $"left -> {left} {afterLeft}; down-left away from any relay -> {downLeft} {afterDownLeft}; down -> {down} {afterDown}; orders issued +{SquadOrders.Issued - issued0} " +
                $"(expect False Follow True False; True Hold ~15.0 = nothing hit, so 15 m straight ahead; False True Hold; True True; True Protect; True Follow = no assist slot away from a relay; True Follow; +6)");

            // 两张截图：开着的轮盘（每一项下面写着这个模式的规则），和下完指令之后屏幕下方的回执
            wheel.DebugShow(true, new Vector2(100f, 0f));
            yield return null;
            Shot("selftest_wheel.png");
            yield return new WaitForSeconds(0.3f);    // 截图要到后面的帧才真正写盘
            wheel.DebugShow(false);
            wheel.Issue(SquadOrder.Hold);
            yield return null;
            Shot("selftest_order_banner.png");
            yield return new WaitForSeconds(0.3f);

            // G（量延迟：下了指令之后队友过多久有反应。结果和 F 里量的"协助"合成一行，在 F 后面打）
            // 目标用被 EMP 瘫痪的狗：已察觉、不会动、打不死；每 0.5 s 补一次瘫痪
            var pinned = new List<DogAI>();
            float nextZap = 0f;
            System.Action keepPinned = () =>
            {
                if (Time.time < nextZap) return;
                nextZap = Time.time + 0.5f;
                foreach (var d in pinned) if (d != null && d.IsAlive) d.OnEmp(d.transform.position);
            };
            System.Func<Vector3, DogAI> pin = at =>
            {
                var d = Spawn(at, Vector3.back);
                var h = d.GetComponent<Health>();
                h.maxHP = 99999f;
                h.ResetHP();
                d.OnEmp(at);
                pinned.Add(d);
                return d;
            };
            var lat = new float[2];

            // G1 身边没有敌人时下"坚守"，坚守点在 13 m 外
            SquadOrders.Follow();
            PlacePlayer(pp, pp + Vector3.forward);
            mate.DebugPlace(Ground(98f, -93f));
            support.DebugPlace(Ground(102f, -93f));
            playerHP.ResetHP(); mateHP.ResetHP(); supportHP.ResetHP();
            yield return new WaitForSeconds(0.5f);
            SquadOrders.Hold(Ground(100f, -80f));
            yield return OrderLatency(5f, m => m.AtPost, lat, null);
            string g1 = $"moving {Sec(lat[0])} at post {Sec(lat[1])}";

            // G2 正在交战时下"坚守"：坚守点在侧面 6–10 m，目标一直在射程里
            SquadOrders.Follow();
            mate.DebugPlace(Ground(98f, -88f));
            support.DebugPlace(Ground(102f, -88f));
            pin(Ground(100f, -72f));
            int shotsG0 = mate.ShotsFired + support.ShotsFired;
            nextZap = 0f;
            float until = Time.time + 1.5f;
            while (Time.time < until) { keepPinned(); yield return null; }
            int fighting = mate.ShotsFired + support.ShotsFired - shotsG0;
            SquadOrders.Hold(Ground(108f, -90f));
            yield return OrderLatency(5f, m => m.AtPost, lat, keepPinned);
            string g2 = $"moving {Sec(lat[0])} at post {Sec(lat[1])}";

            // G3 正在交战时下"跟随"：队友守在离队长 12 m 的坚守点上（v0.9.1 之前这个距离上他们不跟；现在出了跟随的圈就回来）
            ClearEnemies();
            pinned.Clear();
            SquadOrders.Hold(Ground(100f, -78f));
            mate.DebugPlace(Ground(98.2f, -78f));
            support.DebugPlace(Ground(101.8f, -78f));
            pin(Ground(100f, -62f));
            until = Time.time + 1.5f;
            while (Time.time < until) { keepPinned(); yield return null; }
            float leaderGap = Mathf.Max(FlatDist(mate.transform.position, pp), FlatDist(support.transform.position, pp));
            SquadOrders.Follow();
            yield return OrderLatency(5f, m => FlatDist(m.transform.position, player.transform.position) <= SQ.followRadius, lat, keepPinned);
            string g3 = $"moving {Sec(lat[0])} regrouped {Sec(lat[1])}";

            // G4 正在交战时下"集火"：两个目标都在射程里，点名远的那个
            ClearEnemies();
            pinned.Clear();
            SquadOrders.Follow();
            mate.DebugPlace(Ground(98f, -88f));
            support.DebugPlace(Ground(102f, -88f));
            var nearG = pin(Ground(94f, -77f));       // 12–14 m
            var farG = pin(Ground(106f, -69f));       // 19–21 m
            // 1.65 s：队友每 0.3 s 重新挑一次目标，两个人是同一帧开始数的。等 1.5 s 的话指令正好落在一次例行扫描上，量出来是 0
            until = Time.time + 1.65f;
            while (Time.time < until) { keepPinned(); yield return null; }
            bool onNear = ReferenceEquals(mate.Target, nearG) && ReferenceEquals(support.Target, nearG);
            var pair = new[] { mate, support };
            var seenShots = new[] { mate.ShotsFired, support.ShotsFired };
            var tTarget = new[] { -1f, -1f };
            var tShot = new[] { -1f, -1f };
            SquadOrders.Focus(farG, SQ.focusSeconds);
            float f0 = Time.time;
            while (Time.time - f0 < 3f && (tShot[0] < 0f || tShot[1] < 0f))
            {
                yield return null;
                keepPinned();
                for (int i = 0; i < 2; i++)
                {
                    bool onIt = ReferenceEquals(pair[i].Target, farG);
                    if (tTarget[i] < 0f && onIt) tTarget[i] = Time.time - f0;
                    if (tShot[i] < 0f && onIt && pair[i].ShotsFired > seenShots[i]) tShot[i] = Time.time - f0;
                    seenShots[i] = pair[i].ShotsFired;
                }
            }
            ClearEnemies();
            pinned.Clear();
            SquadOrders.Follow();
            string latency = $"hold 13 m away with nobody around: {g1}; hold 6-10 m to the side while fighting (+{fighting} shots before the order): {g2}; " +
                $"follow while fighting {leaderGap:F1} m from the leader: {g3}; focus on the farther of two targets (bothOnTheNearerOne={onNear}): " +
                $"retarget {Sec(Worst(tTarget))} first shot {Sec(Worst(tShot))}";
            yield return null;

            // H 跟随的范围：两个人正在打 18 m 外的目标，队长往后走 10 m——跟不跟？
            PlacePlayer(pp, pp + Vector3.forward);
            mate.DebugPlace(Ground(98f, -88f));
            support.DebugPlace(Ground(102f, -88f));
            playerHP.ResetHP(); mateHP.ResetHP(); supportHP.ResetHP();
            pin(Ground(100f, -70f));
            nextZap = 0f;
            until = Time.time + 1.5f;
            while (Time.time < until) { keepPinned(); yield return null; }
            int shotsH0 = mate.ShotsFired + support.ShotsFired;
            motor.UseExternalMove = true;
            motor.ExternalMove = Vector3.back;
            until = Time.time + 2f;
            while (Time.time < until) { keepPinned(); yield return null; }
            motor.ExternalMove = Vector3.zero;
            until = Time.time + 1.5f;
            while (Time.time < until) { keepPinned(); yield return null; }
            motor.UseExternalMove = false;
            float gapAssault = FlatDist(mate.transform.position, player.transform.position);
            float gapSupport = FlatDist(support.transform.position, player.transform.position);
            int shotsH = mate.ShotsFired + support.ShotsFired - shotsH0;
            string followLine = $"leader walked {FlatDist(player.transform.position, pp):F1} m back while both mates were firing at a target 18 m ahead: " +
                $"1.5 s later assault {gapAssault:F1} m, support {gapSupport:F1} m from the leader, shots meanwhile +{shotsH}";
            ClearEnemies();
            pinned.Clear();

            // J 精英面前不站桩：两个人守在精英正前方 12 m，它开一轮机炮（8 发，站着不动基本全中）
            PlacePlayer(pp, pp + Vector3.forward);       // 队长离精英 24 m：机炮点名的是离它近的队友
            Vector3 bossAt = Ground(100f, -66f);
            SquadOrders.Hold(Ground(100f, -78f));
            mate.DebugPlace(Ground(98.2f, -78f));
            support.DebugPlace(Ground(101.8f, -78f));
            playerHP.ResetHP(); mateHP.ResetHP(); supportHP.ResetHP();
            var boss = SpawnElite(bossAt, Vector3.back, bossAt);
            boss.DebugAbilities(false, true, false, false);
            yield return new WaitForSeconds(0.4f);
            boss.DebugDelaySummon(999f);
            var lastAt = new[] { mate.transform.position, support.transform.position };
            var walked = new float[2];
            int bossShots0 = EnemyBullet.FiredCount, bossHits0 = EnemyBullet.HitCount;
            bool aimedAtMate = false, cannonSeen = false;
            boss.DebugCannonNow();
            until = Time.time + 6f;
            while (Time.time < until)
            {
                yield return null;
                bool cannon = boss.Action == EliteAI.EliteAction.Cannon;
                if (cannon)
                {
                    cannonSeen = true;
                    if (EliteAI.CannonAimingAt(mateHP, out _) || EliteAI.CannonAimingAt(supportHP, out _)) aimedAtMate = true;
                }
                else if (cannonSeen) break;
                for (int i = 0; i < 2; i++)
                {
                    walked[i] += FlatDist(pair[i].transform.position, lastAt[i]);
                    lastAt[i] = pair[i].transform.position;
                }
            }
            yield return new WaitForSeconds(0.5f);       // 等最后一发落地
            int bossShots = EnemyBullet.FiredCount - bossShots0, bossHits = EnemyBullet.HitCount - bossHits0;
            float hpLost = mateHP.maxHP - mateHP.currentHP + supportHP.maxHP - supportHP.currentHP;
            float nearestToBoss = Mathf.Min(FlatDist(mate.transform.position, boss.transform.position), FlatDist(support.transform.position, boss.transform.position));
            string bossLine = $"both mates holding 12 m in front of the elite, one cannon burst: aimedAtAMate={aimedAtMate} shots={bossShots} hits={bossHits} mates lost {hpLost:F0} hp; " +
                $"during the burst assault walked {walked[0]:F1} m, support {walked[1]:F1} m; nearest mate ends {nearestToBoss:F1} m from it";

            // I 保护：精英在场、队长身边有一只小怪——两个人只打小怪；小怪没了就不开火；改回"跟随"才去打精英，而且不站桩
            boss.DebugAbilities(false, false, false, false);
            boss.DebugChargeNow();                       // 冲撞关着，这一下只是把下一发迫击炮推到 8 s 之后
            SquadOrders.Protect();
            PlacePlayer(pp, pp + Vector3.forward);
            mate.DebugPlace(Ground(98f, -92f));
            support.DebugPlace(Ground(102f, -92f));
            playerHP.ResetHP(); mateHP.ResetHP(); supportHP.ResetHP();
            var add = pin(Ground(109f, -84f));           // 离队长 11 m
            var addHP = add.GetComponent<Health>();
            addHP.maxHP = 600f;
            addHP.ResetHP();
            float bossHP0 = boss.Health.currentHP;
            int shotsI0 = mate.ShotsFired + support.ShotsFired, framesOnBoss = 0;
            float farthest = 0f;
            nextZap = 0f;
            until = Time.time + 2.5f;
            while (Time.time < until)
            {
                keepPinned();
                yield return null;
                if (ReferenceEquals(mate.Target, boss) || ReferenceEquals(support.Target, boss)) framesOnBoss++;
                farthest = Mathf.Max(farthest, Mathf.Max(FlatDist(mate.transform.position, player.transform.position), FlatDist(support.transform.position, player.transform.position)));
            }
            int shotsAtAdd = mate.ShotsFired + support.ShotsFired - shotsI0;
            float addLeft = addHP.currentHP;
            bool bossUntouched = Mathf.Approximately(boss.Health.currentHP, bossHP0);
            pinned.Clear();
            addHP.TakeDamage(99999f, add.transform.position, Vector3.up, gameObject);
            yield return null;
            yield return null;
            int shotsI1 = mate.ShotsFired + support.ShotsFired;
            yield return new WaitForSeconds(1.5f);
            int shotsNoAdds = mate.ShotsFired + support.ShotsFired - shotsI1;
            string protectStates = $"{mate.State},{support.State}";
            bool bossStillUntouched = Mathf.Approximately(boss.Health.currentHP, bossHP0);

            boss.DebugChargeNow();
            SquadOrders.Follow();
            lastAt[0] = mate.transform.position;
            lastAt[1] = support.transform.position;
            walked[0] = walked[1] = 0f;
            bool bothOnBoss = false;
            float closestToBoss = float.MaxValue, widest = 0f, tightest = float.MaxValue;
            until = Time.time + 3.5f;
            while (Time.time < until)
            {
                yield return null;
                if (ReferenceEquals(mate.Target, boss) && ReferenceEquals(support.Target, boss)) bothOnBoss = true;
                if (until - Time.time < 1.5f) // 给他们 2 s 散开，之后看三个人之间最近的距离
                    tightest = Mathf.Min(tightest, Mathf.Min(FlatDist(mate.transform.position, support.transform.position),
                        Mathf.Min(FlatDist(mate.transform.position, player.transform.position), FlatDist(support.transform.position, player.transform.position))));
                for (int i = 0; i < 2; i++)
                {
                    walked[i] += FlatDist(pair[i].transform.position, lastAt[i]);
                    lastAt[i] = pair[i].transform.position;
                    closestToBoss = Mathf.Min(closestToBoss, FlatDist(pair[i].transform.position, boss.transform.position));
                    widest = Mathf.Max(widest, FlatDist(pair[i].transform.position, player.transform.position));
                }
            }
            string protectLine = $"an active elite and one aware dog 11 m from the leader: framesAimedAtTheElite={framesOnBoss} shots at the dog +{shotsAtAdd} (hp 600->{addLeft:F0}) eliteUntouched={bossUntouched} " +
                $"farthest from the leader {farthest:F1} m; the dog dies: next 1.5 s shots +{shotsNoAdds} states={protectStates} eliteUntouched={bossStillUntouched}; " +
                $"order follow: bothOnTheElite={bothOnBoss} eliteHP {bossHP0:F0}->{boss.Health.currentHP:F0}, in 3.5 s assault walked {walked[0]:F1} m, support {walked[1]:F1} m, " +
                $"closest to the elite {closestToBoss:F1} m, farthest from the leader {widest:F1} m, tightest gap between the three squad members {tightest:F1} m";
            ClearEnemies();
            SquadOrders.Follow();
            playerHP.ResetHP(); mateHP.ResetHP(); supportHP.ResetHP();
            yield return null;

            // E
            Vector3 rc = c.transform.position;
            rc.y = 0f;
            PlacePlayer(Ground(rc.x, rc.z - 2f), rc);
            mate.DebugPlace(Ground(rc.x - 2f, rc.z - 9f));
            support.DebugPlace(Ground(rc.x + 2f, rc.z - 9f));
            yield return null;
            yield return null;
            float baseRead = c.Duration;
            c.ExternalHold = true;
            deadline = Time.time + 6f;
            while (Time.time < deadline && !(mate.State == Cover && support.State == Cover && mate.AtPost && support.AtPost)) yield return null;
            bool covering = mate.State == Cover && support.State == Cover;
            bool atPosts = mate.AtPost && support.AtPost;
            bool realPoints = mate.PostIsCover && support.PostIsCover;
            float postsApart = FlatDist(mate.Post, support.Post);
            float post1 = FlatDist(mate.Post, rc), post2 = FlatDist(support.Post, rc);
            bool reading = c.IsInteracting;
            float coverRead = c.Duration;
            c.ExternalHold = false;
            PlacePlayer(Ground(rc.x, rc.z - 20f), rc);
            yield return new WaitForSeconds(1f);
            string awayStates = $"{mate.State},{support.State}";
            c.DebugRelease(20f);
            Log($"command E: order follow, reading relay C={reading}: bothCovering={covering} atPost={atPosts} onRealCoverPoints={realPoints} posts {postsApart:F1} m apart, " +
                $"{post1:F1} / {post2:F1} m from the relay; read time {coverRead:F1} s; leader walked 20 m away -> {awayStates} " +
                $"(expect True: True True True, > 2, both <= {SQ.coverSearchRadius}; {baseRead:F1} = no bonus for covering; Rally,Rally = out of the follow radius, on their way back)");

            // F
            PlacePlayer(Ground(rc.x, rc.z - 2f), rc);
            mate.DebugPlace(Ground(rc.x - 2f, rc.z - 9f));     // 两个人都从 9 m 外出发，G 那一行要量他们多久到
            support.DebugPlace(Ground(rc.x + 2f, rc.z - 9f));
            yield return null;
            yield return null;                        // PlayerInRange 要等 relay 的下一次 Update
            bool available = wheel.AssistAvailable;
            wheel.DebugShow(true, new Vector2(-80f, -80f));                    // 截图：站在 relay 旁边时轮盘左下多出"协助"
            yield return null;
            Shot("selftest_wheel_relay.png");
            yield return new WaitForSeconds(0.3f);
            wheel.DebugShow(false);
            bool ordered = wheel.DebugWheel(new Vector2(-80f, -80f), out _);   // 协助在左下
            var assistLat = new float[2];
            yield return OrderLatency(7f, m => m.IsAssisting(c), assistLat, null);
            int helping = c.AssistingTeammates;
            float assistRead = c.Duration;
            float p0 = c.Progress;
            c.ExternalHold = true;
            yield return new WaitForSeconds(1f);
            float gain = c.Progress - p0;
            // 一只已经察觉的狗冲过来 1.2 s（还没咬到人）：协助的人不开火
            int shotsF0 = mate.ShotsFired + support.ShotsFired;
            var dogF = Spawn(Ground(rc.x, rc.z - 16f), Vector3.forward);
            dogF.ForceAware(playerHP, "test");
            yield return new WaitForSeconds(1.2f);
            int shotsF = mate.ShotsFired + support.ShotsFired - shotsF0;
            var orderF = SquadOrders.Current;
            string statesF = $"{mate.State},{support.State}";
            ClearEnemies();
            c.ExternalHold = false;
            yield return null;
            c.DebugRelease(20f);
            SquadOrders.Follow();
            float expectRead = Mathf.Max(RT.minTime, RT.baseTime - 2f * RT.assistBonusPerTeammate);
            Log($"command F: beside relay C: assistAvailable={available} ordered={ordered} helping={helping} read time {baseRead:F1}->{assistRead:F1} s, 1 s of reading +{gain:F2}; " +
                $"an aware dog charging for 1.2 s: mate shots +{shotsF} order={orderF} states={statesF} " +
                $"(expect True True 2, {RT.baseTime:F1}->{expectRead:F1}, +{1f / expectRead:F2}; +0 Assist Assist,Assist)");

            Log($"command G: seconds from the order to the reaction, the slower of the two mates (never = not within the window): {latency}; " +
                $"assist from 9 m away: moving {Sec(assistLat[0])} helping {Sec(assistLat[1])} " +
                $"(expect every 'moving' <= 0.15 and no 'never'; at post / regrouped / helping within ~3 s; retarget <= 0.05; first shot <= {SQ.orderReaction + 0.1f:F2}. " +
                $"before v0.9.1: hold and follow while fighting were both 'never', retarget up to 0.30, first shot ~0.7)");
            Log($"command H: follow radius: {followLine} (expect ~10.0 m; both <= {SQ.followRadius + 0.5f:F1} = they stay inside the follow radius while fighting, shots > 0. " +
                $"before v0.9.2 they stood their ground until the leader was 14 m away: ~12 m)");
            Log($"command I: protect: {protectLine} (expect 0 frames, shots > 0 and the dog's hp drops, True, <= {SQ.protectRadius + 0.5f:F1}; +0 Protect,Protect True = with no small enemies left they hold fire; " +
                $"True and the elite's hp drops; both walked > 2 m = they keep shifting sideways instead of standing still, >= {SQ.eliteKeepAway - 0.5f:F1}, <= {SQ.followRadius + 0.5f:F1}, >= {SQ.eliteSpread - 0.8f:F1} = spread out so one mortar ring cannot catch two of them)");
            Log($"command J: {bossLine} (expect True, 8 shots, at most 2 hits and <= {2f * E.cannonDamage:F0} hp lost = the mate being aimed at strafes out of the burst; that mate walked > 3 m. " +
                $"before v0.9.2: 0.0 m walked, 7-8 hits)");

            playerHP.ResetHP(); mateHP.ResetHP(); supportHP.ResetHP();
            support.gameObject.SetActive(false);      // 后面的探针还是只用突击位
            PlacePlayer(pp, pp + Vector3.forward);
        }

        /// <summary>
        /// 下了一条指令之后逐帧看两名队友：各自过了多久开始动（速度 ≥ 1 m/s）、过了多久 done 成立。
        /// result[0] = 开始动，result[1] = done；都取慢的那个人，窗口内有人没做到记 -1。
        /// </summary>
        IEnumerator OrderLatency(float window, System.Func<SquadMate, bool> done, float[] result, System.Action everyFrame)
        {
            var who = new[] { mate, support };
            var last = new[] { mate.transform.position, support.transform.position };
            var moved = new[] { -1f, -1f };
            var finished = new[] { -1f, -1f };
            float t0 = Time.time;
            while (Time.time - t0 < window && (finished[0] < 0f || finished[1] < 0f))
            {
                yield return null;
                everyFrame?.Invoke();
                for (int i = 0; i < 2; i++)
                {
                    Vector3 p = who[i].transform.position;
                    if (moved[i] < 0f && Time.deltaTime > 0f && FlatDist(p, last[i]) / Time.deltaTime >= 1f) moved[i] = Time.time - t0;
                    last[i] = p;
                    if (finished[i] < 0f && done(who[i])) finished[i] = Time.time - t0;
                }
            }
            result[0] = Worst(moved);
            result[1] = Worst(finished);
        }

        static float Worst(float[] t) => t[0] < 0f || t[1] < 0f ? -1f : Mathf.Max(t[0], t[1]);
        static string Sec(float t) => t < 0f ? "never" : t.ToString("F2");

        // ---------- 8c. 倒地 / 流血 / 扶起（SPEC §5.5、§5.4 的"扶人"）----------

        /// <summary>
        /// A 队友挨了致命一击：倒地而不是阵亡，还在小队名单里，再打不掉血；正盯着他的狗改去找别人；流血在走。
        /// B 玩家按住 E 扶：扶的时候流血暂停；松手进度往回掉；扶满 → 站起来，血量 reviveHP。
        /// C 流血流完 → 阵亡，退出小队名单（之后才轮到"切断 relay 时重新部署"）。
        /// D 玩家倒地：只能爬，枪和近战都用不了；离得最近的那名队友过来扶，另一名不来；扶起来之后装备恢复。
        /// 玩家倒地而且没有人能救 → 判负，在最后的 death 探针里。队友"先打再扶"的等待规则这里没有覆盖。
        /// </summary>
        IEnumerator DownedProbe()
        {
            var aid = player.GetComponent<MateAid>();
            var playerDown = player.GetComponent<Downable>();
            if (mate == null || support == null || aid == null || playerDown == null)
            {
                Log($"downed: skipped: mate={(mate != null)} support={(support != null)} aid={(aid != null)} " +
                    $"playerDownable={(playerDown != null)} (rebuild the scene: BakeNav.Run)");
                yield break;
            }
            var SQ = weapon.config != null ? weapon.config.squad : SquadTuning.Default;
            var mateHP = mate.GetComponent<Health>();
            var supportHP = support.GetComponent<Health>();
            var mateDown = mate.GetComponent<Downable>();

            ClearEnemies();
            MateActive(true);
            support.gameObject.SetActive(false);   // A–C 只有玩家和突击位：不然支援位会抢着去扶
            SquadOrders.Follow();
            motor.ExternalCrouch = false;
            yield return null;
            if (mateHP.IsDead) mate.Redeploy(Ground(100f, -84f));
            yield return null;
            playerHP.ResetHP(); mateHP.ResetHP();

            // A
            Vector3 pp = Ground(100f, -90f), mp = Ground(100f, -84f);
            PlacePlayer(pp, mp);
            mate.DebugPlace(mp);
            yield return null;
            int members0 = SquadRegistry.Members.Count;
            var dog = Spawn(Ground(100f, -82f), Vector3.back);   // 离队友 2 m、离玩家 8 m
            dog.ForceAware(mateHP, "test");
            yield return null;
            bool dogOnMate = ReferenceEquals(dog.Target, mateHP);
            mateHP.TakeDamage(9999f, mate.transform.position, Vector3.up, gameObject);
            yield return null;
            yield return null;
            bool isDowned = mateHP.IsDowned, isDead = mateHP.IsDead;
            var stateDown = mate.State;
            int members1 = SquadRegistry.Members.Count;
            mateHP.TakeDamage(50f, mate.transform.position, Vector3.up, gameObject);
            bool stillDowned = mateHP.IsDowned && !mateHP.IsDead;
            yield return new WaitForSeconds(0.7f);
            bool dogOnPlayer = dog != null && ReferenceEquals(dog.Target, playerHP);
            ClearEnemies();
            float bleed = mateDown.BleedRemaining;
            Log($"downed A: dog was on the mate={dogOnMate}; lethal hit -> downed={isDowned} dead={isDead} state={stateDown} squadMembers {members0}->{members1}; " +
                $"hit again while down: stillDowned={stillDowned}; 0.7 s later the dog targets the player={dogOnPlayer}; bleed {SQ.bleedSeconds:F0}->{bleed:F1} s " +
                $"(expect True; True False Downed {members0}->{members0}; True; True; ->~{SQ.bleedSeconds - 0.75f:F1})");
            playerHP.ResetHP();

            // B
            PlacePlayer(Ground(100f, -85.5f), mp);   // 1.5 m 外
            yield return null;
            yield return null;
            bool inReach = aid.Target == mateDown;
            int revives0 = aid.Revives;
            float bleedB0 = mateDown.BleedRemaining;
            aid.ExternalHold = true;
            yield return new WaitForSeconds(2f);
            float prog2 = mateDown.ReviveProgress;
            bool reviving = aid.IsReviving;
            float bleedB1 = mateDown.BleedRemaining;
            aid.ExternalHold = false;
            yield return new WaitForSeconds(0.75f);
            float progReleased = mateDown.ReviveProgress;
            aid.ExternalHold = true;
            float deadline = Time.time + SQ.reviveSeconds + 2f;
            float tB = Time.time;
            while (mateHP.IsDowned && Time.time < deadline) yield return null;
            float tookB = Time.time - tB;
            aid.ExternalHold = false;
            yield return null;
            yield return null;
            Log($"downed B: mate in reach={inReach}; hold E 2 s: reviving={reviving} progress={prog2:F2} bleed {bleedB0:F1}->{bleedB1:F1} s; released 0.75 s: progress={progReleased:F2}; " +
                $"hold again: up after {tookB:F1} s downed={mateHP.IsDowned} hp={mateHP.currentHP:F0} state={mate.State} revives +{aid.Revives - revives0} " +
                $"(expect True; True ~{2f / SQ.reviveSeconds:F2}, bleed paused; ~{2f / SQ.reviveSeconds - 0.5f * SQ.reviveDecay:F2} = it slips back by reviveDecay ({SQ.reviveDecay:F2}) per second, 0 = the progress is kept; " +
                $"~{SQ.reviveSeconds * (1f - 2f / SQ.reviveSeconds + 0.5f * SQ.reviveDecay):F1} s False {SQ.reviveHP:F0} Follow +1)");

            // C
            PlacePlayer(pp, mp);   // 退到 6 m 外：别让 MateAid 够得着
            mateHP.ResetHP();
            yield return null;
            mateHP.TakeDamage(9999f, mate.transform.position, Vector3.up, gameObject);
            yield return null;
            int membersC0 = SquadRegistry.Members.Count;
            mateDown.DebugSetBleed(0.3f);
            yield return new WaitForSeconds(0.6f);
            bool deadC = mateHP.IsDead, downedC = mateHP.IsDowned;
            int membersC1 = SquadRegistry.Members.Count;
            var phaseC = GameState.Instance.CurrentPhase;
            mate.Redeploy(mp);
            yield return null;
            mateHP.ResetHP();
            Log($"downed C: bleed runs out: dead={deadC} downed={downedC} squadMembers {membersC0}->{membersC1} phase={phaseC}; redeployed for the next step: alive={!mateHP.IsOut} " +
                $"(expect True False {membersC0}->{membersC0 - 1}, not Lost = a mate bleeding out does not end the mission; True)");

            // D
            support.gameObject.SetActive(true);
            yield return null;
            if (supportHP.IsDead) support.Redeploy(Ground(100f, -102f));
            yield return null;
            supportHP.ResetHP();
            PlacePlayer(pp, mp);
            mate.DebugPlace(mp);                         // 6 m
            support.DebugPlace(Ground(100f, -102f));     // 12 m
            yield return null;
            playerHP.TakeDamage(9999f, player.transform.position, Vector3.up, gameObject);
            yield return null;
            yield return null;
            bool pDowned = playerHP.IsDowned;
            var phaseD = GameState.Instance.CurrentPhase;
            bool gearOff = weapon.Suppressed && !melee.enabled && !stim.enabled;
            bool firedDown = weapon.FireAt(pp + Vector3.forward * 20f + Vector3.up);
            float hopeless = playerDown.HopelessRemaining;
            // 往东爬 1 s
            Vector3 crawl0 = player.transform.position;
            motor.UseExternalMove = true;
            motor.ExternalMove = Vector3.right;
            motor.ExternalSprint = true;
            bool assaultCame = false, supportCame = false;
            float t1 = Time.time;
            while (Time.time - t1 < 1f)
            {
                if (mate.State == SquadMate.MateState.Revive) assaultCame = true;
                if (support.State == SquadMate.MateState.Revive) supportCame = true;
                yield return null;
            }
            float crawled = FlatDist(player.transform.position, crawl0);
            motor.ExternalMove = Vector3.zero;
            motor.ExternalSprint = false;
            motor.UseExternalMove = false;
            float tD = Time.time;
            deadline = Time.time + SQ.reviveSeconds + 8f;
            while (playerHP.IsDowned && Time.time < deadline)
            {
                if (mate.State == SquadMate.MateState.Revive) assaultCame = true;
                if (support.State == SquadMate.MateState.Revive) supportCame = true;
                yield return null;
            }
            float tookD = Time.time - tD + 1f;
            yield return null;
            yield return null;
            string by = playerDown.LastReviver != null ? playerDown.LastReviver.name : "nobody";
            bool gearBack = !weapon.Suppressed && melee.enabled && stim.enabled;
            Log($"downed D: player lethal hit -> downed={pDowned} phase={phaseD} gearOff={gearOff} canFire={firedDown} hopeless={hopeless:F0}; crawled {crawled:F2} m in 1 s (sprint held); " +
                $"assaultWentToRevive={assaultCame} supportWentToRevive={supportCame}; up after {tookD:F1} s by {by} hp={playerHP.currentHP:F0} gearBack={gearBack} timesDowned={playerDown.TimesDowned} " +
                $"(expect True, not Lost, True False -1 = someone can help; ~{SQ.crawlSpeed:F2}; True False = only the nearest mate comes; " +
                $"~{SQ.reviveSeconds + (6f - SQ.reviveRange * 0.8f) / M.moveSpeed + 0.15f:F1} s = walk over from 6 m + {SQ.reviveSeconds:F0} s of reviving, by SquadMate_Assault {SQ.reviveHP:F0} True 1)");

            playerHP.ResetHP(); mateHP.ResetHP(); supportHP.ResetHP();
            support.gameObject.SetActive(false);
            ClearEnemies();
            PlacePlayer(pp, pp + Vector3.forward);
        }

        /// <summary>队友阵亡后退出小队名单；切断下一个 relay 时在那里以半血重新部署。</summary>
        IEnumerator RedeployProbe()
        {
            var c = RelayObjective.All.FirstOrDefault(r => r.relayId == "C");
            if (mate == null || c == null) { Log($"redeploy: mate={(mate != null)} relayC={(c != null)}"); yield break; }

            ClearEnemies();
            MateActive(true);
            yield return null;
            var mh = mate.GetComponent<Health>();
            mh.Kill(); // 直接阵亡：致命伤害现在是先倒地，倒地的那一段在 DownedProbe 里
            yield return null;
            bool dead = mh.IsDead;
            int membersWhileDead = SquadRegistry.Members.Count;

            bool assistOrdered = SquadOrders.Assist(c); // relay 一切断，"协助"自己回到"跟随"
            c.DebugHold(c.Duration);
            yield return new WaitForSeconds(0.2f);
            float dist = Vector3.Distance(mate.transform.position, c.transform.position);
            Log($"redeploy: mateDead={dead} squadMembers={membersWhileDead}; after cutting C: hp={mh.currentHP} squadMembers={SquadRegistry.Members.Count} " +
                $"distToRelayC={dist:F1} m state={mate.State} order Assist({assistOrdered})->{SquadOrders.Current} " +
                $"(expect True, 1; {M.maxHP * M.redeployHealthFraction:F0}, 2, < 6, Rally = redeployed more than {SqT.followRadius:F0} m from the leader, on his way back, Assist(True)->Follow)");
        }

        // ---------- 9. 爆炸油桶 ----------

        IEnumerator BarrelProbe()
        {
            var template = FindFirstObjectByType<ExplosiveBarrel>();
            if (template == null) { Log("barrel: no ExplosiveBarrel in scene"); yield break; }

            ClearEnemies();
            MateActive(false);
            playerHP.ResetHP();
            motor.ExternalCrouch = true;   // 蹲着靠近，保证爆炸前两只狗都没察觉
            yield return null;
            yield return null;

            // A：不开枪直接引爆。b1、b2 相距 3 m（应连锁）；近狗 2 m（应炸死）；远狗 12 m（炸不到，但被爆炸声惊动）；
            // 玩家离 b1 3.5 m、离 b2 4.6 m（只吃 b1 的 20）
            Vector3 c1 = new Vector3(-80f, 0.6f, -90f);
            var b1 = Instantiate(template.gameObject, c1, Quaternion.identity);
            var b2 = Instantiate(template.gameObject, c1 + Vector3.right * 3f, Quaternion.identity);
            var near = Spawn(Ground(-80f, -88f), Vector3.forward);
            var far = Spawn(Ground(-80f, -78f), Vector3.forward);
            PlacePlayer(Ground(-80f, -93.5f), c1);
            yield return new WaitForSeconds(0.6f);

            bool bothUnaware = near.IsUnaware && far.IsUnaware;
            var nearHP = near.GetComponent<Health>();
            var farHP = far.GetComponent<Health>();
            int count0 = ExplosiveBarrel.ExplosionCount;
            float hp0 = playerHP.currentHP;

            b1.GetComponent<Health>().TakeDamage(999f, c1, Vector3.up, gameObject);
            yield return new WaitForSeconds(0.8f);

            Log($"barrel A: dogsUnawareBefore={bothUnaware} explosions +{ExplosiveBarrel.ExplosionCount - count0} " +
                $"b1Gone={(b1 == null)} b2Gone={(b2 == null)} nearDogDead={Dead(nearHP)} " +
                $"farDogHP={(farHP != null ? farHP.currentHP : -1f)} farDog aware={(far != null && !far.IsUnaware)} ({(far != null ? far.DetectReason : "?")}) " +
                $"playerHP {hp0}->{playerHP.currentHP} (expect True, +2, True, True, True, 60, True loud, 100->80)");
            ClearEnemies();

            // B：用步枪打油桶，一发引爆；玩家在 10 m 外不受伤
            motor.ExternalCrouch = false;
            Vector3 c3 = new Vector3(-60f, 0.6f, -90f);
            var b3 = Instantiate(template.gameObject, c3, Quaternion.identity);
            PlacePlayer(Ground(-60f, -100f), c3);
            yield return new WaitForSeconds(0.3f);
            int count1 = ExplosiveBarrel.ExplosionCount;
            float hp1 = playerHP.currentHP;
            int mag1 = weapon.MagAmmo;
            weapon.FireAt(Center(b3.GetComponent<Health>()));
            yield return new WaitForSeconds(0.6f);
            Log($"barrel B: shots={mag1 - weapon.MagAmmo} explosions +{ExplosiveBarrel.ExplosionCount - count1} " +
                $"b3Gone={(b3 == null)} playerHP {hp1}->{playerHP.currentHP} (expect 1, +1, True, unchanged)");
        }

        // ---------- EMP 手雷 ----------

        IEnumerator EmpProbe()
        {
            var grenades = player.GetComponent<GrenadeThrower>();
            if (grenades == null) { Log("emp: no GrenadeThrower on player"); yield break; }

            ClearEnemies();
            MateActive(false);
            playerHP.ResetHP();
            motor.ExternalCrouch = true;   // 蹲着：12 m 外背对的狗不会提前察觉
            yield return null;
            yield return null;

            // 两只狗在落点 2 m 内（应瘫痪），第三只离落点 12 m（不受影响，但会被爆炸声惊动）
            Vector3 pp = Ground(100f, -100f);
            Vector3 blast = Ground(100.5f, -87.5f) + Vector3.up * 0.3f;
            var near1 = Spawn(Ground(99f, -88f), Vector3.forward);
            var near2 = Spawn(Ground(102f, -87f), Vector3.forward);
            var far = Spawn(Ground(100f, -75.5f), Vector3.forward);
            PlacePlayer(pp, blast);
            yield return new WaitForSeconds(0.4f);

            int affected = -1;
            Vector3 empCenter = blast;
            System.Action<Vector3, float, int> onDet = (c, r, n) => { affected = n; empCenter = c; };
            GrenadeThrower.Detonated += onDet;

            bool unawareBefore = near1.IsUnaware && near2.IsUnaware && far.IsUnaware;
            Health near1HP = near1.GetComponent<Health>(), near2HP = near2.GetComponent<Health>(), farHP = far.GetComponent<Health>();
            Vector3 aim1 = near1.AimPoint, aim2 = near2.AimPoint;
            int count0 = grenades.Count;
            bool thrown = grenades.TryThrowAt(blast);
            yield return null;
            bool canFireWhileRaising = weapon.FireAt(blast + Vector3.up * 30f);
            bool secondThrowRefused = !grenades.TryThrowAt(blast);

            float deadline = Time.time + 4f;
            while (affected < 0 && Time.time < deadline) yield return null;
            GrenadeThrower.Detonated -= onDet;
            yield return null;

            bool p1 = near1.IsParalyzed, p2 = near2.IsParalyzed, pFar = far.IsParalyzed;
            bool executable = near1.CanBeExecuted;
            Log($"emp A: dogsUnawareBefore={unawareBefore} thrown={thrown} count {count0}->{grenades.Count} canFireWhileRaising={canFireWhileRaising} " +
                $"secondThrowRefused={secondThrowRefused} affected={affected} paralyzed near={p1},{p2} far={pFar} farAware={!far.IsUnaware} ({far.DetectReason}) " +
                $"executable={executable} (expect True, True, -1, False, True, 2, True,True, False, True loud, True)");
            // 范围伤害：落点最疼、越靠边越轻；圈外的不掉血。期望值按手雷实际炸开的位置算（它落地后会滚一小段）
            Log($"emp dmg: near dogs hp {D.maxHP}->{near1HP.currentHP:F0},{near2HP.currentHP:F0} far dog hp {farHP.currentHP:F0} " +
                $"(expect ->{D.maxHP - BlastDamageAt(empCenter, aim1):F0},{D.maxHP - BlastDamageAt(empCenter, aim2):F0} = {P.empDamage} at the centre falling to " +
                $"{P.empDamage * P.empDamageEdge} at {P.empRadius} m; far {D.maxHP} = out of range)");

            // 处决瘫痪的狗；另一只 3 s 后恢复并且已经知道小队在哪
            far.gameObject.SetActive(false);
            Destroy(far.gameObject);
            var h1 = near1.GetComponent<Health>();
            Vector3 to = (near1.transform.position - pp).normalized;
            Vector3 close = near1.transform.position - to * 1.2f;
            PlacePlayer(Ground(close.x, close.z), near1.transform.position);
            int reserve0 = weapon.Reserve;
            bool executed = melee.DebugExecuteNow();
            yield return new WaitForSeconds(D.empParalysis * 0.5f);
            bool stillParalyzed = near2 != null && near2.IsParalyzed;
            yield return new WaitForSeconds(D.empParalysis * 0.5f + 0.4f);
            Log($"emp B: executedParalyzedDog={executed} dead={Dead(h1)} reserve {reserve0}->{weapon.Reserve}; other dog paralyzed at {D.empParalysis * 0.5f:F1} s={stillParalyzed}, " +
                $"after {D.empParalysis + 0.4f:F1} s paralyzed={(near2 != null && near2.IsParalyzed)} aware={(near2 != null && !near2.IsUnaware)} " +
                $"(expect True, True, +{melee.ExecuteAmmoRefund}; True; False, True)");
            ClearEnemies();
            motor.ExternalCrouch = false;
            playerHP.ResetHP();

            // 拾取点：走过去自动补满
            var pickup = EmpPickup.All.FirstOrDefault(p => p != null && !p.Used);
            if (pickup == null) { Log("emp C: no EmpPickup in scene"); yield break; }
            var blinkC = player.GetComponent<BlinkThrower>();
            int c0 = grenades.Count, b0 = blinkC != null ? blinkC.Count : -1;
            PlacePlayer(Ground(pickup.transform.position.x, pickup.transform.position.z - 1f), pickup.transform.position);
            yield return new WaitForSeconds(0.3f);
            Log($"emp C: pickup EMP {c0}->{grenades.Count} blink {b0}->{(blinkC != null ? blinkC.Count : -1)} used={pickup.Used} " +
                $"(expect ->{grenades.Max}, ->{P.blinkMax}, True)");
        }

        /// <summary>手雷在 center 炸开时，瞄准点在 aim 的敌人该掉多少血（和 EmpGrenade.Blast 同一个算法：按水平距离线性衰减）。</summary>
        float BlastDamageAt(Vector3 center, Vector3 aim)
        {
            Vector3 d = aim - center;
            d.y = 0f;
            return P.empDamage * Mathf.Lerp(1f, P.empDamageEdge, Mathf.Clamp01(d.magnitude / P.empRadius));
        }

        static float FlatDist(Vector3 a, Vector3 b)
        {
            a.y = 0f; b.y = 0f;
            return Vector3.Distance(a, b);
        }

        // ---------- 瞬移信标 ----------

        /// <summary>
        /// A 扔向 12 m 外的空地：信标落地的那一刻人到了落点；抬手时不能开火，上一个还在飞时不能再扔。
        /// B 扔到一个 4 m 高的平台顶上：周围没有能站人的地方，不传送，信标返还。
        /// C 蹲着扔到一只没察觉的狗背后 3 m：传送没有声音，狗还是没察觉。
        /// </summary>
        IEnumerator BlinkProbe()
        {
            var blink = player.GetComponent<BlinkThrower>();
            if (blink == null) { Log("blink: no BlinkThrower on the player (rebuild the scene: BakeNav.Run)"); yield break; }

            ClearEnemies();
            MateActive(false);
            playerHP.ResetHP();
            motor.ExternalCrouch = false;
            blink.Add(blink.Max);
            yield return null;

            int blinks = 0, fizzles = 0;
            System.Action<Vector3, Vector3> onBlink = (from, to) => blinks++;
            System.Action<Vector3> onFizzle = at => fizzles++;
            BlinkThrower.Blinked += onBlink;
            BlinkThrower.Fizzled += onFizzle;

            // A
            Vector3 start = Ground(100f, -100f), target = Ground(100f, -88f);
            PlacePlayer(start, target);
            yield return null;
            int count0 = blink.Count;
            bool thrown = blink.TryThrowAt(target + Vector3.up * 0.1f);
            float t0 = Time.time;
            yield return null;
            bool canFireWhileRaising = weapon.FireAt(target + Vector3.up * 30f);
            float deadline = Time.time + 4f;
            bool flightSeen = false, secondRefused = false;
            while (blinks == 0 && fizzles == 0 && Time.time < deadline)
            {
                if (blink.InFlight && !flightSeen)
                {
                    flightSeen = true;
                    secondRefused = !blink.TryThrowAt(target); // 上一个还在飞
                }
                yield return null;
            }
            float took = Time.time - t0;
            yield return null;
            yield return null;
            Vector3 after = player.transform.position;
            Log($"blink A: thrown={thrown} count {count0}->{blink.Count} canFireWhileRaising={canFireWhileRaising} secondThrowWhileFlying refused={secondRefused} " +
                $"blinked={blinks} after {took:F2} s: {FlatDist(after, start):F1} m from the start, {FlatDist(after, target):F1} m from the target, y={after.y:F2} " +
                $"weaponSuppressedAfter={weapon.Suppressed} (expect True, -1, False, True, 1 after ~{P.blinkRaiseTime + 12f / P.blinkThrowSpeed:F2} s: ~12, < 1.5, ~0.1, False)");

            // B
            var deck = GameObject.CreatePrimitive(PrimitiveType.Cube);
            deck.name = "TestDeck";
            deck.transform.position = new Vector3(100f, 2f, -85f);
            deck.transform.localScale = new Vector3(10f, 4f, 14f);
            Physics.SyncTransforms();
            start = Ground(100f, -102f);
            PlacePlayer(start, Ground(100f, -85f));
            yield return null;
            int count1 = blink.Count, refunds0 = blink.Refunds, blinks1 = blinks;
            bool thrownB = blink.TryThrowAt(new Vector3(100f, 4.8f, -89f)); // 越过平台的边，落在顶上
            deadline = Time.time + 4f;
            while (fizzles == 0 && blinks == blinks1 && Time.time < deadline) yield return null;
            yield return null;
            Log($"blink B: onto a 4 m deck: thrown={thrownB} fizzled={fizzles} blinked={blinks - blinks1} count {count1}->{blink.Count} refunds +{blink.Refunds - refunds0} " +
                $"player moved {FlatDist(player.transform.position, start):F1} m (expect True, 1, 0, unchanged, +1, 0.0)");
            Destroy(deck);
            yield return null;

            // C
            motor.ExternalCrouch = true;
            yield return null;
            yield return null;
            Vector3 dogPos = Ground(100f, -80f);
            var dog = Spawn(dogPos, Vector3.forward); // 面朝 +z，玩家在它身后
            PlacePlayer(Ground(100f, -100f), dogPos);
            yield return new WaitForSeconds(0.4f);
            bool unawareBefore = dog != null && dog.IsUnaware;
            int blinks2 = blinks;
            var phase0 = GameState.Instance.CurrentPhase;
            bool thrownC = blink.TryThrowAt(Ground(100f, -83f) + Vector3.up * 0.1f);
            deadline = Time.time + 4f;
            while (blinks == blinks2 && fizzles <= 1 && Time.time < deadline) yield return null;
            yield return new WaitForSeconds(0.6f);
            Log($"blink C: crouched, thrown={thrownC} blinked={blinks - blinks2}: now {FlatDist(player.transform.position, dogPos):F1} m behind the dog; " +
                $"dog unaware {unawareBefore}->{(dog != null && dog.IsUnaware)} suspicion={(dog != null ? dog.Suspicion : -1f):F2} blinksTotal={blink.Blinks} left={blink.Count} " +
                $"(expect True, 1: ~3 m; True->True, 0.00 = the blink is silent; 2, {P.blinkMax - 2})");

            BlinkThrower.Blinked -= onBlink;
            BlinkThrower.Fizzled -= onFizzle;
            motor.ExternalCrouch = false;
            ClearEnemies();
            playerHP.ResetHP();
        }

        // ---------- 无人机 ----------

        IEnumerator DroneProbe()
        {
            var b = RelayObjective.All.FirstOrDefault(r => r.relayId == "B");
            var grenades = player.GetComponent<GrenadeThrower>();
            if (AIDirector.Instance == null || AIDirector.Instance.droneTemplate == null) { Log("drone: no drone template"); yield break; }

            ClearEnemies();
            MateActive(false);
            playerHP.ResetHP();
            motor.ExternalCrouch = false;
            yield return new WaitForSeconds(1.6f); // 等上一个探针的连射扩散恢复

            // A：三架都背对玩家悬停。30 m 那架一枪暗杀；29 m 那架被枪声惊动；48 m 那架听不到（枪声传 35 m）
            Vector3 pp = Ground(100f, -100f);
            var d1 = SpawnDrone(new Vector3(100f, DR.patrolHeight, -70f), Vector3.forward);
            var d2 = SpawnDrone(new Vector3(85f, DR.patrolHeight, -75f), Vector3.forward);
            var d3 = SpawnDrone(new Vector3(100f, DR.patrolHeight, -52f), Vector3.forward);
            PlacePlayer(pp, Ground(100f, -70f));
            yield return new WaitForSeconds(1f);
            bool unawareBefore = d1.IsUnaware && d2.IsUnaware && d3.IsUnaware;
            var d1HP = d1.GetComponent<Health>();
            int registry0 = EnemyRegistry.All.Count;
            weapon.FireAt(d1.AimPoint);
            yield return new WaitForSeconds(0.4f);
            Log($"drone A: unaware30mBehind={unawareBefore} assassinateOneShot={Dead(d1HP)} registry {registry0}->{EnemyRegistry.All.Count} " +
                $"drone29m aware={!d2.IsUnaware} ({d2.DetectReason}) drone48m unaware={d3.IsUnaware} (expect True, True, 3->2, True loud, True)");
            d3.gameObject.SetActive(false);
            Destroy(d3.gameObject);

            // B：被惊动的那架完成一轮"盘旋 → 预警 → 俯冲点射 → 拉升"。玩家站着不动，子弹躲不掉
            var seen = new List<DroneAI.DroneState>();
            float warnAt = -1f, strafeAt = -1f, minAlt = float.MaxValue;
            bool warnShot = false;
            float hp0 = playerHP.currentHP;
            int fired0 = EnemyBullet.FiredCount, hit0 = EnemyBullet.HitCount;
            float deadline = Time.time + 12f;
            while (Time.time < deadline && d2 != null && d2.IsAlive)
            {
                var st = d2.State;
                if (seen.Count == 0 || seen[seen.Count - 1] != st) seen.Add(st);
                if (st == DroneAI.DroneState.Warn && warnAt < 0f)
                {
                    warnAt = Time.time;
                    // 转过去正对着它，等镜头稳住再截（同一帧截的话整张图都是运动模糊）。玩家站着不动，转头不影响后面的结果
                    Vector3 toDrone = d2.transform.position - player.transform.position;
                    toDrone.y = 0f;
                    if (toDrone.sqrMagnitude > 0.01f) player.transform.rotation = Quaternion.LookRotation(toDrone);
                }
                if (!warnShot && warnAt > 0f && st == DroneAI.DroneState.Warn && Time.time >= warnAt + 0.3f)
                {
                    warnShot = true;
                    Shot("selftest_drone_warn.png"); // 预警中段：机腹红灯 + HUD 提示
                }
                if (st == DroneAI.DroneState.Strafe && strafeAt < 0f) strafeAt = Time.time;
                minAlt = Mathf.Min(minAlt, d2.transform.position.y);
                if (st == DroneAI.DroneState.Orbit && strafeAt > 0f) break; // 打完一轮回到盘旋
                yield return null;
            }
            yield return new WaitForSeconds(0.4f); // 等最后一发落地
            int firedB = EnemyBullet.FiredCount - fired0, hitB = EnemyBullet.HitCount - hit0;
            Log($"drone B: states=[{string.Join(",", seen)}] warn={(strafeAt - warnAt):F2} s shots={firedB} hitsOnStandingPlayer={hitB} " +
                $"playerHP {hp0}->{playerHP.currentHP} minAltitude={minAlt:F1} m target={(d2 != null && d2.Target == playerHP ? "player" : "?")} " +
                $"(expect Orbit,Warn,Strafe,Climb,Orbit; ~{DR.warnTime:F2}; {DR.burstShots}; {DR.burstShots - 1}-{DR.burstShots}; -{DR.bulletDamage} per hit; >= {DR.minAltitude:F1}; player)");

            // C：下一次预警一亮就横着走（走路速度），子弹只做一部分预判，大多落在身后
            playerHP.ResetHP();
            deadline = Time.time + 8f;
            while (Time.time < deadline && d2 != null && d2.State != DroneAI.DroneState.Warn) yield return null;
            bool warned = d2 != null && d2.State == DroneAI.DroneState.Warn;
            int hit1 = EnemyBullet.HitCount, fired1 = EnemyBullet.FiredCount;
            if (warned)
            {
                Vector3 to = d2.transform.position - player.transform.position;
                to.y = 0f;
                motor.UseExternalMove = true;
                motor.ExternalMove = Vector3.Cross(Vector3.up, to.normalized);
                deadline = Time.time + 4f;
                bool strafed = false;
                while (Time.time < deadline && d2 != null)
                {
                    if (d2.State == DroneAI.DroneState.Strafe) strafed = true;
                    else if (strafed) break;
                    yield return null;
                }
                yield return new WaitForSeconds(0.4f);
                motor.ExternalMove = Vector3.zero;
                motor.UseExternalMove = false;
            }
            Log($"drone C: warned={warned} walking sideways from the warning: shots={EnemyBullet.FiredCount - fired1} hits={EnemyBullet.HitCount - hit1} " +
                $"playerHP {playerHP.currentHP} (expect True, {DR.burstShots}, 0-1 = most shots land behind a walking target)");
            ClearEnemies();
            playerHP.ResetHP();

            // D：EMP 扔在地上。头顶悬停的无人机坠毁，砸伤落点 2 m 外那只（被炸伤、也被瘫痪的）狗
            if (grenades != null && grenades.Count > 0)
            {
                motor.ExternalCrouch = true;
                yield return null;
                yield return null;
                Vector3 g = Ground(100f, -86f);
                PlacePlayer(Ground(100f, -98f), g);
                var d4 = SpawnDrone(new Vector3(g.x, DR.patrolHeight, g.z), Vector3.forward);
                var dog = Spawn(Ground(g.x + 2f, g.z), Vector3.forward);
                var dogHP = dog.GetComponent<Health>();
                Vector3 dogAim = dog.AimPoint;
                yield return new WaitForSeconds(0.4f);

                int affected = -1;
                Vector3 empCenter = g;
                System.Action<Vector3, float, int> onDet = (c, r, n) => { affected = n; empCenter = c; };
                GrenadeThrower.Detonated += onDet;
                bool thrown = grenades.TryThrowAt(g + Vector3.up * 0.3f);
                deadline = Time.time + 4f;
                while (affected < 0 && Time.time < deadline) yield return null;
                GrenadeThrower.Detonated -= onDet;
                yield return null;
                bool crashing = d4 != null && d4.State == DroneAI.DroneState.Crashing;
                bool paralyzed = dog != null && dog.IsParalyzed;
                yield return new WaitForSeconds(1.3f);
                Log($"drone D: thrown={thrown} affected={affected} droneCrashingAtOnce={crashing} dogParalyzed={paralyzed} " +
                    $"after impact: droneState={(d4 != null ? d4.State.ToString() : "gone")} dogHP {D.maxHP}->{(dogHP != null ? dogHP.currentHP : -1f):F0} " +
                    $"(expect True, 2, True, True, Dead, ->{D.maxHP - BlastDamageAt(empCenter, dogAim) - DR.crashDamage:F0} = " +
                    $"-{BlastDamageAt(empCenter, dogAim):F0} blast -{DR.crashDamage} crash)");
                ClearEnemies();
                motor.ExternalCrouch = false;
            }
            else Log("drone D: skipped, no EMP left");

            // E：目标选择。平时打最近的人（队友），有人在读 relay 就改打读条的人（玩家）
            if (b != null && mate != null && !b.IsCut)
            {
                Vector3 rp = b.transform.position;
                PlacePlayer(Ground(rp.x, rp.z - 2f), rp);
                MateActive(true);
                yield return null;
                mate.DebugPlace(Ground(rp.x, rp.z - 5f));
                var d5 = SpawnDrone(new Vector3(rp.x, DR.patrolHeight, rp.z - 20f), Vector3.back);
                var d5HP = d5.GetComponent<Health>();
                d5HP.maxHP = 9999f;   // 队友会打它：这个探针里别让它被打下来
                d5HP.ResetHP();
                d5.ForceAware(null, "test");
                yield return new WaitForSeconds(0.2f);
                string first = TargetName(d5);
                b.ExternalHold = true;
                yield return new WaitForSeconds(0.9f);
                bool reading = b.IsInteracting;
                string second = TargetName(d5);
                b.ExternalHold = false;
                Log($"drone E: nearest member is the mate -> target={first}; player reading={reading} -> target={second} (expect mate; True, player)");
                ClearEnemies();
                MateActive(false);
            }
            else Log($"drone E: skipped (relayB={(b != null)} mate={(mate != null)})");
            playerHP.ResetHP();
        }

        string TargetName(DroneAI d)
        {
            if (d == null || d.Target == null) return "none";
            if (d.Target == playerHP) return "player";
            return mate != null && d.Target == mate.GetComponent<Health>() ? "mate" : d.Target.name;
        }

        // ---------- 枪兵 ----------

        IEnumerator GunnerProbe()
        {
            if (AIDirector.Instance == null || AIDirector.Instance.gunnerTemplate == null) { Log("gunner: no gunner template"); yield break; }

            ClearEnemies();
            MateActive(false);
            playerHP.ResetHP();
            motor.ExternalCrouch = false;
            yield return new WaitForSeconds(0.5f);

            // A：三名都背对玩家。20 m 那名一枪暗杀；另一名离玩家 20 m，被枪声惊动；38 m 那名听不到（枪声传 30 m）
            Vector3 pp = Ground(100f, -100f);
            var g1 = SpawnGunner(Ground(100f, -80f), Vector3.forward);
            var g2 = SpawnGunner(Ground(88f, -84f), Vector3.forward);
            var g3 = SpawnGunner(Ground(100f, -62f), Vector3.forward);
            PlacePlayer(pp, Ground(100f, -80f));
            yield return new WaitForSeconds(1f);
            bool unawareBefore = g1.IsUnaware && g2.IsUnaware && g3.IsUnaware;
            var g1HP = g1.Health;
            int registry0 = EnemyRegistry.All.Count;
            weapon.FireAt(g1.AimPoint);
            yield return new WaitForSeconds(0.4f);
            Log($"gunner A: unaware20mBehind={unawareBefore} assassinateOneShot={Dead(g1HP)} registry {registry0}->{EnemyRegistry.All.Count} " +
                $"gunner20m aware={!g2.IsUnaware} ({g2.DetectReason}) gunner38m unaware={g3.IsUnaware} (expect True, True, 3->2, True loud, True)");
            g3.gameObject.SetActive(false);
            Destroy(g3.gameObject);

            // B：一名新的枪兵，从它被惊动的那一帧开始看完一轮"索敌 → 推进 → 瞄准 → 点射 → 换位"。玩家站着不动。
            // （不沿用 A 里被枪声惊动的那名：等到这里它已经瞄了一半，状态和瞄准时间都只能看到后半截）
            ClearEnemies();
            playerHP.ResetHP();
            yield return null;
            g2 = SpawnGunner(Ground(100f, -82f), Vector3.back);
            g2.ForceAware(playerHP, "test");
            var seen = new List<GunnerAI.GunnerState>();
            float aimAt = -1f, burstAt = -1f;
            bool laserSeen = false, repositioned = false;
            float hp0 = playerHP.currentHP;
            int fired0 = EnemyBullet.FiredCount, hit0 = EnemyBullet.HitCount;
            float deadline = Time.time + 12f;
            while (Time.time < deadline && g2 != null && g2.IsAlive)
            {
                var st = g2.State;
                if (seen.Count == 0 || seen[seen.Count - 1] != st) seen.Add(st);
                if (st == GunnerAI.GunnerState.Aim && aimAt < 0f) aimAt = Time.time;
                if (st == GunnerAI.GunnerState.Burst && burstAt < 0f) burstAt = Time.time;
                if (g2.IsAimingAt(playerHP)) laserSeen = true;
                if (st == GunnerAI.GunnerState.Reposition) repositioned = true;
                else if (repositioned) break; // 换位结束，一轮打完
                yield return null;
            }
            yield return new WaitForSeconds(0.5f); // 等最后一发落地
            int firedB = EnemyBullet.FiredCount - fired0, hitB = EnemyBullet.HitCount - hit0;
            Log($"gunner B: states=[{string.Join(",", seen)}] aim={(burstAt - aimAt):F2} s aimingAtPlayer={laserSeen} shots={firedB} hitsOnStandingPlayer={hitB} " +
                $"playerHP {hp0}->{playerHP.currentHP} (expect Alert,Advance,Aim,Burst,Reposition,Advance; ~{G.aimTime:F2}; True; {G.burstShots}; " +
                $"{G.burstShots - 1}-{G.burstShots}; -{G.bulletDamage} per hit)");
            ClearEnemies();
            playerHP.ResetHP();

            // C：一堵墙挡在中间时它看不见人，不瞄准、不开火；墙撤掉之后才瞄准。激光一亮就横着走，子弹大多落在身后
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "TestWall";
            wall.transform.position = new Vector3(100f, 1.5f, -92f);
            wall.transform.localScale = new Vector3(14f, 3f, 0.5f);
            Physics.SyncTransforms();
            PlacePlayer(pp, Ground(100f, -84f));
            var g4 = SpawnGunner(Ground(100f, -84f), Vector3.back);
            g4.ForceAware(playerHP, "test");
            int fired1 = EnemyBullet.FiredCount;
            bool aimedBehindWall = false;
            deadline = Time.time + 1.2f;
            while (Time.time < deadline)
            {
                if (g4.State == GunnerAI.GunnerState.Aim || g4.State == GunnerAI.GunnerState.Burst) aimedBehindWall = true;
                yield return null;
            }
            int firedBehindWall = EnemyBullet.FiredCount - fired1;
            wall.SetActive(false);
            Destroy(wall);

            int fired2 = EnemyBullet.FiredCount, hit2 = EnemyBullet.HitCount;
            bool aimedAfter = false, burstSeen = false;
            deadline = Time.time + 6f;
            while (Time.time < deadline && g4 != null && g4.IsAlive)
            {
                var st = g4.State;
                if (st == GunnerAI.GunnerState.Aim && !aimedAfter)
                {
                    aimedAfter = true;
                    Vector3 to = g4.transform.position - player.transform.position;
                    to.y = 0f;
                    motor.UseExternalMove = true;
                    motor.ExternalMove = Vector3.Cross(Vector3.up, to.normalized);
                }
                if (st == GunnerAI.GunnerState.Burst) burstSeen = true;
                else if (burstSeen) break;
                yield return null;
            }
            yield return new WaitForSeconds(0.5f);
            motor.ExternalMove = Vector3.zero;
            motor.UseExternalMove = false;
            Log($"gunner C: wall in between for 1.2 s: aimed={aimedBehindWall} shots={firedBehindWall}; wall removed: aimed={aimedAfter}; " +
                $"walking sideways from the laser: shots={EnemyBullet.FiredCount - fired2} hits={EnemyBullet.HitCount - hit2} playerHP {playerHP.currentHP} " +
                $"(expect False, 0; True; {G.burstShots}, 0-1 = most shots land behind a walking target)");
            ClearEnemies();
            playerHP.ResetHP();

            // D：EMP 瘫痪，瘫痪时可以处决
            motor.ExternalCrouch = true;
            yield return null;
            yield return null;
            var g5 = SpawnGunner(Ground(100f, -88f), Vector3.forward);
            var g5HP = g5.Health;
            PlacePlayer(Ground(100f, -98f), Ground(100f, -88f));
            yield return new WaitForSeconds(0.3f);
            bool unaware5 = g5.IsUnaware;
            int affected = EmpGrenade.Pulse(g5.transform.position, P.empRadius, P.empHeight);
            yield return null;
            bool paralyzed = g5.IsParalyzed, executable = g5.CanBeExecuted;
            PlacePlayer(Ground(100f, -89.2f), Ground(100f, -88f));
            yield return null;
            int reserve0 = weapon.Reserve;
            bool executed = melee.DebugExecuteNow();
            yield return null;
            Log($"gunner D: unawareBefore={unaware5} EMP affected={affected} paralyzed={paralyzed} executable={executable}; executed={executed} dead={Dead(g5HP)} " +
                $"reserve {reserve0}->{weapon.Reserve} (expect True, 1, True, True; True, True, +{melee.ExecuteAmmoRefund})");
            ClearEnemies();
            motor.ExternalCrouch = false;
            playerHP.ResetHP();
        }

        // ---------- 精英 ----------

        IEnumerator EliteProbe()
        {
            var director = AIDirector.Instance;
            var gs = GameState.Instance;
            var grenades = player.GetComponent<GrenadeThrower>();
            if (director == null || director.eliteTemplate == null) { Log("elite: no elite template"); yield break; }
            var alarmT = director.config != null ? director.config.alarm : AlarmTuning.Default;

            ClearEnemies();
            MateActive(false);
            playerHP.ResetHP();
            motor.ExternalCrouch = false;
            weapon.RefillAll();
            yield return new WaitForSeconds(1.6f); // 等上一个探针的连射扩散恢复

            float launchT = -1f, boomT = -1f;
            int victims = -1, eliteKills = 0;
            System.Action<Vector3> onLaunch = c => launchT = Time.time;
            System.Action<Vector3, int> onBoom = (c, n) => { boomT = Time.time; victims = n; };
            System.Action<IEnemy> onKill = e => { if (e.Kind == "elite") eliteKills++; };
            MortarShell.Launched += onLaunch;
            MortarShell.Exploded += onBoom;
            EnemyRegistry.Killed += onKill;

            // A：休眠在岗位上；小队走进守卫点 wakeRadius 内才启动。启动后警报的威胁点上限打三折
            Vector3 ep = Ground(100f, -70f);
            PlacePlayer(Ground(100f, -106f), ep);                 // 36 m：圈外
            var elite = SpawnElite(ep, Vector3.back, ep);
            elite.DebugAbilities(false, false, false, false); // 这个探针只看 v0.6 的那几样；新招式在 EliteMovesProbe 里一样一样看
            var eliteHP = elite.Health;
            yield return new WaitForSeconds(0.5f);
            bool dormant = elite.State == EliteAI.EliteState.Dormant && elite.IsUnaware;
            int cap0 = director.ThreatCap;
            PlacePlayer(Ground(100f, -92f), ep);                  // 22 m：圈内
            yield return new WaitForSeconds(0.3f);
            elite.DebugDelaySummon(999f); // 启动 8 s 后的那次召唤会落在后面的探针里：推迟掉，E 里再手动触发
            Log($"elite A: dormantAt36m={dormant} at 22 m state={elite.State} ({elite.WakeReason}) engaged={(EliteAI.Engaged == elite)} " +
                $"threatCap {cap0}->{director.ThreatCap} (expect True, Active proximity, True, {alarmT.maxAwareThreat}->" +
                $"{Mathf.RoundToInt(alarmT.maxAwareThreat * alarmT.eliteCapMultiplier)})");

            // B：护甲与散热口。正面 ×0.5；散热口没暴露时也是 ×0.5；EMP 之后散热口 ×2，但打在别处仍然 ×0.5
            float hp = eliteHP.currentHP;
            weapon.FireAt(elite.AimPoint);
            yield return new WaitForSeconds(0.15f);
            float front = hp - eliteHP.currentHP;

            var ventT = elite.transform.Find("Vent");
            PlacePlayer(Ground(100f, -60f), ep);                  // 绕到背后 10 m
            yield return new WaitForSeconds(0.15f);
            hp = eliteHP.currentHP;
            weapon.FireAt(ventT.position);
            yield return new WaitForSeconds(0.15f);
            float ventClosed = hp - eliteHP.currentHP;

            int affected = EmpGrenade.Pulse(elite.transform.position, P.empRadius, P.empHeight);
            yield return null;
            var stunState = elite.State;
            bool exposed = elite.VentExposed;
            hp = eliteHP.currentHP;
            weapon.FireAt(ventT.position);
            yield return new WaitForSeconds(0.15f);
            float ventOpen = hp - eliteHP.currentHP;
            hp = eliteHP.currentHP;
            weapon.FireAt(elite.transform.position + Vector3.up * 2.4f); // 背面、散热口上方：打在机身上
            yield return new WaitForSeconds(0.15f);
            float bodyWhileOpen = hp - eliteHP.currentHP;
            yield return new WaitForSeconds(E.empVentTime);
            Log($"elite B: rifle {P.rifleDamage} -> front {front}, vent closed {ventClosed}; EMP affected={affected} state={stunState} ventExposed={exposed} " +
                $"-> vent {ventOpen}, body {bodyWhileOpen}; {E.empVentTime + 0.3f:F1} s later state={elite.State} ventExposed={elite.VentExposed} " +
                $"(expect {P.rifleDamage * E.armorMultiplier}, {P.rifleDamage * E.armorMultiplier}; 1 Stunned True -> " +
                $"{P.rifleDamage * E.ventMultiplier}, {P.rifleDamage * E.armorMultiplier}; Active False)");

            // C：迫击炮。站住、散热口打开 → ventLead 秒后出膛（预警圈出现）→ mortarWarning 秒后落地。站着不动的人挨一发
            playerHP.ResetHP();
            launchT = boomT = -1f;
            elite.DebugMortarNow();
            float braceT = -1f, ventOffT = -1f;
            bool ventWhileBracing = false, mortarShot = false, mortarShotLate = false;
            float deadline = Time.time + 6f;
            while (Time.time < deadline)
            {
                if (braceT < 0f && elite.IsBracing) { braceT = Time.time; ventWhileBracing = elite.VentExposed; }
                if (braceT > 0f && ventOffT < 0f && !elite.VentExposed) ventOffT = Time.time;
                // 出膛后 0.8 s 截一张：玩家在它背后 10 m，散热口亮着、脚下是预警圈、顶上是 Boss 血条
                if (!mortarShot && launchT > 0f && Time.time >= launchT + 0.8f) { mortarShot = true; Shot("selftest_elite_mortar.png"); }
                // 落地前 0.2 s 再截一张：圈心的亮斑快长到圈边了
                if (!mortarShotLate && launchT > 0f && Time.time >= launchT + E.mortarWarning - 0.2f) { mortarShotLate = true; Shot("selftest_elite_mortar_late.png"); }
                if (boomT > 0f && ventOffT > 0f) break;
                yield return null;
            }
            Log($"elite C: braced={(braceT > 0f)} ventOpenWhileBracing={ventWhileBracing} launch after {launchT - braceT:F2} s, impact after {boomT - launchT:F2} s, " +
                $"vent open for {ventOffT - braceT:F2} s; standing player hit={victims} hp 100->{playerHP.currentHP} " +
                $"(expect True, True, ~{E.ventLead:F2}, ~{E.mortarWarning:F2}, ~{E.ventWindow:F2}; 1, 100->{100f - E.mortarDamage})");

            // D：下一发自己来（间隔 mortarInterval）。这次预警圈一出现就走开，不挨炸
            playerHP.ResetHP();
            launchT = boomT = -1f;
            victims = -1;
            float brace2 = -1f;
            bool walking = false;
            deadline = Time.time + E.mortarInterval + 4f;
            while (Time.time < deadline)
            {
                if (brace2 < 0f && elite.IsBracing) brace2 = Time.time;
                if (launchT > 0f && !walking)
                {
                    walking = true;
                    motor.UseExternalMove = true;
                    motor.ExternalMove = Vector3.right;
                }
                if (boomT > 0f) break;
                yield return null;
            }
            motor.ExternalMove = Vector3.zero;
            motor.UseExternalMove = false;
            Log($"elite D: next mortar {brace2 - braceT:F1} s after the first; walked out of the ring: hit={victims} hp {playerHP.currentHP} " +
                $"(expect ~{E.mortarInterval:F1}; 0, 100)");

            // E：召唤。F：血量过半狂暴，散热口窗口变长
            int dogsBefore = DogAI.All.Count;
            int summons0 = elite.Summons;
            elite.DebugSummonNow();
            yield return new WaitForSeconds(0.3f);
            int summoned = DogAI.All.Count(d => d != null && d.name.StartsWith("Dog_elite"));
            int summonedAware = DogAI.All.Count(d => d != null && d.name.StartsWith("Dog_elite") && !d.IsUnaware);
            int summonEvents = elite.Summons - summons0;
            foreach (var d in DogAI.All.ToArray())
            {
                d.gameObject.SetActive(false); // 别让它们在后面的步骤里咬人
                Destroy(d.gameObject);
            }

            bool enragedBefore = elite.IsEnraged;
            eliteHP.TakeDamage(eliteHP.currentHP - E.maxHP * (E.enrageBelow - 0.05f), elite.AimPoint, Vector3.up, gameObject);
            yield return null;
            bool enraged = elite.IsEnraged;
            elite.DebugMortarNow();
            float brace3 = -1f, ventOff3 = -1f;
            deadline = Time.time + 5f;
            while (Time.time < deadline)
            {
                if (brace3 < 0f && elite.IsBracing) brace3 = Time.time;
                if (brace3 > 0f && !elite.VentExposed) { ventOff3 = Time.time; break; }
                yield return null;
            }
            // 狂暴之后再召一次：这次是 summonCountEnraged 只（v0.9.3）
            elite.DebugSummonNow();
            yield return new WaitForSeconds(0.9f); // 它可能还在收开炮的架势：等这一招收完、过了空档才轮到召唤
            int summonedEnraged = DogAI.All.Count(d => d != null && d.name.StartsWith("Dog_elite"));
            foreach (var d in DogAI.All.ToArray())
            {
                d.gameObject.SetActive(false);
                Destroy(d.gameObject);
            }
            elite.DebugDelaySummon(999f);
            Log($"elite E: dogsBefore={dogsBefore} summonEvents={summonEvents} summoned={summoned} aware={summonedAware}; hp={eliteHP.currentHP:F0}/{E.maxHP:F0} enraged {enragedBefore}->{enraged} " +
                $"vent open for {ventOff3 - brace3:F2} s; summon again while enraged: {summonedEnraged} " +
                $"(expect 0, 1, {E.summonCount}, {E.summonCount}; False->True, ~{E.ventWindowEnraged:F2}; {E.summonCountEnraged})");

            // F：断电后感知距离缩短；一开枪又恢复
            var relayB = RelayObjective.All.FirstOrDefault(r => r.relayId == "B");
            if (relayB != null && !relayB.IsCut) relayB.DebugHold(relayB.Duration);
            PlacePlayer(Ground(100f, -48f), ep);                  // 22 m：断电时在感知距离之外
            playerHP.ResetHP();
            yield return new WaitForSeconds(Mathf.Max(0f, E.loudMemory - (Time.time - SquadNoise.LastLoudTime)) + 0.8f);
            bool quiet = elite.HasTarget;
            bool torchSeen = false, darkAgain = true;
            if (torch != null)
            {
                torch.Set(true);                                  // 开手电：按灯亮的距离被感知
                yield return new WaitForSeconds(0.7f);
                torchSeen = elite.HasTarget;
                torch.Set(false);
                yield return new WaitForSeconds(0.7f);
                darkAgain = elite.HasTarget;
            }
            weapon.FireAt(player.transform.position + Vector3.up * 30f);
            yield return new WaitForSeconds(0.7f);
            bool afterShot = elite.HasTarget;
            Log($"elite F: blackout={gs.Blackout} player silent at 22 m -> hasTarget={quiet}; flashlight on -> {torchSeen}, off again -> {darkAgain}; after a gunshot -> hasTarget={afterShot} " +
                $"(expect True, False = beyond {E.blackoutPerceiveRadius} m in the dark; True, False; True)");

            // G：relay C 切断 → 停炮，retreatDelay 秒后退场；不算击杀，没有战利品，威胁点上限恢复。
            // 走真实的"relay 切断"事件（C 在前面的探针里已经切过，这里再发一次），不直接调 Retreat()：
            // bot 见红圈必躲、读不完 C，这条线只有这里覆盖得到
            int registry0 = EnemyRegistry.All.Count;
            int mortars0 = MortarShell.FiredCount;
            gs.CutRelay("C");
            yield return new WaitForSeconds(0.2f);
            var leavingState = elite.State;
            int capLeaving = director.ThreatCap;
            yield return new WaitForSeconds(E.retreatDelay + 0.3f);
            Log($"elite G: relay C cut event -> state={leavingState} threatCap={capLeaving}; {E.retreatDelay + 0.5f:F1} s later gone={(elite == null)} " +
                $"mortarsWhileLeaving={MortarShell.FiredCount - mortars0} registry {registry0}->{EnemyRegistry.All.Count} eliteKills={eliteKills} lootCrates={LootCrate.All.Count} " +
                $"(expect Leaving {alarmT.maxAwareThreat}; True, 0, {registry0}->{registry0 - 1}, 0, 0)");
            ClearEnemies();
            playerHP.ResetHP();

            // H：守卫点很远、所以靠近叫不醒的一只：打它一下就启动；击杀掉战利品箱，走过去拿
            var e2 = SpawnElite(ep, Vector3.back, Ground(-110f, 110f));
            e2.DebugAbilities(false, false, false, false);
            yield return new WaitForSeconds(0.3f);
            var stateNear = e2.State;
            e2.Health.TakeDamage(10f, e2.AimPoint, Vector3.up, gameObject);
            yield return null;
            string woke = $"{e2.State} ({e2.WakeReason})";
            e2.Health.TakeDamage(99999f, e2.AimPoint, Vector3.up, gameObject);
            yield return null;
            var crate = LootCrate.All.FirstOrDefault();
            bool dropped = crate != null; // 现在就记下来：箱子被拿走后会自毁
            int emp0 = grenades != null ? grenades.Count : -1;
            var blinkH = player.GetComponent<BlinkThrower>();
            int blinkH0 = blinkH != null ? blinkH.Count : -1;
            if (crate != null) PlacePlayer(Ground(crate.transform.position.x, crate.transform.position.z), ep);
            yield return new WaitForSeconds(0.3f);
            Log($"elite H: far from its guard point state={stateNear}; hit -> {woke}; killed: eliteKills={eliteKills} lootDropped={dropped} " +
                $"taken={(dropped && crate == null)} EMP {emp0}->{(grenades != null ? grenades.Count : -1)} blink {blinkH0}->{(blinkH != null ? blinkH.Count : -1)} mag={weapon.MagAmmo} reserve={weapon.Reserve} " +
                $"(expect Dormant; Active (hit); 1, True, True, ->{P.empMax}, ->{Mathf.Min(P.blinkMax, blinkH0 + E.lootBlink)}, mag {weapon.MagSize} and reserve >= {weapon.ReserveMax})");

            MortarShell.Launched -= onLaunch;
            MortarShell.Exploded -= onBoom;
            EnemyRegistry.Killed -= onKill;
            ClearEnemies();
            playerHP.ResetHP();
        }

        // ---------- 最后一颗子弹（v0.9.2）----------

        /// <summary>
        /// A 触发：一下重击把精英从斩杀线上方打下去——血量停在线上（不会直接打死），它踉跄、散热口大开；玩家的枪锁住只剩一发，
        ///   没有散布，换枪 / 换弹都不行，刚上膛的 0.6 s 里打不出去；之后再打它不掉血；队友不再拿它当目标。
        /// B 打中：中间隔着一名枪兵照样打得到（穿过去、不伤他）——精英当场停机、掉战利品，枪解锁，弹匣和强力武器的子弹都没动过。
        /// C 打空：中间隔着一堵墙——任务失败。
        /// D 作废：它因为 relay C 切断开始退场——那一发不用打了，枪还回来；正在退场的精英再掉到 1/4 以下也不触发。
        /// </summary>
        IEnumerator LastBulletProbe()
        {
            var director = AIDirector.Instance;
            var gs = GameState.Instance;
            if (director == null || director.eliteTemplate == null) { Log("last bullet: no elite template"); yield break; }
            var AD = weapon.config != null ? weapon.config.airdrop : AirdropTuning.Default;
            bool hasPower = AD.weapons != null && AD.weapons.Length > 0;

            ClearEnemies();
            MateActive(false);
            playerHP.ResetHP();
            motor.ExternalCrouch = false;
            weapon.RefillAll();
            weapon.DebugClearPower();
            yield return new WaitForSeconds(1.6f); // 等上一个探针的连射扩散恢复

            // 这时候已经断电了：精英的感知距离只有 blackoutPerceiveRadius，所以玩家放在 12 m 处
            Vector3 ep = Ground(100f, -60f), pp = Ground(100f, -72f);
            float floor = E.maxHP * E.lastBulletBelow;
            int died = 0, cancelled = 0;
            System.Action<EliteAI> onDied = e => died++;
            System.Action onCancel = () => cancelled++;
            EliteAI.Died += onDied;
            LastBullet.Cancelled += onCancel;

            // 一只开着"最后一颗子弹"、别的招式都关掉的精英
            System.Func<EliteAI> boss = () =>
            {
                var e = SpawnElite(ep, Vector3.back, ep);
                e.DebugAbilities(false, false, false, false);
                e.DebugLastBullet(true);
                return e;
            };
            // 一下重击打穿斩杀线：从线上方 30 点打 500
            System.Action<EliteAI> breach = e =>
            {
                e.Health.currentHP = floor + 30f;
                e.Health.TakeDamage(500f, e.AimPoint, Vector3.up, player);
            };

            // A
            PlacePlayer(pp, ep);
            var elite = boss();
            yield return new WaitForSeconds(0.3f);
            elite.DebugDelaySummon(999f);
            elite.DebugDelayMortar(999f);
            elite.Health.TakeDamage(10f, elite.AimPoint, Vector3.up, player); // 打醒它
            if (hasPower) { weapon.GivePower(AD.weapons[0]); weapon.SelectSlot(-1); }
            int slotAmmo0 = weapon.SlotAmmo(0);
            MateActive(true);
            mate.DebugPlace(Ground(97f, -74f));
            yield return new WaitForSeconds(1.2f);
            bool mateOnItBefore = ReferenceEquals(mate.Target, elite);
            weapon.FireAt(player.transform.position + Vector3.up * 30f); // 步枪朝天打一发：弹匣不满，后面才看得出"换弹被拒绝"
            yield return new WaitForSeconds(0.2f);
            int mag0 = weapon.MagAmmo, reserve0 = weapon.Reserve;
            bool enragedBefore = elite.IsEnraged;

            breach(elite);
            bool early = weapon.FireAt(elite.AimPoint); // 刚上膛：打不出去
            float hpA = elite.Health.currentHP;
            var stateA = elite.State;
            string ventA = $"{elite.VentExposed} ({elite.VentReason})";
            bool activeA = LastBullet.Active && ReferenceEquals(LastBullet.Elite, elite);
            bool lockedA = weapon.LastBulletMode;
            int inHand = weapon.AmmoInHand;
            yield return null;
            yield return null;
            float spreadA = weapon.CurrentSpreadDeg;
            bool switched = weapon.SelectSlot(0);
            weapon.StartReload();
            bool reloading = weapon.IsReloading;
            elite.Health.TakeDamage(999f, elite.AimPoint, Vector3.up, player);
            float hpAfterMore = elite.Health.currentHP;
            Shot("selftest_lastbullet.png"); // 队友的那句话、规则、右下角的"1"
            yield return new WaitForSeconds(0.7f);
            bool mateOnItAfter = ReferenceEquals(mate.Target, elite);
            MateActive(false);
            Log($"last bullet A: mateOnTheEliteBefore={mateOnItBefore}; one 500 hit from {floor + 30f:F0} hp -> hp={hpA:F0} state={stateA} enraged {enragedBefore}->{elite.IsEnraged} " +
                $"ventExposed={ventA} active={activeA} weaponLocked={lockedA} ammoInHand={inHand} shotInTheSameFrame={early} spread={spreadA:F2} deg " +
                $"switchToSlot2={switched} reloading={reloading}; another 999 damage -> hp={hpAfterMore:F0} alive={elite.IsAlive}; mateOnTheEliteAfter={mateOnItAfter} " +
                $"(expect True; hp={floor:F0} Stunned False->True True (last bullet) True True 1 False 0.00 False False; hp={floor:F0} True; False)");

            // B
            var blocker = SpawnGunner(Ground(100f, -66f), Vector3.forward);
            var blockerHP = blocker.GetComponent<Health>();
            yield return null;
            Physics.SyncTransforms();
            Vector3 eye = weapon.cam.transform.position;
            Vector3 lowAim = elite.transform.position + Vector3.up * 1f;
            bool inTheWay = Physics.Raycast(eye, (lowAim - eye).normalized, out var first, 60f, ~0, QueryTriggerInteraction.Ignore) &&
                            first.collider.GetComponentInParent<GunnerAI>() == blocker;
            float blockerHP0 = blockerHP.currentHP;
            int crates0 = LootCrate.All.Count, hits0 = LastBullet.Hits, died0 = died;
            var phaseB0 = gs.CurrentPhase;
            bool firedB = weapon.FireAt(lowAim);
            bool activeB = LastBullet.Active, lockedB = weapon.LastBulletMode, aliveB = elite.IsAlive;
            float blockerHP1 = blockerHP.currentHP;
            yield return null;
            bool backToPower = hasPower && weapon.SelectSlot(0);
            Log($"last bullet B: a gunner standing in the line of fire={inTheWay}; fired={firedB} hits +{LastBullet.Hits - hits0} eliteAlive={aliveB} eliteDied +{died - died0} " +
                $"lootDropped={LootCrate.All.Count > crates0} gunnerHP {blockerHP0:F0}->{blockerHP1:F0} phase {phaseB0}->{gs.CurrentPhase} active={activeB} weaponLocked={lockedB} " +
                $"mag {mag0}->{weapon.MagAmmo} reserve {reserve0}->{weapon.Reserve} switchToSlot2={backToPower} its ammo {slotAmmo0}->{weapon.SlotAmmo(0)} " +
                $"(expect True; True +1 False +1 True, HP unchanged = the round passes through, phase unchanged, False False, mag and reserve unchanged, {hasPower}, unchanged)");
            weapon.SelectSlot(-1);
            ClearEnemies();
            foreach (var crate in LootCrate.All.ToArray()) if (crate != null) Destroy(crate.gameObject);
            yield return null;

            // C
            elite = boss();
            yield return new WaitForSeconds(0.3f);
            elite.DebugDelaySummon(999f);
            elite.DebugDelayMortar(999f);
            elite.Health.TakeDamage(10f, elite.AimPoint, Vector3.up, player);
            breach(elite);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "TestWall";
            wall.transform.position = new Vector3(100f, 1.5f, -66f);
            wall.transform.localScale = new Vector3(6f, 3f, 0.5f);
            Physics.SyncTransforms();
            yield return new WaitForSeconds(0.8f);
            int misses0 = LastBullet.Misses;
            var phaseC0 = gs.CurrentPhase;
            bool firedC = weapon.FireAt(elite.AimPoint);
            var phaseC1 = gs.CurrentPhase;
            bool reasonGiven = !string.IsNullOrEmpty(gs.LoseReason);
            bool aliveC = elite.IsAlive;
            float hpC = elite.Health.currentHP;
            int missesC = LastBullet.Misses - misses0;
            bool activeC = LastBullet.Active;
            gs.DebugReopen(phaseC0);       // 同一帧里拨回去：后面的探针接着用这一局
            director.DebugFreeze(true);
            Destroy(wall);
            Log($"last bullet C: a wall between the player and the elite: fired={firedC} misses +{missesC} phase {phaseC0}->{phaseC1} reasonGiven={reasonGiven} " +
                $"eliteAlive={aliveC} hp={hpC:F0} active={activeC} (expect True +1 {phaseC0}->Lost True True {floor:F0} False)");
            ClearEnemies();
            yield return null;

            // D
            elite = boss();
            yield return new WaitForSeconds(0.3f);
            elite.DebugDelaySummon(999f);
            elite.DebugDelayMortar(999f);
            elite.Health.TakeDamage(10f, elite.AimPoint, Vector3.up, player);
            breach(elite);
            yield return new WaitForSeconds(0.3f);
            bool activeD0 = LastBullet.Active;
            int cancelled0 = cancelled, magD0 = weapon.MagAmmo;
            elite.Retreat();
            bool activeD1 = LastBullet.Active, lockedD = weapon.LastBulletMode;
            var stateD = elite.State;
            elite.Health.TakeDamage(100f, elite.AimPoint, Vector3.up, player);
            float hpD = elite.Health.currentHP;
            bool activeD2 = LastBullet.Active;
            yield return new WaitForSeconds(0.5f);
            bool rifleBack = weapon.FireAt(player.transform.position + Vector3.up * 30f);
            Log($"last bullet D: active={activeD0}; the elite retreats -> active={activeD1} cancelled +{cancelled - cancelled0} weaponLocked={lockedD} state={stateD}; " +
                $"100 more damage while it is leaving: hp {floor:F0}->{hpD:F0} active={activeD2}; rifle fires again={rifleBack} mag {magD0}->{weapon.MagAmmo} " +
                $"(expect True; False +1 False Leaving; ->{floor - 100f:F0} False = a leaving elite takes damage as usual; True, -1)");

            EliteAI.Died -= onDied;
            LastBullet.Cancelled -= onCancel;
            ClearEnemies();
            weapon.DebugClearPower();
            weapon.RefillAll();
            playerHP.ResetHP();
            yield return null;
        }

        // ---------- 精英的新招式（v0.7）：冲撞 / 机炮 / 震地 / 狂暴三连炮 ----------

        IEnumerator EliteMovesProbe()
        {
            var director = AIDirector.Instance;
            if (director == null || director.eliteTemplate == null) { Log("elite moves: no elite template"); yield break; }

            ClearEnemies();
            MateActive(false);
            playerHP.ResetHP();
            motor.ExternalCrouch = false;
            weapon.RefillAll();
            yield return new WaitForSeconds(1.6f); // 等上一个探针的连射扩散恢复

            // 这时候已经断电了：精英的感知距离只有 blackoutPerceiveRadius，所以玩家都放在 12 m 处
            Vector3 ep = Ground(100f, -60f);
            Vector3 pp = Ground(100f, -72f);
            const EliteAI.EliteAction Windup = EliteAI.EliteAction.ChargeWindup, Charging = EliteAI.EliteAction.Charging,
                Overheat = EliteAI.EliteAction.Overheat, Cannon = EliteAI.EliteAction.Cannon;

            // I：冲撞。精英面朝南，玩家在正前方 12 m。通道一出现就横着走：撞不到；它冲过头、过热，这时从背后打散热口是 ×2
            PlacePlayer(pp, ep);
            var elite = SpawnElite(ep, Vector3.back, ep);
            elite.DebugAbilities(true, false, false, false);
            yield return new WaitForSeconds(0.3f);
            elite.DebugDelaySummon(999f);
            elite.DebugChargeNow();

            float windupAt = -1f, chargeAt = -1f, overheatAt = -1f, ventOffAt = -1f;
            bool laneOverPlayer = false;
            float travelled = -1f, hpAfterCharge = -1f, ventDamage = -1f;
            string ventReason = "?";
            Vector3 startPos = elite.transform.position;
            float deadline = Time.time + 8f;
            while (Time.time < deadline)
            {
                var act = elite.Action;
                if (act == Windup && windupAt < 0f)
                {
                    windupAt = Time.time;
                    laneOverPlayer = EliteAI.ChargeThreatens(player.transform.position, 0f, out _);
                    motor.UseExternalMove = true;
                    motor.ExternalMove = Vector3.right; // 垂直于冲撞方向
                }
                if (act == Charging && chargeAt < 0f) chargeAt = Time.time;
                if (act == Overheat && overheatAt < 0f)
                {
                    overheatAt = Time.time;
                    motor.ExternalMove = Vector3.zero;
                    motor.UseExternalMove = false;
                    hpAfterCharge = playerHP.currentHP;
                    travelled = Vector3.Distance(startPos, elite.transform.position);
                    ventReason = elite.VentReason;
                    // 站到它正后方 8 m 打散热口（它冲的是南，背朝北）
                    Vector3 behind = elite.transform.position - elite.transform.forward * 8f;
                    PlacePlayer(Ground(behind.x, behind.z), elite.transform.position);
                    yield return null;
                    float hp = elite.Health.currentHP;
                    weapon.FireAt(elite.transform.Find("Vent").position);
                    yield return new WaitForSeconds(0.15f);
                    ventDamage = hp - elite.Health.currentHP;
                }
                if (overheatAt > 0f && !elite.VentExposed) { ventOffAt = Time.time; break; }
                yield return null;
            }
            motor.ExternalMove = Vector3.zero;
            motor.UseExternalMove = false;
            Log($"elite I: charge windup={chargeAt - windupAt:F2} s laneOverPlayer={laneOverPlayer} travelled={travelled:F1} m; walked sideways from the lane: playerHP {hpAfterCharge}; " +
                $"overheat ({ventReason}): vent open for {ventOffAt - overheatAt:F2} s, vent shot from behind -{ventDamage} " +
                $"(expect ~{E.chargeWindup:F2}, True, ~{E.chargeDistance:F0}; 100; overheat ~{E.chargeOverheat:F2}, -{P.rifleDamage * E.ventMultiplier})");

            // J1：站着不动：挨一下
            ClearEnemies();
            playerHP.ResetHP();
            yield return null;
            PlacePlayer(pp, ep);
            elite = SpawnElite(ep, Vector3.back, ep);
            elite.DebugAbilities(true, false, false, false);
            yield return new WaitForSeconds(0.3f);
            elite.DebugDelaySummon(999f);
            int chargeHits0 = EliteAI.ChargeHitsTotal;
            elite.DebugChargeNow();
            bool charged = false;
            deadline = Time.time + 6f;
            while (Time.time < deadline)
            {
                if (elite.Action == Charging) charged = true;
                else if (charged) break;
                yield return null;
            }
            float hpStood = playerHP.currentHP;
            int chargeHits = EliteAI.ChargeHitsTotal - chargeHits0;

            // J2：墙挡在它和人中间（人在墙后）：它不冲——自己撞墙等于白送一个散热口窗口
            ClearEnemies();
            playerHP.ResetHP();
            yield return null;
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "TestWall";
            wall.transform.position = new Vector3(100f, 1.5f, -69f);
            wall.transform.localScale = new Vector3(16f, 3f, 0.5f);
            Physics.SyncTransforms();
            PlacePlayer(pp, ep);
            elite = SpawnElite(ep, Vector3.back, ep);
            elite.DebugAbilities(true, false, false, false);
            yield return new WaitForSeconds(0.3f);
            elite.DebugDelaySummon(999f);
            elite.DebugChargeNow();
            bool chargedAtWall = false;
            deadline = Time.time + 2f;
            while (Time.time < deadline)
            {
                if (elite.Action == Windup || elite.Action == Charging) chargedAtWall = true;
                yield return null;
            }

            // J3：把墙挪到人身后 3 m：它冲，人横着走开，它冲过头撞上墙——眩晕，散热口暴露，人没事
            wall.transform.position = new Vector3(100f, 1.5f, -75f);
            Physics.SyncTransforms();
            int crashes0 = EliteAI.CrashesTotal;
            startPos = elite.transform.position;
            elite.DebugChargeNow();
            float stunAt = -1f, stunEnd = -1f, crashTravel = -1f;
            bool ventAtCrash = false, sidestepping = false;
            string crashReason = "?";
            deadline = Time.time + 9f;
            while (Time.time < deadline)
            {
                if (elite.Action == Windup && !sidestepping)
                {
                    sidestepping = true;
                    motor.UseExternalMove = true;
                    motor.ExternalMove = Vector3.right;
                }
                bool stunned = elite.State == EliteAI.EliteState.Stunned;
                if (stunned && stunAt < 0f)
                {
                    stunAt = Time.time;
                    motor.ExternalMove = Vector3.zero;
                    motor.UseExternalMove = false;
                    crashTravel = Vector3.Distance(startPos, elite.transform.position);
                    ventAtCrash = elite.VentExposed;
                    crashReason = elite.VentReason;
                }
                if (stunAt > 0f && !stunned) { stunEnd = Time.time; break; }
                yield return null;
            }
            motor.ExternalMove = Vector3.zero;
            motor.UseExternalMove = false;
            Log($"elite J: stood in the lane: chargeHits={chargeHits} playerHP 100->{hpStood}; wall between it and the player: charged={chargedAtWall}; " +
                $"wall 3 m behind the player, player sidestepped: crashes +{EliteAI.CrashesTotal - crashes0} after {crashTravel:F1} m " +
                $"ventExposed={ventAtCrash} ({crashReason}) stunned for {stunEnd - stunAt:F2} s playerHP {playerHP.currentHP} " +
                $"(expect 1, 100->{100f - E.chargeDamage}; False; +1, ~13-14 m, True crash, ~{E.chargeCrashStun:F2}, 100)");
            wall.SetActive(false);
            Destroy(wall);

            // K：机炮。站着不动：基本全中；从激光亮起就横着走：全空；站到它身后：不开炮
            ClearEnemies();
            playerHP.ResetHP();
            yield return null;
            PlacePlayer(pp, ep);
            elite = SpawnElite(ep, Vector3.back, ep);
            elite.DebugAbilities(false, true, false, false);
            yield return new WaitForSeconds(0.3f);
            elite.DebugDelaySummon(999f);

            int fired0 = EnemyBullet.FiredCount, hit0 = EnemyBullet.HitCount;
            float aimAt = -1f, firstShotAt = -1f;
            bool aimingAtPlayer = false, began = false;
            elite.DebugCannonNow();
            deadline = Time.time + 6f;
            while (Time.time < deadline)
            {
                bool cannon = elite.Action == Cannon;
                if (cannon && aimAt < 0f) aimAt = Time.time;
                if (cannon && EliteAI.CannonAimingAt(playerHP, out _)) aimingAtPlayer = true;
                if (firstShotAt < 0f && EnemyBullet.FiredCount > fired0) firstShotAt = Time.time;
                if (cannon) began = true;
                else if (began) break;
                yield return null;
            }
            yield return new WaitForSeconds(0.5f); // 等最后一发落地
            int shotsStanding = EnemyBullet.FiredCount - fired0, hitsStanding = EnemyBullet.HitCount - hit0;
            float hpStanding = playerHP.currentHP;

            playerHP.ResetHP();
            fired0 = EnemyBullet.FiredCount;
            hit0 = EnemyBullet.HitCount;
            began = false;
            elite.DebugCannonNow();
            deadline = Time.time + 6f;
            while (Time.time < deadline)
            {
                bool cannon = elite.Action == Cannon;
                if (cannon && !began)
                {
                    began = true;
                    motor.UseExternalMove = true;
                    motor.ExternalMove = Vector3.right;
                }
                else if (!cannon && began) break;
                yield return null;
            }
            yield return new WaitForSeconds(0.5f);
            motor.ExternalMove = Vector3.zero;
            motor.UseExternalMove = false;
            int shotsWalking = EnemyBullet.FiredCount - fired0, hitsWalking = EnemyBullet.HitCount - hit0;

            Vector3 back = elite.transform.position - elite.transform.forward * 10f;
            PlacePlayer(Ground(back.x, back.z), elite.transform.position);
            fired0 = EnemyBullet.FiredCount;
            bool cannonFromBehind = false;
            elite.DebugCannonNow();
            deadline = Time.time + 0.8f; // 再久它就转过来了
            while (Time.time < deadline)
            {
                if (elite.Action == Cannon) cannonFromBehind = true;
                yield return null;
            }
            Log($"elite K: cannon aim={firstShotAt - aimAt:F2} s aimingAtPlayer={aimingAtPlayer}; standing: shots={shotsStanding} hits={hitsStanding} playerHP 100->{hpStanding}; " +
                $"walking sideways from the laser: shots={shotsWalking} hits={hitsWalking}; standing behind it: cannon={cannonFromBehind} shots={EnemyBullet.FiredCount - fired0} " +
                $"(expect ~{E.cannonAimTime:F2}, True; {E.cannonShots}, {E.cannonShots - 1}-{E.cannonShots}, -{E.cannonDamage} per hit; {E.cannonShots}, 0-1; False, 0)");

            // L1：震地。贴在它身后 3 m 不走：stompLinger 秒后出预警圈，再过 stompWarning 秒落地
            ClearEnemies();
            playerHP.ResetHP();
            yield return null;
            float ringAt = -1f, boomAt = -1f, ringRadius = -1f;
            int victims = 0, booms = 0;
            var boomTimes = new List<float>();
            System.Action<Vector3> onRing = c =>
            {
                if (ringAt < 0f) ringAt = Time.time;
                foreach (var s in MortarShell.Active) if (s != null) ringRadius = s.Radius;
            };
            System.Action<Vector3, int> onBoom = (c, n) => { boomAt = Time.time; boomTimes.Add(Time.time); victims += n; booms++; };
            MortarShell.Launched += onRing;
            MortarShell.Exploded += onBoom;

            elite = SpawnElite(ep, Vector3.back, ep);
            elite.DebugAbilities(false, false, true, false);
            PlacePlayer(Ground(100f, -57f), ep);
            float placedAt = Time.time;
            yield return new WaitForSeconds(0.2f);
            elite.DebugDelaySummon(999f);
            elite.DebugDelayMortar(999f);
            deadline = Time.time + 5f;
            while (boomAt < 0f && Time.time < deadline) yield return null;
            yield return null;
            Log($"elite L: player 3 m behind it: stomp ring after {ringAt - placedAt:F2} s radius={ringRadius:F0} m, lands {boomAt - ringAt:F2} s later; stayed put: hit={victims} playerHP 100->{playerHP.currentHP} " +
                $"(expect ~{E.stompLinger:F2}, {E.stompRadius:F0}, ~{E.stompWarning:F2}; 1, 100->{100f - E.stompDamage})");

            // L2：狂暴之后一次三发，依次落地。站着不动的人只挨脚下那一发
            ClearEnemies();
            playerHP.ResetHP();
            yield return null;
            PlacePlayer(pp, ep);
            elite = SpawnElite(ep, Vector3.back, ep);
            elite.DebugAbilities(false, false, false, true);
            yield return new WaitForSeconds(0.3f);
            elite.DebugDelaySummon(999f);
            elite.Health.TakeDamage(elite.Health.currentHP - E.maxHP * (E.enrageBelow - 0.05f), elite.AimPoint, Vector3.up, gameObject);
            yield return null;
            ringAt = -1f;
            victims = 0;
            booms = 0;
            boomTimes.Clear();
            int shells0 = MortarShell.FiredCount;
            elite.DebugMortarNow();
            deadline = Time.time + 6f;
            while (booms < 3 && Time.time < deadline) yield return null;
            yield return null;
            string impacts = string.Join(" / ", boomTimes.Select(t => (t - ringAt).ToString("F2")));
            Log($"elite M: enraged={elite.IsEnraged} one volley: shells={MortarShell.FiredCount - shells0} landing {impacts} s after launch; " +
                $"standing player hit={victims} playerHP 100->{playerHP.currentHP} " +
                $"(expect True, 3, ~{E.mortarWarning:F2} / {E.mortarWarning + E.salvoStagger:F2} / {E.mortarWarning + 2f * E.salvoStagger:F2}; 1, 100->{100f - E.mortarDamage})");

            MortarShell.Launched -= onRing;
            MortarShell.Exploded -= onBoom;
            ClearEnemies();
            playerHP.ResetHP();
        }

        // ---------- 手电与暗处（SPEC §7.4）----------

        /// <summary>
        /// 断电之后才有意义，所以排在精英探针（那里切了 relay B）后面。
        /// A 手电：关着时敌人只在很短的距离内看得见人，一开就按灯亮的距离被看见（狗 / 无人机 / 枪兵各一次）。
        /// B 光圈：站在常亮的光圈里，不开手电也一样被看见；场景里的撤离信标带着一个光圈。
        /// C 队友的手电跟着队长开关。
        /// D 暗伏卡：断电后才抽得到，刷出来的敌人没察觉、原地潜伏，占着预算；惊动之后转成已察觉的威胁点。
        /// </summary>
        IEnumerator LightProbe()
        {
            var gs = GameState.Instance;
            var dir = AIDirector.Instance;
            if (torch == null) { Log("light: no Flashlight on the player (rebuild the scene: BakeNav.Run)"); yield break; }
            if (dir == null) { Log("light: no AIDirector"); yield break; }
            if (!gs.Blackout)
            {
                var relayB = RelayObjective.All.FirstOrDefault(r => r.relayId == "B");
                if (relayB != null && !relayB.IsCut) relayB.DebugHold(relayB.Duration);
                yield return null;
            }

            ClearEnemies();
            MateActive(false);
            playerHP.ResetHP();
            motor.ExternalCrouch = false;
            torch.Set(false);
            // 前面的探针刚开过枪、炸过炮：等枪声的记忆过去，不然敌人是被"听见"的
            float memory = Mathf.Max(Mathf.Max(D.loudMemory, DR.loudMemory), Mathf.Max(G.loudMemory, E.loudMemory));
            yield return new WaitForSeconds(Mathf.Max(0f, memory - (Time.time - SquadNoise.LastLoudTime)) + 0.5f);

            // A：玩家站着不动，敌人面朝玩家，距离在"断电无光"和"灯亮"两个视觉距离之间
            var lines = new List<string>();
            Vector3 pp = Ground(80f, -58f), dp = Ground(80f, -40f);                 // 狗：18 m
            PlacePlayer(pp, dp);
            var dog = Spawn(dp, pp - dp);
            if (dog != null) yield return TorchCheck("dog 18 m", dog, () => dog.DetectReason, D.sightConfirmFar, lines);
            ClearEnemies();
            playerHP.ResetHP();

            pp = Ground(100f, -100f);
            Vector3 ap = new Vector3(100f, DR.patrolHeight, -75f);                  // 无人机：水平 25 m
            PlacePlayer(pp, Ground(100f, -75f));
            var drone = SpawnDrone(ap, Vector3.back);
            if (drone != null) yield return TorchCheck("drone 25 m", drone, () => drone.DetectReason, DR.sightConfirmFar, lines);
            ClearEnemies();
            playerHP.ResetHP();

            Vector3 gp = Ground(100f, -80f);                                        // 枪兵：20 m
            PlacePlayer(pp, gp);
            var gunner = SpawnGunner(gp, Vector3.back);
            if (gunner != null) yield return TorchCheck("gunner 20 m", gunner, () => gunner.DetectReason, G.sightConfirmFar, lines);
            ClearEnemies();
            playerHP.ResetHP();
            Log($"light A: blackout={gs.Blackout}; {string.Join("; ", lines)} " +
                $"(expect True; each: True ~0.00, True vision; dark / lit reach: dog {D.blackoutVisionRadius}/{D.detectionRadius}, " +
                $"drone {DR.blackoutVisionRadius}/{DR.visionRadius}, gunner {G.blackoutVisionRadius}/{G.visionRadius} m)");

            // B：光圈。手电关着；玩家脚下放一个临时光圈 → 18 m 外的狗照样看得见
            torch.Set(false);
            pp = Ground(80f, -58f);
            PlacePlayer(pp, dp);
            dog = Spawn(dp, pp - dp);
            yield return new WaitForSeconds(D.sightConfirmFar + 0.7f);
            bool darkUnaware = dog != null && dog.IsUnaware;
            bool litBefore = SquadLight.IsLit(player.transform.position);
            var beacon = FindFirstObjectByType<LightZone>(); // 场景里原有的那个（撤离信标）
            var zoneGo = new GameObject("TestLightZone");
            zoneGo.transform.position = pp;
            zoneGo.AddComponent<LightZone>().radius = 4f;
            bool litInZone = SquadLight.IsLit(player.transform.position);
            bool litOutside = SquadLight.IsLit(pp + Vector3.right * 4.5f);
            float deadline = Time.time + D.sightConfirmFar + 1.5f;
            while (dog != null && dog.IsUnaware && Time.time < deadline) yield return null;
            string zoneSeen = dog != null ? $"{!dog.IsUnaware} ({dog.DetectReason})" : "no dog";
            Destroy(zoneGo);
            ClearEnemies();
            playerHP.ResetHP();
            yield return null;
            bool litAfter = SquadLight.IsLit(player.transform.position);

            string beaconInfo = "none";
            if (beacon != null)
            {
                Vector3 bc = beacon.transform.position;
                beaconInfo = $"radius={beacon.radius} inside={SquadLight.IsLit(bc + Vector3.forward * (beacon.radius - 0.5f))} " +
                             $"outside={SquadLight.IsLit(bc + Vector3.forward * (beacon.radius + 0.5f))}";
            }
            Log($"light B: flashlight off: dog at 18 m unaware={darkUnaware} lit={litBefore}; a 4 m light zone under the player -> lit={litInZone} (4.5 m away lit={litOutside}) " +
                $"dog aware={zoneSeen}; zone removed -> lit={litAfter}; exfil beacon zone {beaconInfo} " +
                $"(expect True False; True (False), True vision; False; a radius, inside True, outside False)");

            // C：队友的手电跟着队长
            if (mate != null)
            {
                MateActive(true);
                mate.DebugPlace(Ground(78f, -60f));
                yield return null;
                yield return null;
                bool beam0 = mate.beam != null && mate.beam.enabled;
                torch.Set(true);
                yield return null;
                yield return null;
                Shot("selftest_look_flashlight.png"); // 断电后开着手电
                yield return new WaitForSeconds(0.3f); // 截图要到后面的帧才真正写盘：灯得一直亮着
                bool beam1 = mate.beam != null && mate.beam.enabled;
                bool own1 = torch.beam != null && torch.beam.enabled;
                torch.Set(false);
                yield return null;
                yield return null;
                bool beam2 = mate.beam != null && mate.beam.enabled;
                bool own2 = torch.beam != null && torch.beam.enabled;
                Log($"light C: mateBeam={(mate.beam != null)} off={beam0}; leader on -> own={own1} mate={beam1}; off -> own={own2} mate={beam2} " +
                    $"(expect True False; True True; False False)");
                MateActive(false);
            }

            // D：暗伏卡。只让 Director 抽这一张；玩家关着手电站着不动
            var AT = dir.config != null ? dir.config.alarm : AlarmTuning.Default;
            PlacePlayer(Ground(80f, -60f), Ground(80f, -40f));
            torch.Set(false);
            yield return null;
            bool tellWasAmbush = false;
            System.Action<RelayObjective, float> onTell = (r, s) => tellWasAmbush = dir.CardIsAmbush;
            AIDirector.TellStarted += onTell;
            dir.DebugAnyPhase(true); // 三个 relay 都切完了，阶段是撤离：这一版的 Director 平时只在 relay 阶段运转
            dir.DebugFreeze(false);
            dir.DebugRestart(false);
            bool drawable = dir.DebugCanDraw("ambush");
            dir.DebugForceCard("ambush");
            int cards0 = dir.CardHistory.Count;
            dir.DebugTrigger("probe ambush");
            deadline = Time.time + AT.tellSeconds + 3f;
            while (dir.CardHistory.Count == cards0 && Time.time < deadline) yield return null;
            string card = dir.CardHistory.Count > cards0 ? dir.CardHistory[dir.CardHistory.Count - 1] : "none";
            yield return new WaitForSeconds(2f); // 潜伏着的：2 s 过去还是没察觉
            var lurking = EnemyRegistry.All.Where(e => IsDirectorSpawn(e)).ToList();
            int unaware = lurking.Count(e => e.IsUnaware);
            float nearest = lurking.Count > 0 ? lurking.Min(e => Vector3.Distance(e.transform.position, player.transform.position)) : -1f;
            int lurk0 = dir.LurkingThreat(), aware0 = EnemyRegistry.AwareThreatPoints();
            var stateLurking = dir.State;

            // 惊动其中一只：它嚎叫，同伴跟着醒；潜伏的威胁点转成已察觉的
            if (lurking.Count > 0) lurking[0].Alert(playerHP, "test");
            yield return new WaitForSeconds(1.5f);
            int lurk1 = dir.LurkingThreat(), aware1 = EnemyRegistry.AwareThreatPoints();
            ClearEnemies();
            yield return null;
            yield return null;
            var stateCleared = dir.State;
            Log($"light D: ambushDrawable={drawable} tellIsAmbush={tellWasAmbush} card '{card}' spawned {lurking.Count} unaware={unaware} nearest {nearest:F0} m; " +
                $"lurking threat {lurk0} aware {aware0} state={stateLurking}; one alerted -> lurking {lurk1} aware {aware1}; cleared -> {stateCleared} " +
                $"(expect True True 'ambush' 4, 4, beyond {D.blackoutVisionRadius} m; {4 * AT.dogThreat} 0 Peak; lurking + aware = {4 * AT.dogThreat} with aware >= {AT.dogThreat}; Relax)");

            AIDirector.TellStarted -= onTell;
            dir.DebugForceCard(null);
            dir.DebugFreeze(true);
            dir.DebugAnyPhase(false);
            ClearEnemies();
            playerHP.ResetHP();
            weapon.RefillAll();
        }

        /// <summary>手电关着等一阵 → 应该还没察觉；打开 → 应该靠视觉发现。结果写进 lines。</summary>
        IEnumerator TorchCheck(string label, IEnemy e, System.Func<string> reason, float confirmFar, List<string> lines)
        {
            torch.Set(false);
            yield return new WaitForSeconds(confirmFar + 0.7f);
            bool darkUnaware = e.IsUnaware;
            float darkSuspicion = e.Suspicion;
            torch.Set(true);
            float deadline = Time.time + confirmFar + 1.5f;
            while (e.IsAlive && e.IsUnaware && Time.time < deadline) yield return null;
            lines.Add($"{label}: flashlight off unaware={darkUnaware} suspicion={darkSuspicion:F2}, on -> aware={!e.IsUnaware} ({reason()})");
            torch.Set(false);
        }

        // ---------- 撤离防守 / 登船 / 结算（SPEC §4.2、§4.3、§6.7）----------

        /// <summary>
        /// 三个 relay 在前面的探针里都切完了，阶段已经是 Defense。
        /// A 走到信标 → 预备（第一波的预警）→ 计时开始，第一波从被点名的入口外面进来。
        /// B 走出信标周围计时暂停；后两波各有预警，三波点名三个不同的入口；船在结束前开始降落。
        /// C 登船窗口：指令收回到跟随；终局卡不超过硬上限；不在着陆台上按 E 没用；松手进度清零；窗口超时 = 失败。
        /// D 再走一遍：在着陆台上按住 E → 胜利，剩下的敌人关掉；结算的分数和评级按 §4.3 的算法核对。
        /// 等待都用 DebugJump 跳过：真实的 60 s 全程和按键（E）只有 bot / 人工覆盖。
        /// </summary>
        IEnumerator ExfilProbe()
        {
            var ex = ExfilController.Instance;
            var dir = AIDirector.Instance;
            var gs = GameState.Instance;
            if (ex == null || dir == null || ex.entrances.Length == 0)
            {
                Log($"exfil: skipped: controller={(ex != null)} director={(dir != null)} (rebuild the scene: BakeNav.Run)");
                yield break;
            }
            var X = weapon.config != null ? weapon.config.exfil : ExfilTuning.Default;
            var AT = dir.config != null ? dir.config.alarm : AlarmTuning.Default;
            Vector3 atBeacon = Ground(ex.beacon.x, ex.beacon.z - 3f), outside = Ground(ex.beacon.x + 30f, ex.beacon.z);

            ClearEnemies();
            MateActive(false);
            playerHP.ResetHP();
            weapon.RefillAll();
            motor.ExternalCrouch = false;
            SquadOrders.Hold(ex.beacon);     // 看登船时会不会被收回到"跟随"
            dir.DebugFreeze(false);
            dir.DebugRestart(false);         // 不补散兵：下面数到的敌人都是脉冲 / 终局卡刷出来的

            int landed = 0, landedCount = -1;
            string landedLabel = "";
            System.Action<ExfilController.Entrance, int> onPulse = (e, n) => { landed++; landedLabel = e.label; landedCount = n; };
            ExfilController.PulseLanded += onPulse;

            // A
            PlacePlayer(outside, ex.beacon);
            yield return null;
            yield return null;
            var stage0 = ex.Current;
            bool zone0 = ex.PlayerInZone, defense0 = dir.DefenseMode;
            PlacePlayer(atBeacon, ex.beacon);
            yield return null;
            yield return null;
            var stage1 = ex.Current;
            float hold1 = ex.HoldTime, in1 = ex.NextPulseIn;
            bool warn1 = ex.HasWarning, defense1 = dir.DefenseMode;
            string first = ex.NextEntrance.label;

            float deadline = Time.time + X.prepSeconds + 2f;
            while (landed == 0 && Time.time < deadline) yield return null;
            float holdAtPulse = ex.HoldTime;
            var stage2 = ex.Current;
            yield return null;
            var wave = EnemyRegistry.All.Where(e => IsDirectorSpawn(e)).ToList();
            int waveAware = wave.Count(e => !e.IsUnaware);
            float farthest = 0f;
            var named = ex.entrances.FirstOrDefault(e => e.label == landedLabel);
            if (named.spawnPoints != null && named.spawnPoints.Length > 0)
                foreach (var e in wave)
                    farthest = Mathf.Max(farthest, named.spawnPoints.Min(p => FlatDist(p, e.transform.position)));
            Log($"exfil A: 30 m out: stage={stage0} inZone={zone0} directorDefense={defense0}; at the beacon: stage={stage1} holdTime={hold1:F1} " +
                $"warning={warn1} ({first} in {in1:F1} s) directorDefense={defense1}; first pulse at holdTime={holdAtPulse:F1} stage={stage2} from {landedLabel}: " +
                $"spawned {landedCount} aware={waveAware} farthest from that entrance's spawn points {farthest:F1} m " +
                $"(expect Travel False False; Prep ~-{X.prepSeconds:F1} True (an entrance in ~{X.prepSeconds:F1} s) True; ~0.0 Hold from the same entrance: > 0, all aware, < 7 m)");

            // B
            ClearEnemies();
            yield return null;
            float h0 = ex.HoldTime;
            PlacePlayer(outside, ex.beacon);
            yield return new WaitForSeconds(1f);
            float pausedBy = ex.HoldTime - h0;
            bool zoneOut = ex.PlayerInZone;
            PlacePlayer(atBeacon, ex.beacon);
            yield return new WaitForSeconds(1f);
            float resumedBy = ex.HoldTime - h0 - pausedBy;

            var labels = new List<string> { landedLabel };
            var later = new List<string>();
            bool overCap = false;
            for (int i = 1; i < X.pulseTimes.Length; i++)
            {
                float at = X.pulseTimes[i];
                ex.DebugJump(at - X.pulseWarnSeconds - 0.5f, false);
                yield return null;
                yield return null;
                bool before = ex.HasWarning;
                ex.DebugJump(at - X.pulseWarnSeconds + 0.2f, false);
                yield return null;
                yield return null;
                bool during = ex.HasWarning;
                string who = ex.NextEntrance.label;
                int landedBefore = landed;
                ex.DebugJump(at - 0.05f, false);
                deadline = Time.time + 2f;
                while (landed == landedBefore && Time.time < deadline) yield return null;
                yield return null;
                labels.Add(landedLabel);
                later.Add($"pulse {i + 1}: warning {before}->{during} ({who}), came from {landedLabel} x{landedCount}");
                if (EnemyRegistry.AwareThreatPoints() > AT.maxAwareThreat) overCap = true;
                ClearEnemies();
                yield return null;
            }

            float descendAt = X.holdSeconds - X.shipDescendSeconds;
            ex.DebugJump(descendAt - 0.5f, true);
            yield return null;
            yield return null;
            bool ship0 = ex.ShipDescending;
            ex.DebugJump(descendAt + 0.5f, true);
            yield return null;
            yield return null;
            bool ship1 = ex.ShipDescending;
            Log($"exfil B: outside the zone for 1 s: holdTime +{pausedBy:F2} inZone={zoneOut}; back for 1 s: +{resumedBy:F2}; {string.Join("; ", later)}; " +
                $"entrances [{string.Join(",", labels)}] distinct={labels.Distinct().Count()} threatOverCap={overCap}; " +
                $"ship descending at {descendAt - 0.5f:F1} s={ship0}, at {descendAt + 0.5f:F1} s={ship1} " +
                $"(expect +0.00 False; ~+1.00; each pulse: warning False->True (X), came from the same X, > 0; {Mathf.Min(X.pulseTimes.Length, ex.entrances.Length)} distinct, False; False, True)");

            // C
            var orderBefore = SquadOrders.Current;
            ex.DebugJump(X.holdSeconds - 0.05f, true);
            deadline = Time.time + 2f;
            while (ex.Current != ExfilController.Stage.Boarding && Time.time < deadline) yield return null;
            var phaseBoarding = gs.CurrentPhase;
            float window = ex.BoardRemaining;
            yield return null;
            Shot("selftest_look_boarding.png"); // 登船窗口：从信标往北看，着陆台亮了、船落定了
            var orderAfter = SquadOrders.Current;
            deadline = Time.time + X.finaleDelay + 2f;
            while (!ex.FinalePlayed && Time.time < deadline) yield return null;
            yield return null;
            int finale = EnemyRegistry.All.Count(e => IsDirectorSpawn(e));
            int finaleThreat = EnemyRegistry.AwareThreatPoints();
            ClearEnemies();
            yield return null;

            ex.ExternalHold = true;          // 还站在信标旁边：按 E 没用
            yield return new WaitForSeconds(0.5f);
            bool onPad0 = ex.PlayerOnPad;
            float progAway = ex.BoardProgress;
            PlacePlayer(Ground(ex.landingPad.x, ex.landingPad.z - 1f), ex.landingPad);
            yield return new WaitForSeconds(1f);
            bool onPad1 = ex.PlayerOnPad;
            float progPad = ex.BoardProgress;
            ex.ExternalHold = false;
            yield return null;
            yield return null;
            float progReleased = ex.BoardProgress;
            ex.DebugSetBoardRemaining(0.3f);
            yield return new WaitForSeconds(0.6f);
            Log($"exfil C: boarding: phase={phaseBoarding} window={window:F1} s order {orderBefore}->{orderAfter}; finale: {finale} enemies, threat {finaleThreat}; " +
                $"E away from the pad: onPad={onPad0} progress={progAway:F2}; on the pad for 1 s: onPad={onPad1} progress={progPad:F2}; released: {progReleased:F2}; " +
                $"window runs out: phase={gs.CurrentPhase} reasonGiven={(gs.LoseReason.Length > 0)} stage={ex.Current} directorDefense={dir.DefenseMode} " +
                $"(expect Boarding ~{X.boardWindowSeconds:F1} Hold->Follow; {X.finaleDogs + X.finaleDrones} enemies when nothing else is alive, threat <= {AT.maxAwareThreat}; " +
                $"False 0.00; True ~{1f / X.boardHoldSeconds:F2}; 0.00; Lost True Done False)");

            // D
            gs.DebugReopen(GameState.Phase.Defense);
            ex.DebugReset();
            MateActive(true);                // 一名队友活着跟着：结算里是"带回 1 / 2"
            yield return null;
            var mateHP = mate != null ? mate.GetComponent<Health>() : null;
            if (mateHP != null && mateHP.IsDead) mate.Redeploy(Ground(ex.beacon.x + 2f, ex.beacon.z - 4f));
            yield return null;
            if (mateHP != null) mateHP.ResetHP();
            playerHP.ResetHP();
            PlacePlayer(atBeacon, ex.beacon);
            if (mate != null) mate.DebugPlace(Ground(ex.beacon.x + 2f, ex.beacon.z - 4f));
            yield return null;
            yield return null;
            var stageAgain = ex.Current;
            ex.DebugJump(X.holdSeconds - 0.05f, true);
            deadline = Time.time + 2f;
            while (ex.Current != ExfilController.Stage.Boarding && Time.time < deadline) yield return null;
            PlacePlayer(Ground(ex.landingPad.x, ex.landingPad.z - 1f), ex.landingPad);
            if (mate != null) mate.DebugPlace(Ground(ex.landingPad.x + 2f, ex.landingPad.z - 2f));
            var witness = Spawn(Ground(ex.landingPad.x - 30f, ex.landingPad.z - 5f), Vector3.left); // 30 m 外一只背对着的狗：胜利时应该被关掉
            ex.ExternalHold = true;
            float tWin = Time.time;
            deadline = Time.time + X.boardHoldSeconds + 2f;
            while (gs.CurrentPhase != GameState.Phase.Won && Time.time < deadline) yield return null;
            float took = Time.time - tWin;
            ex.ExternalHold = false;
            yield return null;
            var r = ex.LastResult;
            int expectScore = Mathf.Min(2, r.matesAlive) * 2 + (r.timesDowned == 0 ? 2 : r.timesDowned == 1 ? 1 : 0) + (r.eliteKilled ? 2 : 0) +
                              (r.seconds <= X.parSeconds ? 2 : r.seconds <= X.parSeconds * 1.5f ? 1 : 0);
            string expectGrade = expectScore >= X.gradeS ? "S" : expectScore >= X.gradeA ? "A" : expectScore >= X.gradeB ? "B" : "C";
            bool witnessOff = witness != null && !witness.gameObject.activeSelf;
            Log($"exfil D: second run: stage at the beacon={stageAgain}; held E on the pad: phase={gs.CurrentPhase} after {took:F1} s hasResult={ex.HasResult} " +
                $"matesAlive={r.matesAlive}/{r.matesTotal} timesDowned={r.timesDowned} eliteKilled={r.eliteKilled} time={r.seconds:F0} s score={r.score} grade={r.grade} " +
                $"enemySwitchedOff={witnessOff} " +
                $"(expect Prep; Won ~{X.boardHoldSeconds:F1} True 1/2, the player's downed count, True = an elite died earlier in this run; score {expectScore} grade {expectGrade} " +
                $"= 2 per mate + 2/1/0 for 0/1/more downs + 2 for the elite + 2/1/0 for time vs par {X.parSeconds:F0} s; True)");

            // 把这一局拨回"三个 relay 切完、还没去信标"，后面的探针接着用
            if (witness != null) Destroy(witness.gameObject);
            ExfilController.PulseLanded -= onPulse;
            gs.DebugReopen(GameState.Phase.Defense);
            ex.DebugReset();
            dir.DebugFreeze(true);
            SquadOrders.Follow();
            ClearEnemies();
            MateActive(false);
            playerHP.ResetHP();
            weapon.RefillAll();
            PlacePlayer(Ground(100f, -90f), Ground(100f, -80f));
            yield return null;
        }

        // ---------- 10. 治疗针与补给箱 ----------

        IEnumerator SurvivalProbe()
        {
            ClearEnemies();
            MateActive(false);

            // 满血时不让打针
            playerHP.ResetHP();
            int stims0 = stim.Count;
            bool fullHpRefused = !stim.TryUse();

            playerHP.TakeDamage(60f, player.transform.position, Vector3.up, gameObject);
            float hp0 = playerHP.currentHP;
            bool started = stim.TryUse();
            yield return null;
            bool firedWhileUsing = weapon.FireAt(player.transform.position + player.transform.forward * 20f);
            yield return new WaitForSeconds(3.4f);
            Log($"stim: refusedAtFullHP={fullHpRefused} started={started} canFireWhileInjecting={firedWhileUsing} hp {hp0}->{playerHP.currentHP} " +
                $"count {stims0}->{stim.Count} weaponSuppressedAfter={weapon.Suppressed} (expect True, True, False, 40->90, -1, False)");

            var crate = SupplyCrate.All.FirstOrDefault(c => c != null && !c.Used);
            if (crate == null) { Log("supply: no crate in scene"); yield break; }
            Vector3 cp = crate.transform.position;
            PlacePlayer(Ground(cp.x, cp.z - 1.5f), cp);
            yield return new WaitForSeconds(0.2f);
            int ammo0 = weapon.MagAmmo + weapon.Reserve;
            int stims1 = stim.Count;
            bool opened = crate.TryOpen();
            bool openedTwice = crate.TryOpen();
            Log($"supply: opened={opened} ammo {ammo0}->{weapon.MagAmmo + weapon.Reserve} (mag {weapon.MagAmmo}, reserve {weapon.Reserve}) " +
                $"stims {stims1}->{stim.Count} secondOpen={openedTwice} " +
                $"(expect True, mag {weapon.MagSize} and reserve >= {weapon.ReserveMax}, +1, False)");
        }

        // ---------- 11. 阵亡与重开 ----------

        IEnumerator DeathAndRestartProbe()
        {
            if (torch != null) torch.Set(true);
            yield return null;
            bool torchBefore = torch != null && torch.IsOn;
            // 这时候两名队友都是禁用的：玩家倒地之后没有人能救，soloLoseSeconds 后判负（SPEC §4.2）
            var gs = GameState.Instance;
            var SQ = weapon.config != null ? weapon.config.squad : SquadTuning.Default;
            var down = player.GetComponent<Downable>();
            int members = SquadRegistry.Members.Count;
            playerHP.TakeDamage(9999f, player.transform.position, Vector3.up, gameObject);
            yield return null;
            yield return null;
            bool downedFirst = playerHP.IsDowned;
            var phaseDowned = gs.CurrentPhase;
            float hopeless = down != null ? down.HopelessRemaining : -1f;
            float t0 = Time.time;
            float deadline = Time.time + SQ.soloLoseSeconds + 3f;
            while (gs.CurrentPhase != GameState.Phase.Lost && Time.time < deadline) yield return null;
            float lostAfter = Time.time - t0;
            yield return null;
            yield return null;
            Log($"death: squadMembers={members}; lethal hit -> downed={downedFirst} phase={phaseDowned} hopelessIn={hopeless:F1} s; {lostAfter:F1} s later phase={gs.CurrentPhase} " +
                $"reason='{gs.LoseReason}' motorDead={motor.IsDead} weaponSuppressed={weapon.Suppressed} " +
                $"flashlight {torchBefore}->{(torch != null && torch.IsOn)} squadLit={SquadLight.FlashlightOn} " +
                $"(expect 1; True, not Lost, ~{SQ.soloLoseSeconds:F1}; ~{SQ.soloLoseSeconds:F1} s Lost, non-empty, True, True, True->False, False)");

            gs.Restart();
            yield return new WaitForSeconds(1.5f);

            gs = GameState.Instance;
            bool rebound = BindPlayer();
            Log($"restart: gameState={(gs != null)} phase={(gs != null ? gs.CurrentPhase.ToString() : "?")} playerRebound={rebound} " +
                $"hp={(rebound ? playerHP.currentHP : -1f)} mag={(rebound ? weapon.MagAmmo : -1)} dogs={DogAI.All.Count} drones={DroneAI.All.Count} elites={EliteAI.All.Count} gunners={GunnerAI.All.Count} " +
                $"relays={RelayObjective.All.Count} crates={SupplyCrate.All.Count} squadMembers={SquadRegistry.Members.Count} " +
                $"hud={(FindFirstObjectByType<UI.GameHud>() != null)} director={(AIDirector.Instance != null)} " +
                $"blackout={(gs != null && gs.Blackout)} flashlightOn={(torch != null && torch.IsOn)} " +
                $"(expect True, Infiltration, True, full hp and mag, same counts as setup, 3 members, True, True, False, False)");
        }
    }
}
