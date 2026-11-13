using System.Collections;
using System.Linq;
using UnityEngine;
using FPSGan.Gameplay;

namespace FPSGan.Dev
{
    /// <summary>
    /// 进入 Play Mode 后自动跑一遍核心战斗自检，结果写到 Console（搜 [SELFTEST]）。
    /// 只在菜单 FPSGan/Dev/Enable Self Test 打开时生效，平时不打扰。
    /// </summary>
    public class DevSelfTest : MonoBehaviour
    {
        const string PrefKey = "FPSGan.DevSelfTest";

#if UNITY_EDITOR
        [UnityEditor.MenuItem("FPSGan/Dev/Enable Self Test")]
        static void Toggle()
        {
            UnityEditor.EditorPrefs.SetBool(PrefKey, !UnityEditor.EditorPrefs.GetBool(PrefKey, true));
            Debug.Log("[SELFTEST] enabled = " + UnityEditor.EditorPrefs.GetBool(PrefKey, true));
        }
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Ensure()
        {
#if UNITY_EDITOR
            if (!UnityEditor.EditorPrefs.GetBool(PrefKey, true)) return;
#endif
            if (FindFirstObjectByType<DevSelfTest>() == null)
                new GameObject("[DevSelfTest]").AddComponent<DevSelfTest>();
        }

        IEnumerator Start()
        {
            yield return new WaitForSeconds(1.5f);

            // 基础测试期间整只狗禁用（只 disable DogAI 的话 NavMeshAgent 还会继续走，把玩家顶住）
            var dogs = FindObjectsByType<FPSGan.AI.DogAI>(FindObjectsSortMode.None);
            foreach (var d in dogs) d.gameObject.SetActive(false);

            var player = GameObject.FindGameObjectWithTag("Player");
            if (player == null) { Debug.Log("[SELFTEST] FAIL no player"); yield break; }

            var weapon = player.GetComponent<Weapon>();
            var health = player.GetComponent<Health>();
            var motor = player.GetComponent<PlayerMotor>();
            var melee = player.GetComponent<MeleeSlam>();

            Debug.Log($"[SELFTEST] player hp={health.currentHP}/{health.maxHP} mag={weapon.MagAmmo} reserve={weapon.Reserve} " +
                      $"motor={(motor != null)} melee={(melee != null)}");

            var target = GameObject.Find("Target_Dog");
            var th = target != null ? target.GetComponent<Health>() : null;
            if (th == null) { Debug.Log("[SELFTEST] FAIL no target"); yield break; }

            // 瞄准靶心，连开 3 枪：60 HP / 20 伤害，应恰好击杀
            float hp0 = th.currentHP;
            for (int i = 0; i < 3; i++)
            {
                weapon.FireAt(target.transform.position + Vector3.up * 0.4f);
                yield return new WaitForSeconds(0.12f);
            }

            Debug.Log($"[SELFTEST] rifle: target {hp0}->{th.currentHP} dead={th.IsDead} mag={weapon.MagAmmo} " +
                      $"(expect 60->0, 3 shots @ {weapon.damage}dmg)");

            var fb = FindFirstObjectByType<CombatFeedback>();
            Debug.Log($"[SELFTEST] feedback: comp={(fb != null)} decals={(fb != null ? fb.DecalCount : -1)} " +
                      $"activeTracers={(fb != null ? fb.ActiveTracers : -1)} (expect 3 decals)");

            // 换弹：先把弹匣打空（每发之间等够射速间隔），再按 R
            for (int guard = 0; weapon.MagAmmo > 0 && guard < 60; guard++)
            {
                weapon.FireAt(target.transform.position + Vector3.up * 0.4f);
                yield return new WaitForSeconds(60f / weapon.roundsPerMinute + 0.02f);
            }
            Debug.Log($"[SELFTEST] mag drained: mag={weapon.MagAmmo} (expect 0)");
            int before = weapon.Reserve;
            weapon.StartReload();
            yield return new WaitForSeconds(weapon.reloadTime + 0.3f);
            Debug.Log($"[SELFTEST] reload: mag={weapon.MagAmmo} reserve {before}->{weapon.Reserve} (expect mag=30, reserve -30)");

            // 移动：模拟 1 秒前进，应走出约 walkSpeed 米
            var startPos = player.transform.position;
            motor.UseExternalMove = true;
            motor.ExternalMove = player.transform.forward;
            yield return new WaitForSeconds(1f);
            motor.UseExternalMove = false;
            float moved = Vector3.Distance(startPos, player.transform.position);
            Debug.Log($"[SELFTEST] move: {moved:F2} m in 1 s (expect ~{motor.walkSpeed})");

            yield return DogProbe(player);

            yield return RelayProbe();

            yield return SquadProbe(player);

            Debug.Log("[SELFTEST] DONE");
        }

