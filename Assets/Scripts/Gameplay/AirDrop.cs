using System.Collections.Generic;
using UnityEngine;
using FPSGan.Core;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// 空投箱（SPEC §5.6，v0.9.2）：从天上落下来，落点上有一根光柱；落地之后玩家走到跟前自动拿走里面的强力武器。
    /// 运行时生成（AirDropService 负责什么时候投、投在哪），没有碰撞体，不挡路也不挡子弹。队友不捡，倒地的玩家也捡不了。
    /// </summary>
    public class AirDrop : MonoBehaviour
    {
        public static readonly List<AirDrop> All = new List<AirDrop>();
        /// <summary>开始下落（光柱亮起）/ 落地 / 被拿走。</summary>
        public static event System.Action<AirDrop> Called;
        public static event System.Action<AirDrop> Landed;
        public static event System.Action<AirDrop> Taken;
        public static int LandedTotal { get; private set; }
        public static int TakenTotal { get; private set; }

        /// <summary>箱子里的那把枪。</summary>
        public PowerWeapon Payload { get; private set; }
        public string Title => Payload != null ? Payload.title : "";
        /// <summary>落点（地面）。</summary>
        public Vector3 GroundPoint { get; private set; }
        public bool HasLanded { get; private set; }
        public bool Used { get; private set; }
        /// <summary>还有几秒落地。</summary>
        public float FallRemaining => HasLanded ? 0f : Mathf.Max(0f, landAt - Time.time);

        const float DropHeight = 35f;
        static readonly int EmissiveId = Shader.PropertyToID("_EmissiveColor");
        static Material crateMat, beamMat;

        float fallSeconds, landAt, pickupRadius;
        Transform crate;
        Transform player;
        Health playerHealth;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            All.Clear();
            Called = null;
            Landed = null;
            Taken = null;
            LandedTotal = 0;
            TakenTotal = 0;
        }

        public static AirDrop Spawn(Vector3 groundPoint, PowerWeapon weapon, float fallSeconds, float pickupRadius)
        {
            if (crateMat == null)
            {
                var lit = Shader.Find("HDRP/Lit");
                crateMat = new Material(lit) { hideFlags = HideFlags.DontSave };
                crateMat.SetColor("_BaseColor", new Color(0.1f, 0.3f, 0.34f));
                if (crateMat.HasProperty(EmissiveId)) crateMat.SetColor(EmissiveId, new Color(0.2f, 0.9f, 1f) * 3f);
                beamMat = new Material(lit) { hideFlags = HideFlags.DontSave };
                beamMat.SetColor("_BaseColor", new Color(0.05f, 0.2f, 0.25f));
                if (beamMat.HasProperty(EmissiveId)) beamMat.SetColor(EmissiveId, new Color(0.3f, 0.9f, 1f) * 2.5f);
            }

            var root = new GameObject("AirDrop");
            root.transform.position = groundPoint;

            // 光柱：从箱子开始下落就亮着，告诉人去哪等；拿走之后一起消失
            var beam = Primitive(PrimitiveType.Cylinder, "Beam", root.transform, beamMat);
            beam.localPosition = Vector3.up * 16f;
            beam.localScale = new Vector3(0.11f, 15f, 0.11f); // 细一点、暗一点：是路标，不是灯

            var box = Primitive(PrimitiveType.Cube, "Crate", root.transform, crateMat);
            box.localPosition = Vector3.up * DropHeight;
            box.localScale = new Vector3(1.1f, 0.8f, 0.8f);

            var drop = root.AddComponent<AirDrop>();
            drop.Payload = weapon;
            drop.GroundPoint = groundPoint;
            drop.fallSeconds = Mathf.Max(0.1f, fallSeconds);
            drop.landAt = Time.time + drop.fallSeconds;
            drop.pickupRadius = pickupRadius;
            drop.crate = box;
            Called?.Invoke(drop);
            return drop;
        }

        static Transform Primitive(PrimitiveType type, string name, Transform parent, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            var col = go.GetComponent<Collider>();
            col.enabled = false; // Destroy 要到帧末才生效，先关掉
            Destroy(col);
            go.transform.SetParent(parent, false);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() => All.Remove(this);

        void Update()
        {
            if (Used) return;

            if (!HasLanded)
            {
                // 先快后慢：最后一段像是被减速伞拉了一把
                float t = 1f - Mathf.Clamp01((landAt - Time.time) / fallSeconds);
                float eased = 1f - (1f - t) * (1f - t);
                crate.localPosition = Vector3.up * Mathf.Lerp(DropHeight, 0.4f, eased);
                if (t < 1f) return;
                HasLanded = true;
                LandedTotal++;
                Landed?.Invoke(this);
            }
            crate.Rotate(0f, 50f * Time.deltaTime, 0f, Space.World);

            if (player == null)
            {
                var go = GameObject.FindGameObjectWithTag("Player");
                if (go == null) return;
                player = go.transform;
                playerHealth = go.GetComponent<Health>();
            }
            if (playerHealth != null && playerHealth.IsOut) return;
            Vector3 d = player.position - GroundPoint;
            d.y = 0f;
            if (d.magnitude > pickupRadius) return;

            var weapon = player.GetComponent<Weapon>();
            if (weapon == null) return;
            weapon.GivePower(Payload);
            Used = true;
            TakenTotal++;
            Debug.Log($"[AIRDROP] taken: {Payload.id} x{Payload.ammo}");
            Taken?.Invoke(this);
            Destroy(gameObject);
        }
    }
}
