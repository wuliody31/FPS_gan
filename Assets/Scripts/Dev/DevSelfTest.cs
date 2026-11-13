using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using FPSGan.AI;
using FPSGan.Core;
using FPSGan.Gameplay;
using FPSGan.Objectives;
using FPSGan.Squad;

namespace FPSGan.Dev
{
    /// <summary>
    /// 进入 Play Mode 后自动跑一遍玩法自检，结果写到 Console（搜 [SELFTEST]）。
    /// 菜单 FPSGan/Dev/Enable Self Test 开关；平时保持关闭——它会传送玩家、摆弄敌人、切断 relay。
    ///
    /// 约定：每个探针自己摆好需要的对象，其余敌人和队友整体 SetActive(false)；
    /// 所有循环都带上限；走的是代码入口（FireAt / DebugSlamNow / DebugHold…），不覆盖真实按键。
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
        SquadMate mate;
        readonly Dictionary<string, DogAI> dogs = new Dictionary<string, DogAI>();

        IEnumerator Start()
        {
            yield return new WaitForSeconds(1f);

            player = GameObject.FindGameObjectWithTag("Player");
            if (player == null) { Debug.Log("[SELFTEST] FAIL no player"); yield break; }
            motor = player.GetComponent<PlayerMotor>();
            weapon = player.GetComponent<Weapon>();
            playerHP = player.GetComponent<Health>();
            melee = player.GetComponent<MeleeSlam>();
            mate = FindFirstObjectByType<SquadMate>(FindObjectsInactive.Include);
            foreach (var d in FindObjectsByType<DogAI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                dogs[d.gameObject.name] = d;

            Debug.Log($"[SELFTEST] setup: hp={playerHP.currentHP}/{playerHP.maxHP} mag={weapon.MagAmmo} reserve={weapon.Reserve} " +
                      $"dogs={dogs.Count} mate={(mate != null)} phase={GameState.Instance.CurrentPhase}");

            yield return SpawnQuietProbe();
            yield return StealthProbe();
            yield return BaseProbe();
            yield return DogProbe();
            yield return RelayProbe();
            yield return SquadProbe();
            yield return BarrelProbe();

            Debug.Log("[SELFTEST] DONE");
        }

        // ---------- 工具 ----------

        DogAI Dog(string name) => dogs.TryGetValue(name, out var d) && d != null ? d : null;

        /// <summary>只激活点名的狗，其余整体禁用（只关脚本的话 NavMeshAgent 还会走）。</summary>
        void OnlyDogs(params string[] names)
        {
            foreach (var kv in dogs)
                if (kv.Value != null) kv.Value.gameObject.SetActive(names.Contains(kv.Key));
        }

        void MateActive(bool on)
        {
            if (mate != null) mate.gameObject.SetActive(on);
        }

        static Vector3 Ground(float x, float z) => new Vector3(x, 0f, z);

        void PlacePlayer(Vector3 groundPos, Vector3 lookAt)
        {
            motor.Teleport(groundPos + Vector3.up * 0.1f);
            Vector3 to = lookAt - groundPos;
            to.y = 0f;
            if (to.sqrMagnitude > 0.001f) player.transform.rotation = Quaternion.LookRotation(to);
            Physics.SyncTransforms();
        }

        static Vector3 Center(Component c)
        {
            var col = c.GetComponent<Collider>();
            return col != null ? col.bounds.center : c.transform.position;
        }

        // ---------- 0. 出生点 ----------

        /// <summary>什么都不做站 6 秒：没有狗应该发现小队，阶段保持 Infiltration。</summary>
        IEnumerator SpawnQuietProbe()
        {
            yield return new WaitForSeconds(6f);
            int unaware = dogs.Values.Count(d => d != null && d.IsUnaware);
            Debug.Log($"[SELFTEST] spawn: unawareDogs={unaware}/{dogs.Count} phase={GameState.Instance.CurrentPhase} " +
                      $"mateShots={(mate != null ? mate.ShotsFired : -1)} (expect all unaware, Infiltration, 0 shots)");
        }

        // ---------- 1. 潜行 ----------

        IEnumerator StealthProbe()
        {
            var d0 = Dog("Dog_0");
            var d2 = Dog("Dog_2");
            var d3 = Dog("Dog_3");
            var d4 = Dog("Dog_4");
            if (d0 == null || d2 == null || d3 == null || d4 == null)
            {
                Debug.Log("[SELFTEST] stealth: need Dog_0, Dog_2, Dog_3, Dog_4");
                yield break;
            }

            // --- 蹲着摸到背后 4 m：不该被发现；队友也不该开火 ---
            // 先蹲稳再靠近：姿态要等 PlayerMotor 下一次 Update 才生效，同一帧传送过去会被按"走路"的脚步声半径判定
            motor.ExternalCrouch = true;
            yield return null;
            yield return null;
            OnlyDogs("Dog_0", "Dog_3", "Dog_4");
            Vector3 p0 = Ground(80f, -90f);
            d0.DebugPlace(p0, Vector3.forward);                       // 面朝 +z
            d3.DebugPlace(Ground(95f, -94f), Vector3.right);          // 离玩家 15 m，背对玩家
            d4.DebugPlace(Ground(40f, -94f), Vector3.left);           // 离玩家 40 m，背对玩家
            PlacePlayer(Ground(80f, -94f), p0);
            MateActive(true);
            if (mate != null) mate.DebugPlace(Ground(80f, -97f));
            yield return new WaitForSeconds(1f);

            bool crouchBehindUnaware = d0.IsUnaware;
            int mateShotsWhileUnaware = mate != null ? mate.ShotsFired : -1;
            var phaseBeforeShot = GameState.Instance.CurrentPhase;
            bool d3UnawareBefore = d3.IsUnaware;

            // --- 暗杀：对未察觉的狗开一枪，×3 = 60，应当一枪毙命 ---
            var d0HP = d0.GetComponent<Health>();
            weapon.FireAt(Center(d0));
            yield return new WaitForSeconds(0.4f);
            bool oneShotKill = d0HP == null || d0HP.IsDead;

            // --- 枪声：15 m 外背对的狗应当被惊动，40 m 外的不应当 ---
            bool d3AlertedByShot = !d3.IsUnaware;
            bool d4StillUnaware = d4.IsUnaware;
            var phaseAfterShot = GameState.Instance.CurrentPhase;

            Debug.Log($"[SELFTEST] stealth A: crouch4mBehindUnaware={crouchBehindUnaware} mateShots={mateShotsWhileUnaware} " +
                      $"phase {phaseBeforeShot}->{phaseAfterShot} (expect True, 0, Infiltration->Relay)");
            Debug.Log($"[SELFTEST] stealth B: assassinateOneShot={oneShotKill} dog15mAlertedByShot={d3UnawareBefore}->{d3AlertedByShot} " +
                      $"dog40mStillUnaware={d4StillUnaware} (expect True, True->True, True)");

            // --- 处决未察觉的狗：蹲着贴到 1.8 m ---
            MateActive(false);
            OnlyDogs("Dog_4");
            var d4HP = d4.GetComponent<Health>();
            PlacePlayer(Ground(41.8f, -94f), Ground(40f, -94f));
            yield return new WaitForSeconds(0.6f);
            bool closeUnaware = d4.IsUnaware;
            int reserve0 = weapon.Reserve;
            bool executed = melee.DebugExecuteNow();
            yield return null;
            bool d4Dead = d4HP == null || d4HP.IsDead;
            Debug.Log($"[SELFTEST] stealth C: crouch1.8mBehindUnaware={closeUnaware} executed={executed} dead={d4Dead} " +
                      $"reserve {reserve0}->{weapon.Reserve} (expect True, True, True, +{melee.executeAmmoRefund})");

            // --- 站着：15 m 背后看不见；走到 4 m 背后被脚步声发现 ---
            OnlyDogs("Dog_2");
            motor.ExternalCrouch = false;
            Vector3 p2 = Ground(80f, -40f);
            d2.DebugPlace(p2, Vector3.forward);
            PlacePlayer(Ground(80f, -55f), p2);
            yield return new WaitForSeconds(1f);
            bool behind15Unaware = d2.IsUnaware;
            PlacePlayer(Ground(80f, -44f), p2);
            yield return new WaitForSeconds(0.6f);
            bool footstepsHeard = !d2.IsUnaware;
            Debug.Log($"[SELFTEST] stealth D: standing15mBehindUnaware={behind15Unaware} standing4mBehindHeard={footstepsHeard} " +
                      $"(expect True, True)");

            OnlyDogs();
        }

        // ---------- 2. 步枪 / 反馈 / 换弹 / 移动 ----------

        IEnumerator BaseProbe()
        {
            OnlyDogs();
            MateActive(false);
            playerHP.ResetHP();

            var target = GameObject.Find("Target_Dog");
            var th = target != null ? target.GetComponent<Health>() : null;
            if (th == null) { Debug.Log("[SELFTEST] base: no Target_Dog"); yield break; }

            PlacePlayer(Ground(0f, -80f), target.transform.position);
            yield return new WaitForSeconds(0.2f);

            var fb = FindFirstObjectByType<CombatFeedback>();
            int decals0 = fb != null ? fb.DecalCount : 0;
            int mag0 = weapon.MagAmmo;
            float hp0 = th.currentHP;
            for (int i = 0; i < 3; i++)
            {
                weapon.FireAt(Center(th));
                yield return new WaitForSeconds(0.12f);
            }
            int decalsAfterCharacterHits = fb != null ? fb.DecalCount - decals0 : -1;

            // 朝玩家前方 6 m 的地面开一枪：弹孔只该贴在场景几何体上
            weapon.FireAt(player.transform.position + player.transform.forward * 6f - Vector3.up * 0.1f);
            yield return new WaitForSeconds(0.12f);
            int decalsAfterGroundHit = fb != null ? fb.DecalCount - decals0 : -1;

            Debug.Log($"[SELFTEST] rifle: target {hp0}->{th.currentHP} dead={th.IsDead} mag {mag0}->{weapon.MagAmmo} " +
                      $"decals after 3 body hits +{decalsAfterCharacterHits}, after 1 ground hit +{decalsAfterGroundHit} " +
                      $"(expect 60->0, mag -4, decals +0 then +1)");

            for (int guard = 0; weapon.MagAmmo > 0 && guard < 60; guard++)
            {
                weapon.FireAt(target.transform.position + Vector3.up * 3f);
                yield return new WaitForSeconds(60f / weapon.roundsPerMinute + 0.02f);
            }
            int reserve0 = weapon.Reserve;
            weapon.StartReload();
            yield return new WaitForSeconds(weapon.reloadTime + 0.3f);
            Debug.Log($"[SELFTEST] reload: mag={weapon.MagAmmo} reserve {reserve0}->{weapon.Reserve} (expect mag=30, reserve -30)");

            Vector3 start = player.transform.position;
            motor.UseExternalMove = true;
            motor.ExternalMove = Vector3.forward;
            yield return new WaitForSeconds(1f);
            motor.UseExternalMove = false;
            motor.ExternalMove = Vector3.zero;
            Debug.Log($"[SELFTEST] move: {Vector3.Distance(start, player.transform.position):F2} m in 1 s (expect ~{motor.walkSpeed})");
        }

        // ---------- 3. 狗：视觉发现 → 绕侧 → 扑咬 → 弹反 → 处决 ----------

        IEnumerator DogProbe()
        {
            var dog = Dog("Dog_1");
            if (dog == null) { Debug.Log("[SELFTEST] dogs: no Dog_1"); yield break; }

            MateActive(false);       // 否则狗还没扑到就被队友打死
            OnlyDogs("Dog_1");
            playerHP.ResetHP();

            // 狗在玩家正前方 13 m、面朝玩家：超出脚步声半径，只能靠视觉发现
            Vector3 pp = Ground(100f, -60f);
            Vector3 dp = Ground(100f, -47f);
            PlacePlayer(pp, dp);
            dog.DebugPlace(dp, pp - dp);
            bool unawareAtStart = dog.IsUnaware;

            var seen = new List<string>();
            bool parrySeen = false;
            int pounces = 0;
            float hp0 = playerHP.currentHP;
            var last = dog.State;

            for (int i = 0; i < 300 && dog != null; i++)   // 最多约 6 s
            {
                var s = dog.State;
                if (!seen.Contains(s.ToString())) seen.Add(s.ToString());
                if (s == DogAI.DogState.Pounce && last != DogAI.DogState.Pounce) pounces++;
                if (dog.IsParryWindow) parrySeen = true;
                last = s;
                yield return new WaitForSeconds(0.02f);
            }

            Debug.Log($"[SELFTEST] dogs: unawareAtStart={unawareAtStart} states=[{string.Join(",", seen)}] parryWindow={parrySeen} " +
                      $"pounces={pounces} playerHP {hp0}->{playerHP.currentHP} " +
                      $"(expect Alert/Chase/Flank/Windup/Pounce seen, HP loss = 20 per pounce that lands)");

            if (dog != null) yield return ParryProbe(dog);
            OnlyDogs();
        }

        /// <summary>等到弹反窗口出现的那一帧出猛击，验证"打翻 → 可处决 → 处决返弹"整条链。</summary>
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
            if (!caught || dog == null)
            {
                Debug.Log("[SELFTEST] parry: window not caught within 8 s");
                yield break;
            }

            Vector3 to = dog.transform.position - player.transform.position;
            to.y = 0f;
            float distAtWindow = to.magnitude;
            player.transform.rotation = Quaternion.LookRotation(to);
            Physics.SyncTransforms();

            int reserve0 = weapon.Reserve;
            float dogHP0 = dogHP.currentHP;

            // 先在原地出手：这是真实游玩时的距离，测"够不够得着"
            int reachHits = melee.DebugSlamNow();
            if (reachHits == 0)
            {
                Vector3 near = dog.transform.position - to.normalized * 1.8f;
                PlacePlayer(Ground(near.x, near.z), dog.transform.position);
                melee.DebugSlamNow();
            }

            bool knocked = dog.State == DogAI.DogState.Stunned && dog.CanBeExecuted;
            int reserve1 = weapon.Reserve;
            float dogHP1 = dogHP.currentHP;

            Vector3 close = dog.transform.position - to.normalized * 1.2f;
            PlacePlayer(Ground(close.x, close.z), dog.transform.position);
            bool executed = melee.DebugExecuteNow();
            yield return null;
            bool dead = dogHP == null || dogHP.IsDead;

            Debug.Log($"[SELFTEST] parry: distAtWindow={distAtWindow:F2} m reachFromThere={(reachHits > 0)} " +
                      $"perfectSlams={melee.PerfectSlams} knockedDown={knocked} dogHP {dogHP0}->{dogHP1} " +
                      $"reserve {reserve0}->{reserve1} (expect +{melee.perfectSlamAmmo}) | " +
                      $"executed={executed} dogDead={dead} reserve ->{weapon.Reserve} (expect +{melee.executeAmmoRefund})");
        }

