using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// 近战猛击（SPEC §7.5）：V，射程 2.2 m，前摇 0.15 s，伤害 25，冷却 2 s。
    /// 完美猛击：命中时目标正处于弹反窗口（狗扑咬前摇的后 0.2 s）→ 打翻 1.5 s + 返还 10 发弹药。
    /// 处决：对"打翻 / 瘫痪 / 未察觉"的敌人按住 V 0.5 s → 必杀 + 返还 15 发弹药（本局上限 60）。
    /// 身边有可处决目标时，按 V 只走处决，不出猛击（否则猛击会先把"未察觉"的目标打醒）。
    /// </summary>
    public class MeleeSlam : MonoBehaviour
    {
        [Header("数值（SPEC §7.5）")]
        public float range = 2.2f;
        public float windup = 0.15f;
        public float damage = 25f;
        public float cooldown = 2f;
        [Tooltip("完美猛击返还的弹药。SPEC 写的是掉落弹药包，这里先简化成直接入备弹")]
        public int perfectSlamAmmo = 10;

        [Header("处决")]
        public float executeHoldTime = 0.5f;
        public float executeRange = 1.6f;
        public int executeAmmoRefund = 15;
        public int executeAmmoCap = 60;

        public float CooldownRemaining { get; private set; }
        public bool IsWindup { get; private set; }
        public float ExecuteProgress { get; private set; }
        public int PerfectSlams { get; private set; }
        public int Executions { get; private set; }

        public System.Action<Collider> SlamHit;

        int ammoRefunded;
        bool executing;
        bool automated;

        void Awake() => automated = Core.DevFlags.Automated;

        void Update()
        {
            if (CooldownRemaining > 0f) CooldownRemaining -= Time.deltaTime;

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
                if (target == null) { executing = false; ExecuteProgress = 0f; }
                else
                {
                    ExecuteProgress += Time.deltaTime;
                    if (ExecuteProgress >= executeHoldTime)
                    {
                        Execute(target);
                        executing = false;
                    }
                }
            }
            else
            {
                executing = false;
                ExecuteProgress = 0f;
            }
        }

        IEnumerator DoSlam()
        {
            IsWindup = true;
            yield return new WaitForSeconds(windup);
            IsWindup = false;
            ResolveSlam();
        }

        /// <summary>结算一次猛击命中。返回命中的敌人数。</summary>
        int ResolveSlam()
        {
            CooldownRemaining = cooldown;

            Vector3 center = transform.position + Vector3.up * 0.9f + transform.forward * (range * 0.5f);
            var hits = Physics.OverlapSphere(center, range * 0.6f);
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

                hp.TakeDamage(damage, c.ClosestPoint(transform.position), -transform.forward, gameObject);
                count++;

                if (perfect && !hp.IsDead)
                {
                    parry.OnParried();
                    PerfectSlams++;
                    var weapon = GetComponent<Weapon>();
                    if (weapon != null) weapon.AddReserveAmmo(perfectSlamAmmo);
                }

                SlamHit?.Invoke(c);
            }
            return count;
        }

        /// <summary>IExecutable 和 Health 是目标身上的两个不同组件，要分别取。</summary>
        Health FindExecuteTarget()
        {
            var hits = Physics.OverlapSphere(transform.position + Vector3.up * 0.9f, executeRange);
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
            ExecuteProgress = 0f;
            target.TakeDamage(9999f, target.transform.position, Vector3.zero, gameObject);
            Executions++;

            var weapon = GetComponent<Weapon>();
            if (weapon != null && ammoRefunded < executeAmmoCap)
            {
                int refund = Mathf.Min(executeAmmoRefund, executeAmmoCap - ammoRefunded);
                weapon.AddReserveAmmo(refund);
                ammoRefunded += refund;
            }
        }

        /// <summary>测试 / bot 用：跳过前摇立即结算一次猛击。</summary>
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
