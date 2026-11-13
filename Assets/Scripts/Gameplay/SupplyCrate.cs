using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using FPSGan.Core;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// 补给箱（SPEC §5.6）：靠近后按 E，弹药补满 + 1 支治疗针（不超过上限）。每个箱子只能用一次，先到先得。
    /// 位置来自 LevelConfig.supplyPoints。
    /// </summary>
    public class SupplyCrate : MonoBehaviour
    {
        public float interactRadius = 2.2f;

        public static readonly List<SupplyCrate> All = new List<SupplyCrate>();
        public static event System.Action<SupplyCrate> Opened;

        public bool Used { get; private set; }
        public bool PlayerInRange { get; private set; }

        Transform player;
        bool automated;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            All.Clear();
            Opened = null;
        }

        void Awake() => automated = DevFlags.Automated;
        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() => All.Remove(this);

        void Update()
        {
            if (Used) return;
            if (player == null)
            {
                var go = GameObject.FindGameObjectWithTag("Player");
                if (go == null) return;
                player = go.transform;
            }

            Vector3 d = player.position - transform.position;
            d.y = 0f;
            PlayerInRange = d.magnitude <= interactRadius;

            var kb = automated ? null : Keyboard.current;
            if (PlayerInRange && kb != null && kb.eKey.wasPressedThisFrame) TryOpen();
        }

        /// <summary>打开补给箱。玩家不在范围内或已用过时返回 false。</summary>
        public bool TryOpen()
        {
            if (Used || player == null) return false;
            Vector3 d = player.position - transform.position;
            d.y = 0f;
            if (d.magnitude > interactRadius) return false;

            Used = true;
            PlayerInRange = false;

            int ammo = 0, stims = 0;
            var weapon = player.GetComponent<Weapon>();
            if (weapon != null) ammo = weapon.RefillAll();
            var stim = player.GetComponent<StimPack>();
            if (stim != null) stims = stim.Add(1);

            Debug.Log($"[SUPPLY] {name} opened: ammo +{ammo}, stims +{stims}");

            // 占位表现：盖子灯熄灭
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                var mpb = new MaterialPropertyBlock();
                r.GetPropertyBlock(mpb);
                mpb.SetColor("_EmissiveColor", Color.black);
                mpb.SetColor("_BaseColor", new Color(0.22f, 0.24f, 0.22f));
                r.SetPropertyBlock(mpb);
            }

            Opened?.Invoke(this);
            return true;
        }
    }
}