        // ---------- 4. relay ----------

        /// <summary>B 应先锁定；A 读一半松手应衰减；切完 A 后 flag=alert 且 B 解锁。</summary>
        IEnumerator RelayProbe()
        {
            var relays = FindObjectsByType<RelayObjective>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var a = relays.FirstOrDefault(r => r.relayId == "A");
            var b = relays.FirstOrDefault(r => r.relayId == "B");
            var gs = GameState.Instance;
            if (a == null || b == null || gs == null)
            {
                Debug.Log($"[SELFTEST] relay: a={(a != null)} b={(b != null)} gs={(gs != null)}");
                yield break;
            }

            b.DebugHold(1f);
            bool bLocked = b.Progress <= 0f && !b.IsCut;

            a.DebugHold(2.5f);
            float mid = a.Progress;
            a.DebugRelease(2f);
            float afterDecay = a.Progress;

            a.DebugHold(5f);
            yield return new WaitForSeconds(0.1f);

            bool aCut = a.IsCut;
            b.DebugHold(1f);
            bool bWorks = b.Progress > 0f;

            Debug.Log($"[SELFTEST] relay: bLockedBeforeA={bLocked} A progress {mid:F2}->{afterDecay:F2} (decay -0.20) " +
                      $"aCut={aCut} alert={gs.Alert} relaysCut={gs.RelaysCut} bUnlocked={bWorks}");
        }

