using System;
using UnityEngine;

namespace FPSGan.Core
{
    /// <summary>
    /// 全局状态：任务阶段 + relay flags。
    /// Director / 队友 / enemy AI 都读这里，不各自存一份。
    /// </summary>
    public class GameState : MonoBehaviour
    {
        public enum Phase
        {
            Infiltration,   // 潜行开场（Director 冻结）
            Relay,          // 切 relay 阶段
            Defense,        // 撤离防守 60 s
            Boarding,       // 登船窗口
            Won,
            Lost,
        }

        public static GameState Instance { get; private set; }

        public Phase CurrentPhase { get; private set; } = Phase.Infiltration;
        public bool Alert { get; private set; }
        public bool Blackout { get; private set; }
        public bool ReinforceCancel { get; private set; }

        public int RelaysCut { get; private set; }
        /// <summary>潜行被打破的时刻（Time.time）；还没被发现时为 -1。</summary>
        public float StealthBrokenTime { get; private set; } = -1f;
        /// <summary>潜行是被什么打破的（"Dog_1 (vision)" / "gunfire" …）。</summary>
        public string StealthBrokenBy { get; private set; } = "";
        public event Action<string> RelayCut;
        public event Action<Phase> PhaseChanged;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        public void SetPhase(Phase phase)
        {
            if (phase == CurrentPhase) return;
            CurrentPhase = phase;
            PhaseChanged?.Invoke(phase);
        }

        /// <summary>有敌人第一次发现小队：潜行开场结束，正式进入战斗（SPEC §4.1 步骤 0）。</summary>
        public void NotifyDetected(string by)
        {
            if (CurrentPhase != Phase.Infiltration) return;
            StealthBrokenTime = Time.time;
            StealthBrokenBy = by;
            Debug.Log($"[STEALTH] broken at {Time.time:F1}s by {by}");
            SetPhase(Phase.Relay);
        }

        /// <summary>切断一个 relay。flag 绑定 relay 本身，不绑顺序（SPEC §4.1）。</summary>
        public bool CutRelay(string relayId)
        {
            if (string.IsNullOrEmpty(relayId)) return false;

            if (CurrentPhase == Phase.Infiltration) SetPhase(Phase.Relay);
            RelaysCut++;
            switch (relayId)
            {
                case "A": Alert = true; break;
                case "B": Blackout = true; break;
                case "C": ReinforceCancel = true; break;
            }

            RelayCut?.Invoke(relayId);
            if (RelaysCut >= 3)
                SetPhase(Phase.Defense);
            return true;
        }

        public void ResetState()
        {
            CurrentPhase = Phase.Infiltration;
            Alert = Blackout = ReinforceCancel = false;
            RelaysCut = 0;
            StealthBrokenTime = -1f;
            StealthBrokenBy = "";
        }
    }
}