        /// <summary>队友探针：先清场测 Follow，再单独放一只狗测 Combat 与伤害输出。</summary>
        IEnumerator SquadProbe(GameObject player)
        {
            var mate = FindFirstObjectByType<FPSGan.Squad.SquadMate>();
            if (mate == null) { Debug.Log("[SELFTEST] squad: no mate"); yield break; }

            var allDogs = FindObjectsByType<FPSGan.AI.DogAI>(FindObjectsInactive.Include, FindObjectsSortMode.None);

            // 1) 清场后测跟随
            foreach (var d in allDogs) d.gameObject.SetActive(false);
            var p = player.transform;
            p.position = new Vector3(0f, 0.1f, -70f);
            yield return new WaitForSeconds(3.5f);
            var followState = mate.State;
            float followDist = Vector3.Distance(mate.transform.position, p.position);

            // 2) 放一只狗在玩家前方 12 m，测交战与伤害
            var dog = allDogs.FirstOrDefault(d => d.gameObject.name == "Dog_1");
            float dogHP0 = -1f, dogHP1 = -1f;
            bool combatSeen = false;
            float mateHP0 = mate.GetComponent<Health>().currentHP;
            if (dog != null)
            {
                var dpos = p.position + p.forward * 12f;
                if (UnityEngine.AI.NavMesh.SamplePosition(dpos, out var navHit, 5f, UnityEngine.AI.NavMesh.AllAreas))
                    dpos = navHit.position;
                dog.transform.position = dpos;
                dog.gameObject.SetActive(true);
                var dh = dog.GetComponent<Health>();
                dh.ResetHP();
                dogHP0 = dh.currentHP;

                // 狗死后队友会回到 Follow，所以要在过程中采样，不能只看最后一刻
                for (int i = 0; i < 40; i++)
                {
                    if (mate.State == FPSGan.Squad.SquadMate.MateState.Combat) combatSeen = true;
                    if (dh != null) dogHP1 = dh.currentHP;
                    yield return new WaitForSeconds(0.1f);
                }
            }

            Debug.Log($"[SELFTEST] squad: followState={followState} (expect Follow) dist={followDist:F1} (expect <=8) " +
                      $"combatSeen={combatSeen} (expect True) shots={mate.ShotsFired} lastHit={mate.LastHitName} " +
                      $"dogHP {dogHP0}->{dogHP1} (expect drop) mateHP {mateHP0}->{mate.GetComponent<Health>().currentHP}");
        }

        /// <summary>relay 探针：B 应先锁定；A 读一半松手应衰减；切完 A 后 flag=alert 且 B 解锁。</summary>
        IEnumerator RelayProbe()
        {
            var relays = FindObjectsByType<FPSGan.Objectives.RelayObjective>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            var a = relays.FirstOrDefault(r => r.relayId == "A");
            var b = relays.FirstOrDefault(r => r.relayId == "B");
            var gs = FPSGan.Core.GameState.Instance;

            if (a == null || b == null || gs == null)
            {
                Debug.Log($"[SELFTEST] relay: a={(a != null)} b={(b != null)} gs={(gs != null)}");
                yield break;
            }

            // B 在 A 切断前应锁定
            b.DebugHold(1f);
            bool bLocked = b.Progress <= 0f && !b.IsCut;

            // A 读一半松手 → 2 s 衰减 20%
            a.DebugHold(2.5f);
            float mid = a.Progress;
            a.DebugRelease(2f);
            float afterDecay = a.Progress;

            // 读完 A
            a.DebugHold(5f);
            yield return new WaitForSeconds(0.1f);

            bool aCut = a.IsCut;
            b.DebugHold(1f);
            bool bWorks = b.Progress > 0f;

            Debug.Log($"[SELFTEST] relay: bLockedBeforeA={bLocked} A progress {mid:F2}->{afterDecay:F2} (decay -0.20) " +
                      $"aCut={aCut} alert={gs.Alert} relaysCut={gs.RelaysCut} bUnlocked={bWorks}");
        }