        // ---------- 5. 队友 ----------

        /// <summary>先清场测跟随，再放一只已察觉的狗测交战与伤害输出。</summary>
        IEnumerator SquadProbe()
        {
            if (mate == null) { Debug.Log("[SELFTEST] squad: no mate"); yield break; }

            OnlyDogs();
            MateActive(true);
            playerHP.ResetHP();

            Vector3 pp = Ground(0f, -70f);
            PlacePlayer(pp, pp + Vector3.forward);
            mate.DebugPlace(Ground(0f, -86f));        // 16 m 外，应当跟上来
            yield return new WaitForSeconds(3.5f);
            var followState = mate.State;
            float followDist = Vector3.Distance(mate.transform.position, player.transform.position);

            var dog = Dog("Dog_2");
            float dogHP0 = -1f, dogHP1 = -1f;
            bool combatSeen = false;
            bool dogAwareAtStart = false;
            int shots0 = mate.ShotsFired;
            float mateHP0 = mate.GetComponent<Health>().currentHP;
            if (dog != null)
            {
                OnlyDogs("Dog_2");
                Vector3 dp = Ground(0f, -58f);
                dog.DebugPlace(dp, pp - dp);
                var dh = dog.GetComponent<Health>();
                dh.ResetHP();
                dogHP0 = dh.currentHP;
                dogAwareAtStart = !dog.IsUnaware;

                // 狗死后队友会回到 Follow，所以要在过程中采样，不能只看最后一刻
                for (int i = 0; i < 40; i++)
                {
                    if (mate.State == SquadMate.MateState.Combat) combatSeen = true;
                    if (dh != null) dogHP1 = dh.currentHP;
                    yield return new WaitForSeconds(0.1f);
                }
            }

            Debug.Log($"[SELFTEST] squad: followState={followState} dist={followDist:F1} (expect Follow, <=8) " +
                      $"dogAwareAtStart={dogAwareAtStart} combatSeen={combatSeen} shots +{mate.ShotsFired - shots0} lastHit={mate.LastHitName} " +
                      $"dogHP {dogHP0}->{dogHP1} (expect drop) mateHP {mateHP0}->{mate.GetComponent<Health>().currentHP}");
            OnlyDogs();
        }
        // ---------- 6. 爆炸油桶 ----------

