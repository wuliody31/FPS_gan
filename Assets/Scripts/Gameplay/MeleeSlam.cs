using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using FPSGan.Core;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// 近战猛击与处决（SPEC §7.5）。数值来自 CombatConfig.player。
    /// 猛击：V，有前摇和冷却。
    /// 完美猛击：命中时目标正处于弹反窗口（狗扑咬前摇的最后一段，头部闪白）→ 打翻 + 返还弹药。
    /// 处决：对"打翻 / 未察觉"的敌人按住 V → 必杀 + 返还弹药（一局有上限）。
    /// 身边有可处决目标时，按 V 只走处决，不出猛击（否则猛击会先把"未察觉"的目标打醒）。
    /// </summary>
    public class MeleeSlam : MonoBehaviour
    {
        [Tooltip("数值来源，由 SceneBuilder 赋值；为空时用代码默认值")]
        public CombatConfig config;

        public float CooldownRemaining { get; private set; }
        public float Cooldown => T.slamCooldown;
        public bool IsWindup { get; private set; }
        /// <summary>处决按住进度 0–1。</summary>
        public float ExecuteProgress { get; private set; }
        /// <summary>身边有没有可处决的目标（HUD 提示用，每 0.1 s 刷新）。</summary>
        public bool HasExecuteTarget { get; private set; }
        public int PerfectSlams { get; private set; }
        public int Executions { get; private set; }
        public int ExecuteAmmoRefund => T.executeAmmoRefund;
        public int PerfectSlamAmmo => T.perfectSlamAmmo;

        public System.Action<int> Slammed;      // 命中的敌人数（0 = 挥空）
        public System.Action PerfectSlammed;
        public System.Action Executed;

        PlayerTuning T => config != null ? config.player : PlayerTuning.Default;

        int ammoRefunded;
        float executeHeld;
        bool executing;
        bool automated;
        float scanTimer;

        void Awake() => automated = DevFlags.Automated;

        void Update()
        {
            if (CooldownRemaining > 0f) CooldownRemaining -= Time.deltaTime;

            scanTimer -= Time.deltaTime;
            if (scanTimer <= 0f)
            {
                scanTimer = 0.1f;
                HasExecuteTarget = FindExecuteTarget() != null;
            }

            var kb = Keyboard.current;
            if (kb == null || automated) return; // 自检 / bot 在跑时不读真实键盘

            if (kb.vKey.wasPressedThisFrame)
            {
                executing = FindExecuteTarget() != null;
                if (!executing && CooldownRemaining <= 0f && !IsWindup)
                    StartCoroutine(DoSlam());
            }

            if (executing && kb.vKey.isPressed)
            {
                var target = FindExecuteTarget();
                if (target == null) CancelExecute();
                else
                {
                    executeHeld += Time.deltaTime;
                    ExecuteProgress = Mathf.Clamp01(executeHeld / Mathf.Max(0.01f, T.executeHoldTime));
                    if (executeHeld >= T.executeHoldTime)
                    {
                        Execute(target);
                        CancelExecute();
                    }
                }
            }
            else CancelExecute();
        }

        void CancelExecute()
        {
            executing = false;
            executeHeld = 0f;
            ExecuteProgress = 0f;
        }

        IEnumerator DoSlam()
        {
            IsWindup = true;
            yield return new WaitForSeconds(T.slamWindup);
            IsWindup = false;
            ResolveSlam();
        }

        /// <summary>结算一次猛击命中。返回命中的敌人数。</summary>
        int ResolveSlam()
        {
            CooldownRemaining = T.slamCooldown;

            Vector3 center = transform.position + Vector3.up * 0.9f + transform.forward * (T.slamRange * 0.5f);
            var hits = Physics.OverlapSphere(center, T.slamRange * 0.6f, ~0, QueryTriggerInteraction.Ignore);
            var seen = new HashSet<Health>();
            int count = 0;

            foreach (var c in hits)
            {
                if (c.transform.IsChildOf(transform)) continue;          // 不打自己
                var hp = c.GetComponentInParent<Health>();
                if (hp == null || hp.IsDead || !seen.Add(hp)) continue;
                if (SquadRegistry.IsMember(hp)) continue;                // 不打队友

                // 先读弹反窗口：伤害结算会改变目标状态，窗口标记随之清掉
                var parry = c.GetComponentInParent<IParryTarget>();
                bool perfect = parry != null && parry.IsParryWindow;

                hp.TakeDamage(T.slamDamage, c.ClosestPoint(transform.position), -transform.forward, gameObject);
                count++;

                if (perfect && !hp.IsDead)
                {
                    parry.OnParried();
                    PerfectSlams++;
                    var weapon = GetComponent<Weapon>();
                    if (weapon != null) weapon.AddReserveAmmo(T.perfectSlamAmmo);
                    PerfectSlammed?.Invoke();
                }
            }

            Slammed?.Invoke(count);
            return count;
        }

        /// <summary>IExecutable 和 Health 是目标身上的两个不同组件，要分别取。</summary>
        Health FindExecuteTarget()
        {
            var hits = Physics.OverlapSphere(transform.position + Vector3.up * 0.9f, T.executeRange, ~0, QueryTriggerInteraction.Ignore);
            Health best = null;
            float bestDist = float.MaxValue;
            foreach (var c in hits)
            {
                if (c.transform.IsChildOf(transform)) continue;
                var ex = c.GetComponentInParent<IExecutable>();
                if (ex == null || !ex.CanBeExecuted) continue;
                var hp = c.GetComponentInParent<Health>();
                if (hp == null || hp.IsDead) continue;
                float dist = Vector3.Distance(transform.position, hp.transform.position);
                if (dist < bestDist) { bestDist = dist; best = hp; }
            }
            return best;
        }

        void Execute(Health target)
        {
            target.TakeDamage(9999f, target.transform.position, Vector3.zero, gameObject);
            Executions++;

            var weapon = GetComponent<Weapon>();
            if (weapon != null && ammoRefunded < T.executeAmmoCap)
            {
                int refund = Mathf.Min(T.executeAmmoRefund, T.executeAmmoCap - ammoRefunded);
                weapon.AddReserveAmmo(refund);
                ammoRefunded += refund;
            }
            Executed?.Invoke();
        }

        /// <summary>bot 用：等同于按一下 V 出猛击（走真实的前摇和冷却）。在冷却或前摇中返回 false。</summary>
        public bool TrySlam()
        {
            if (CooldownRemaining > 0f || IsWindup || !isActiveAndEnabled) return false;
            StartCoroutine(DoSlam());
            return true;
        }

        /// <summary>测试用：跳过前摇立即结算一次猛击。</summary>
        public int DebugSlamNow() => ResolveSlam();

        /// <summary>测试 / bot 用：跳过按住时间，对范围内可处决目标立即处决。</summary>
        public bool DebugExecuteNow()
        {
            var target = FindExecuteTarget();
            if (target == null) return false;
            Execute(target);
            return true;
        }
    }

    /// <summary>可被处决的敌人（狗：打翻 / EMP 瘫痪 / 未察觉；无人机不可处决）。</summary>
    public interface IExecutable
    {
        bool CanBeExecuted { get; }
    }
}
