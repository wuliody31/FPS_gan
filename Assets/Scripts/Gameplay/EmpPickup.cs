using System.Collections.Generic;
using UnityEngine;

namespace FPSGan.Gameplay
{
    /// <summary>EMP 拾取点（SPEC §7.6：C 区入口固定 1 个）：走过去自动把 EMP 补到上限，只能拿一次。</summary>
    public class EmpPickup : MonoBehaviour
    {
        public float radius = 1.8f;
        public int amount = 2;

        public static readonly List<EmpPickup> All = new List<EmpPickup>();
        public static event System.Action<EmpPickup> Taken;

        public bool Used { get; private set; }

        Transform player;
        GrenadeThrower thrower;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            All.Clear();
            Taken = null;
        }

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
                thrower = go.GetComponent<GrenadeThrower>();
            }
            if (thrower == null || thrower.Count >= thrower.Max) return; // 满了就留着，回头再来拿

            Vector3 d = player.position - transform.position;
            d.y = 0f;
            if (d.magnitude > radius) return;

            int got = thrower.Add(amount);
            Used = true;
            Debug.Log($"[PICKUP] {name}: EMP +{got}");
            Taken?.Invoke(this);
            foreach (var r in GetComponentsInChildren<Renderer>()) r.enabled = false;
        }
    }
}