        /// <summary>克隆一只全新的（未察觉的）狗，原地不动。前面的探针已经把场景里的狗用得差不多了。</summary>
        DogAI SpawnFreshDog(Vector3 groundPos, Vector3 forward)
        {
            var template = dogs.Values.FirstOrDefault(d => d != null);
            if (template == null) return null;
            var go = Instantiate(template.gameObject, groundPos + Vector3.up * 0.5f, Quaternion.identity);
            go.name = "Dog_clone";
            go.SetActive(true);
            var dog = go.GetComponent<DogAI>();
            dog.DebugPlace(groundPos, forward);
            return dog;
        }

        IEnumerator BarrelProbe()
        {
            var template = FindFirstObjectByType<ExplosiveBarrel>();
            if (template == null) { Debug.Log("[SELFTEST] barrel: no ExplosiveBarrel in scene"); yield break; }

            OnlyDogs();
            MateActive(false);
            playerHP.ResetHP();
            motor.ExternalCrouch = true;   // 蹲着靠近，保证爆炸前两只狗都没察觉
            yield return null;
            yield return null;

            // --- A：不开枪直接引爆，单独验证爆炸本身 ---
            // b1、b2 相距 3 m（应连锁）；近狗离 b1 2 m（应炸死）；远狗离 b1 12 m（炸不到，但应被爆炸声惊动）；
            // 玩家离 b1 3.5 m、离 b2 4.6 m（只吃 b1 的 20）
            Vector3 c1 = new Vector3(-80f, 0.6f, -90f);
            var b1 = Instantiate(template.gameObject, c1, Quaternion.identity);
            var b2 = Instantiate(template.gameObject, c1 + Vector3.right * 3f, Quaternion.identity);
            var near = SpawnFreshDog(Ground(-80f, -88f), Vector3.forward);
            var far = SpawnFreshDog(Ground(-80f, -78f), Vector3.forward);
            PlacePlayer(Ground(-80f, -93.5f), c1);
            yield return new WaitForSeconds(0.6f);

            if (near == null || far == null) { Debug.Log("[SELFTEST] barrel: no dog left to clone"); yield break; }
            bool bothUnaware = near.IsUnaware && far.IsUnaware;
            var nearHP = near.GetComponent<Health>();
            var farHP = far.GetComponent<Health>();
            int count0 = ExplosiveBarrel.ExplosionCount;
            float hp0 = playerHP.currentHP;

            b1.GetComponent<Health>().TakeDamage(999f, c1, Vector3.up, gameObject);
            yield return new WaitForSeconds(0.8f);

            Debug.Log($"[SELFTEST] barrel A: dogsUnawareBefore={bothUnaware} explosions +{ExplosiveBarrel.ExplosionCount - count0} " +
                      $"b1Gone={(b1 == null)} b2Gone={(b2 == null)} nearDogDead={(nearHP == null || nearHP.IsDead)} " +
                      $"farDogHP={(farHP != null ? farHP.currentHP : -1f)} farDogAlerted={(far != null && !far.IsUnaware)} " +
                      $"playerHP {hp0}->{playerHP.currentHP} (expect True, +2, True, True, True, 60, True, 100->80)");
            if (far != null) Destroy(far.gameObject);

            // --- B：用步枪打油桶，一发引爆；玩家在 10 m 外不受伤 ---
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
            Debug.Log($"[SELFTEST] barrel B: shots={mag1 - weapon.MagAmmo} explosions +{ExplosiveBarrel.ExplosionCount - count1} " +
                      $"b3Gone={(b3 == null)} playerHP {hp1}->{playerHP.currentHP} (expect 1, +1, True, unchanged)");
        }
    }
}
