using System.Collections.Generic;
using UnityEngine;

namespace FPSGan.Gameplay
{
    /// <summary>投掷物拾取点（SPEC §7.6：C 区入口固定 1 个）：走过去自动把 EMP 手雷和瞬移信标都补到上限，只能拿一次。</summary>
    public class EmpPickup : MonoBehaviour
    {
        public float radius = 1.8f;
        public int amount = 2;

        public static readonly List<EmpPickup> All = new List<EmpPickup>();
        public static event System.Action<EmpPickup> Taken;

        public bool Used { get; private set; }

        Transform player;
        GrenadeThrower thrower;
        BlinkThrower blink;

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
                blink = go.GetComponent<BlinkThrower>();
            }
            if (thrower == null) return;
            bool empFull = thrower.Count >= thrower.Max;
            bool blinkFull = blink == null || blink.Count >= blink.Max;
            if (empFull && blinkFull) return; // 两样都是满的就留着，回头再来拿

            Vector3 d = player.position - transform.position;
            d.y = 0f;
            if (d.magnitude > radius) return;

            int got = thrower.Add(amount);
            int gotBlink = blink != null ? blink.Add(amount) : 0;
            Used = true;
            Debug.Log($"[PICKUP] {name}: EMP +{got}, blink +{gotBlink}");
            Taken?.Invoke(this);
            foreach (var r in GetComponentsInChildren<Renderer>()) r.enabled = false;
        }
    }
}
