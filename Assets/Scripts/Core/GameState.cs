using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace FPSGan.Core
{
    /// <summary>
    /// 全局状态：任务阶段 + relay flags + 失败与重开。
    /// Director / 队友 / 敌人 AI 都读这里，不各自存一份。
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
        public string LoseReason { get; private set; } = "";
        public bool IsOver => CurrentPhase == Phase.Won || CurrentPhase == Phase.Lost;

        public event Action<string> RelayCut;
        public event Action<Phase> PhaseChanged;

        float overAt;

        void Awake()
        {
            // 重开一局时新场景的 GameState 直接接管。不要在这里 Destroy(gameObject)：
            // 这个物体同时挂着 SceneBuilder 和整棵 Generated 子树，销毁它等于把关卡删了
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            // 结束（失败 / 胜利）后按 R 重开；任何时候按 F5 重开（试玩用）。自动化运行时不读真实键盘
            if (DevFlags.Automated) return;
            var kb = Keyboard.current;
            if (kb == null) return;
            bool overRestart = IsOver && kb.rKey.wasPressedThisFrame && Time.time - overAt > 0.5f;
            if (overRestart || kb.f5Key.wasPressedThisFrame) Restart();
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
            if (string.IsNullOrEmpty(relayId) || IsOver) return false;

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

        /// <summary>任务失败（玩家阵亡）。之后按 R 重开。</summary>
        public void Lose(string reason)
        {
            if (IsOver) return;
            LoseReason = reason;
            overAt = Time.time;
            Debug.Log($"[MISSION] LOST: {reason}");
            SetPhase(Phase.Lost);
        }

        /// <summary>登船成功（SPEC §4.2）。之后按 R 重开。</summary>
        public void Win()
        {
            if (IsOver) return;
            overAt = Time.time;
            Debug.Log("[MISSION] WON");
            SetPhase(Phase.Won);
        }

        /// <summary>测试用：把已经结束（胜 / 负）的一局重新拨回某个阶段，好在同一局里接着测别的。</summary>
        public void DebugReopen(Phase phase)
        {
            LoseReason = "";
            SetPhase(phase);
        }

        /// <summary>重新加载当前场景，从头再来。</summary>
        public void Restart()
        {
            Debug.Log("[MISSION] restart");
            var scene = SceneManager.GetActiveScene();
#if UNITY_EDITOR
            // 编辑器里按路径加载：场景没进 Build Settings 也能重开
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(
                scene.path, new LoadSceneParameters(LoadSceneMode.Single));
#else
            SceneManager.LoadScene(scene.buildIndex);
#endif
        }

        public void ResetState()
        {
            CurrentPhase = Phase.Infiltration;
            Alert = Blackout = ReinforceCancel = false;
            RelaysCut = 0;
            StealthBrokenTime = -1f;
            StealthBrokenBy = "";
            LoseReason = "";
        }
    }
}
