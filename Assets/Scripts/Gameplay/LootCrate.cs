using System.Collections.Generic;
using UnityEngine;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// 击杀精英掉的战利品箱（SPEC §4.1）：走过去自动拿走——EMP、瞬移信标、弹药补满、治疗针。
    /// 原设计是"多一次空投三选一"，三选一要等 M2b 的空投系统；现在先三样都给。
    /// 运行时生成，没有碰撞体，不挡路也不挡子弹。
    /// </summary>
    public class LootCrate : MonoBehaviour
    {
        public float radius = 1.8f;
        public int emp = 2;
        public int blinks = 1;
        public int stims = 1;

        public static readonly List<LootCrate> All = new List<LootCrate>();
        public static event System.Action<LootCrate> Taken;

        public bool Used { get; private set; }

        static readonly int EmissiveId = Shader.PropertyToID("_EmissiveColor");
        static Material mat;
        Transform player;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            All.Clear();
            Taken = null;
        }

        public static LootCrate Spawn(Vector3 groundPos, int emp, int blinks, int stims)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "LootCrate";
            var col = go.GetComponent<Collider>();
            col.enabled = false; // Destroy 要到帧末才生效，先关掉
            Destroy(col);
            go.transform.position = groundPos + Vector3.up * 0.35f;
            go.transform.localScale = new Vector3(0.9f, 0.6f, 0.6f);

            if (mat == null)
            {
                mat = new Material(Shader.Find("HDRP/Lit")) { hideFlags = HideFlags.DontSave };
                mat.SetColor("_BaseColor", new Color(0.55f, 0.42f, 0.1f));
                if (mat.HasProperty(EmissiveId)) mat.SetColor(EmissiveId, new Color(1f, 0.75f, 0.15f) * 8f);
            }
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;

            var crate = go.AddComponent<LootCrate>();
            crate.emp = emp;
            crate.blinks = blinks;
            crate.stims = stims;
            return crate;
        }

        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() => All.Remove(this);

        void Update()
        {
            if (Used) return;
            transform.Rotate(0f, 60f * Time.deltaTime, 0f, Space.World);

            if (player == null)
            {
                var go = GameObject.FindGameObjectWithTag("Player");
                if (go == null) return;
                player = go.transform;
            }
            Vector3 d = player.position - transform.position;
            d.y = 0f;
            if (d.magnitude > radius) return;

            var thrower = player.GetComponent<GrenadeThrower>();
            var weapon = player.GetComponent<Weapon>();
            var stim = player.GetComponent<StimPack>();
            int gotEmp = thrower != null ? thrower.Add(emp) : 0;
            var blink = player.GetComponent<BlinkThrower>();
            int gotBlink = blink != null ? blink.Add(blinks) : 0;
            int gotAmmo = weapon != null ? weapon.RefillAll() : 0;
            int gotStims = stim != null ? stim.Add(stims) : 0;

            Used = true;
            Debug.Log($"[LOOT] elite crate: EMP +{gotEmp}, blink +{gotBlink}, ammo +{gotAmmo}, stims +{gotStims}");
            Taken?.Invoke(this);
            Destroy(gameObject);
        }
    }
}