        /// <summary>狗行为探针：靠近 → 观察状态链 → 记录扑咬伤害与弹反窗口。</summary>
        IEnumerator DogProbe(GameObject player)
        {
            var dog = FindObjectsByType<FPSGan.AI.DogAI>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(d => d.gameObject.name == "Dog_0");
            if (dog == null) { Debug.Log("[SELFTEST] dogs: none in scene"); yield break; }

            var ai = dog.GetComponent<FPSGan.AI.DogAI>();
            var php = player.GetComponent<Health>();
            if (ai == null) { Debug.Log("[SELFTEST] dogs: no DogAI"); yield break; }

            // 隔离队友：否则狗还没扑到就被队友打死，扑咬和弹反都测不到
            var mate = FindFirstObjectByType<FPSGan.Squad.SquadMate>(FindObjectsInactive.Include);
            if (mate != null) mate.gameObject.SetActive(false);

            // 恢复玩家血量，只放一只狗出来（避免 4 只围殴让数据不可读）
            php.ResetHP();
            foreach (var d in FindObjectsByType<FPSGan.AI.DogAI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                d.gameObject.SetActive(d.gameObject.name == "Dog_0");

            // 玩家挪到狗面前 10 m，朝向狗
            var dpos = dog.transform.position;
            player.transform.position = new Vector3(dpos.x, 0.1f, dpos.z - 10f);
            player.GetComponent<PlayerMotor>().SetYaw(0f);

            // 1) 扑咬：观察 4 s 的状态链与伤害
            var seen = new System.Collections.Generic.HashSet<string>();
            bool parrySeen = false;
            float hp0 = php.currentHP;

            for (int i = 0; i < 40; i++)
            {
                if (ai != null)
                {
                    seen.Add(ai.State.ToString());
                    if (ai.IsParryWindow) parrySeen = true;
                }
                yield return new WaitForSeconds(0.1f);
                if (ai == null) break;
            }

            Debug.Log($"[SELFTEST] dogs: states=[{string.Join(",", seen)}] parryWindow={parrySeen} " +
                      $"playerHP {hp0}->{php.currentHP} (expect 20 per pounce)");

            // 2) 弹反 → 打翻 → 处决
            if (ai != null) yield return ParryProbe(player, ai);

            if (mate != null) mate.gameObject.SetActive(true);
        }

        /// <summary>等到弹反窗口出现的那一帧出猛击，验证"打翻 → 可处决 → 处决返弹"整条链。</summary>
        IEnumerator ParryProbe(GameObject player, FPSGan.AI.DogAI ai)
        {
            var melee = player.GetComponent<MeleeSlam>();
            var weapon = player.GetComponent<Weapon>();
            var php = player.GetComponent<Health>();
            var dogHP = ai.GetComponent<Health>();
            php.ResetHP();

            bool caught = false;
            float deadline = Time.time + 8f;
            while (Time.time < deadline && ai != null)
            {
                if (ai.IsParryWindow) { caught = true; break; }
                yield return null;
            }
            if (!caught || ai == null)
            {
                Debug.Log("[SELFTEST] parry: window not caught within 8 s");
                yield break;
            }

            Vector3 to = ai.transform.position - player.transform.position;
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
                // 够不着就贴到 1.8 m 再出手，继续验证后面的链条
                player.transform.position = ai.transform.position - to.normalized * 1.8f;
                player.transform.position = new Vector3(player.transform.position.x, 0.1f, player.transform.position.z);
                Physics.SyncTransforms();
                melee.DebugSlamNow();
            }

            bool knocked = ai.State == FPSGan.AI.DogAI.DogState.Stunned && ai.CanBeExecuted;
            int reserve1 = weapon.Reserve;
            float dogHP1 = dogHP.currentHP;

            // 贴到 1.2 m 处决
            player.transform.position = ai.transform.position - to.normalized * 1.2f;
            player.transform.position = new Vector3(player.transform.position.x, 0.1f, player.transform.position.z);
            Physics.SyncTransforms();
            bool executed = melee.DebugExecuteNow();
            int reserve2 = weapon.Reserve;
            bool dead = dogHP == null || dogHP.IsDead;

            Debug.Log($"[SELFTEST] parry: distAtWindow={distAtWindow:F2} m reachFromThere={(reachHits > 0)} " +
                      $"perfectSlams={melee.PerfectSlams} knockedDown={knocked} dogHP {dogHP0}->{dogHP1} " +
                      $"reserve {reserve0}->{reserve1} (expect +{melee.perfectSlamAmmo}) | " +
                      $"executed={executed} dogDead={dead} reserve ->{reserve2} (expect +{melee.executeAmmoRefund})");
        }
    }
}
