using System.Collections.Generic;
using UnityEngine;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// 世界空间里的战斗反馈：曳光、枪口火光、弹孔、受击闪白；并记录"刚刚命中"供 HUD 画击中标记。
    /// 由 RuntimeServices 在每次场景加载时创建，自己找场景里的 Weapon 并订阅事件。
    /// </summary>
    public class CombatFeedback : MonoBehaviour
    {
        [Header("手感参数")]
        public float hitMarkerTime = 0.15f;
        public float tracerLife = 0.05f;
        public float muzzleFlashLife = 0.04f;
        public int maxDecals = 40;
        public float decalLife = 12f;
        public Color tracerColor = new Color(1f, 0.85f, 0.45f);

        /// <summary>击中标记的强度 1 → 0。</summary>
        public float HitMarker01 => Mathf.Clamp01((hitMarkerUntil - Time.time) / hitMarkerTime);
        public bool LastHitKill { get; private set; }
        public int ActiveTracers => tracers.Count;
        public int DecalCount
        {
            get
            {
                int n = 0;
                foreach (var d in decals) if (d != null) n++;
                return n;
            }
        }

        struct TracerShot
        {
            public LineRenderer line;
            public float endTime;
        }

        static readonly int EmissiveId = Shader.PropertyToID("_EmissiveColor");

        Weapon weapon;
        float hitMarkerUntil;

        readonly List<TracerShot> tracers = new List<TracerShot>();
        readonly List<LineRenderer> tracerPool = new List<LineRenderer>();
        int tracerInUse;

        readonly List<GameObject> decals = new List<GameObject>();
        readonly Dictionary<Renderer, float> flashRenderers = new Dictionary<Renderer, float>();
        readonly List<Renderer> expired = new List<Renderer>();
        MaterialPropertyBlock mpb;

        Material decalMat;
        Material tracerMat;
        Material flashMat;
        Transform muzzleFlash;
        float muzzleFlashUntil;

        void Start()
        {
            mpb = new MaterialPropertyBlock();

            tracerMat = new Material(Shader.Find("HDRP/Unlit")) { hideFlags = HideFlags.DontSave };
            if (tracerMat.HasProperty("_UnlitColor")) tracerMat.SetColor("_UnlitColor", tracerColor * 4f); // _UnlitColorMap 是贴图，不能当颜色写

            flashMat = new Material(Shader.Find("HDRP/Unlit")) { hideFlags = HideFlags.DontSave };
            if (flashMat.HasProperty("_UnlitColor")) flashMat.SetColor("_UnlitColor", new Color(1f, 0.75f, 0.3f) * 12f);

            decalMat = new Material(Shader.Find("HDRP/Lit")) { hideFlags = HideFlags.DontSave };
            if (decalMat.HasProperty("_BaseColor")) decalMat.SetColor("_BaseColor", new Color(0.02f, 0.02f, 0.02f));
            if (decalMat.HasProperty("_Smoothness")) decalMat.SetFloat("_Smoothness", 0f);

            var flash = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            flash.name = "MuzzleFlash";
            Destroy(flash.GetComponent<Collider>());
            flash.transform.SetParent(transform, false);
            flash.transform.localScale = Vector3.one * 0.12f;
            var fr = flash.GetComponent<MeshRenderer>();
            fr.sharedMaterial = flashMat;
            fr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            flash.SetActive(false);
            muzzleFlash = flash.transform;

            BindWeapon();
        }

        void OnDestroy() => UnbindWeapon();

        void Update()
        {
            // 武器可能比本组件晚出现
            if (weapon == null) BindWeapon();

            for (int i = tracers.Count - 1; i >= 0; i--)
            {
                if (Time.time < tracers[i].endTime) continue;
                tracers[i].line.enabled = false;
                tracers.RemoveAt(i);
                tracerInUse = Mathf.Max(0, tracerInUse - 1);
            }

            if (muzzleFlash.gameObject.activeSelf && Time.time >= muzzleFlashUntil)
                muzzleFlash.gameObject.SetActive(false);
        }

        void BindWeapon()
        {
            var player = GameObject.FindGameObjectWithTag("Player");
            if (player == null) return;
            var w = player.GetComponent<Weapon>();
            if (w == null || w == weapon) return;
            UnbindWeapon();
            weapon = w;
            weapon.Tracer += OnTracer;
            weapon.Hit += OnHit;
            weapon.Impact += OnImpact;
        }

        void UnbindWeapon()
        {
            if (weapon == null) return;
            weapon.Tracer -= OnTracer;
            weapon.Hit -= OnHit;
            weapon.Impact -= OnImpact;
            weapon = null;
        }

        void OnTracer(Vector3 from, Vector3 to)
        {
            var line = GetTracerLine();
            line.SetPosition(0, from);
            line.SetPosition(1, to);
            line.enabled = true;
            tracers.Add(new TracerShot { line = line, endTime = Time.time + tracerLife });

            muzzleFlash.position = from;
            muzzleFlash.localScale = Vector3.one * Random.Range(0.09f, 0.15f);
            muzzleFlash.gameObject.SetActive(true);
            muzzleFlashUntil = Time.time + muzzleFlashLife;
        }

        /// <summary>弹孔只贴在场景几何体上：没打中东西不贴，打在角色身上也不贴（角色会动，贴上去会留在原地）。</summary>
        void OnImpact(Vector3 point, Vector3 normal, bool hitCharacter)
        {
            if (!hitCharacter) SpawnDecal(point, normal);
        }

        LineRenderer GetTracerLine()
        {
            // 简单池：按当前存活曳光数取下一个，不够就新建
            if (tracerInUse < tracerPool.Count) return tracerPool[tracerInUse++];

            var go = new GameObject("Tracer");
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = tracerMat;
            lr.startWidth = 0.02f;
            lr.endWidth = 0.008f;
            lr.useWorldSpace = true;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.positionCount = 2;
            lr.enabled = false;
            tracerPool.Add(lr);
            tracerInUse++;
            return lr;
        }

        void SpawnDecal(Vector3 point, Vector3 normal)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "BulletHole";
            var col = go.GetComponent<Collider>();
            col.enabled = false; // Destroy 要到帧末才生效，先关掉，免得同一帧的射线打到它
            Destroy(col);
            go.transform.SetParent(transform, true);
            go.transform.position = point + normal * 0.01f;
            go.transform.localScale = Vector3.one * 0.07f;
            go.transform.forward = -normal; // Quad 的可见面朝 -Z，所以让 -Z 对着表面外侧
            go.GetComponent<MeshRenderer>().sharedMaterial = decalMat;

            decals.RemoveAll(d => d == null); // 到期自毁的先清掉
            decals.Add(go);
            while (decals.Count > maxDecals)
            {
                if (decals[0] != null) Destroy(decals[0]);
                decals.RemoveAt(0);
            }
            Destroy(go, decalLife);
        }

        void OnHit(IDamageable target, float damage)
        {
            hitMarkerUntil = Time.time + hitMarkerTime;
            LastHitKill = target.IsDead;

            var c = target as Component;
            if (c == null) return;
            var r = c.GetComponent<Renderer>(); // 只闪身体；头部灯是状态提示，不能盖掉
            if (r != null) flashRenderers[r] = Time.time + 0.06f;
        }

        void LateUpdate()
        {
            if (flashRenderers.Count == 0) return;
            expired.Clear();
            foreach (var kv in flashRenderers)
            {
                if (kv.Key == null) { expired.Add(kv.Key); continue; }
                bool on = kv.Value > Time.time;
                kv.Key.GetPropertyBlock(mpb);
                mpb.SetColor(EmissiveId, on ? new Color(6f, 6f, 6f) : Color.black);
                kv.Key.SetPropertyBlock(mpb);
                if (!on) expired.Add(kv.Key);
            }
            foreach (var r in expired) flashRenderers.Remove(r);
        }
    }
}
