using System.Collections.Generic;
using UnityEngine;
using FPSGan.Gameplay;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// 战斗反馈：准星 + 击中标记 + 曳光 + 弹孔 + 受击闪白。
    /// 自动挂载，自己找场景里的 Weapon 并订阅事件；不依赖 UGUI / Canvas。
    /// </summary>
    public class CombatFeedback : MonoBehaviour
    {
        [Header("手感参数")]
        public float hitMarkerTime = 0.15f;
        public float tracerLife = 0.05f;
        public int maxDecals = 40;
        public float decalLife = 12f;
        public Color tracerColor = new Color(1f, 0.85f, 0.45f);

        Weapon weapon;
        float hitMarkerUntil;
        bool lastHitKill;

        struct TracerShot
        {
            public LineRenderer line;
            public float endTime;
        }

        readonly List<TracerShot> tracers = new List<TracerShot>();
        int tracerCursor;

        readonly List<GameObject> decals = new List<GameObject>();
        Material decalMat;
        Material tracerMat;

        public int DecalCount
        {
            get
            {
                int n = 0;
                foreach (var d in decals) if (d != null) n++;
                return n;
            }
        }
        public int ActiveTracers => tracers.Count;

        static Texture2D pixel;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Ensure()
        {
            if (FindFirstObjectByType<CombatFeedback>() == null)
                new GameObject("[CombatFeedback]").AddComponent<CombatFeedback>();
        }

        void Start()
        {
            if (pixel == null)
            {
                pixel = new Texture2D(1, 1);
                pixel.SetPixel(0, 0, Color.white);
                pixel.Apply();
            }

            tracerMat = new Material(Shader.Find("HDRP/Unlit")) { hideFlags = HideFlags.DontSave };
            if (tracerMat.HasProperty("_UnlitColor")) tracerMat.SetColor("_UnlitColor", tracerColor); // _UnlitColorMap 是贴图，不能当颜色写

            decalMat = new Material(Shader.Find("HDRP/Lit")) { hideFlags = HideFlags.DontSave };
            if (decalMat.HasProperty("_BaseColor")) decalMat.SetColor("_BaseColor", new Color(0.02f, 0.02f, 0.02f));
            if (decalMat.HasProperty("_Smoothness")) decalMat.SetFloat("_Smoothness", 0f);

            BindWeapon();
        }

        void OnDestroy()
        {
            UnbindWeapon();
        }

        void Update()
        {
            // 武器可能比本组件晚出现（重建场景 / 复活）
            if (weapon == null) BindWeapon();

            for (int i = tracers.Count - 1; i >= 0; i--)
            {
                if (Time.time >= tracers[i].endTime)
                {
                    tracers[i].line.enabled = false;
                    tracers.RemoveAt(i);
                    tracerInUse = Mathf.Max(0, tracerInUse - 1);
                }
            }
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

        readonly List<LineRenderer> tracerPool = new List<LineRenderer>();
        int tracerInUse;

        void OnTracer(Vector3 from, Vector3 to)
        {
            var line = GetTracerLine();
            line.SetPosition(0, from);
            line.SetPosition(1, to);
            line.enabled = true;
            tracers.Add(new TracerShot { line = line, endTime = Time.time + tracerLife });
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
            lr.startWidth = 0.015f;
            lr.endWidth = 0.005f;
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
            while (decals.Count > maxDecals) RemoveDecal(0);
            Destroy(go, decalLife);
        }

        void RemoveDecal(int i)
        {
            if (decals[i] != null) Destroy(decals[i]);
            decals.RemoveAt(i);
        }

        void OnHit(IDamageable target, float damage)
        {
            hitMarkerUntil = Time.time + hitMarkerTime;
            lastHitKill = target.IsDead;
            FlashTarget(target as Component);
        }

        readonly Dictionary<Renderer, float> flashRenderers = new Dictionary<Renderer, float>();

        void FlashTarget(Component target)
        {
            if (target == null) return;
            var r = target.GetComponentInChildren<Renderer>();
            if (r == null) return;
            flashRenderers[r] = Time.time + 0.06f;
        }

        void LateUpdate()
        {
            if (flashRenderers.Count == 0) return;
            var mpb = new MaterialPropertyBlock();
            var expired = ListPool;
            expired.Clear();
            foreach (var kv in flashRenderers)
            {
                if (kv.Key == null) { expired.Add(kv.Key); continue; }
                float remaining = kv.Value - Time.time;
                kv.Key.GetPropertyBlock(mpb);
                var c = remaining > 0f ? new Color(3f, 3f, 3f) : Color.black;
                mpb.SetColor("_EmissiveColor", c);
                kv.Key.SetPropertyBlock(mpb);
                if (remaining <= 0f) expired.Add(kv.Key);
            }
            foreach (var r in expired) flashRenderers.Remove(r);
        }

        static readonly List<Renderer> ListPool = new List<Renderer>();

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            var prev = GUI.color;

            float cx = Screen.width * 0.5f, cy = Screen.height * 0.5f;
            float len = 8f, thick = 2f, gap = 5f;

            GUI.color = new Color(1f, 1f, 1f, 0.85f);
            GUI.DrawTexture(new Rect(cx - gap - len, cy - thick * 0.5f, len, thick), pixel);
            GUI.DrawTexture(new Rect(cx + gap, cy - thick * 0.5f, len, thick), pixel);
            GUI.DrawTexture(new Rect(cx - thick * 0.5f, cy - gap - len, thick, len), pixel);
            GUI.DrawTexture(new Rect(cx - thick * 0.5f, cy + gap, thick, len), pixel);

            if (Time.time < hitMarkerUntil)
            {
                GUI.color = lastHitKill ? new Color(1f, 0.35f, 0.3f) : Color.white;
                DrawDiagonal(cx, cy, 10f, 2f);
                DrawDiagonal(cx, cy, 10f, 2f, flip: true);
            }

            GUI.color = prev;
        }

        void DrawDiagonal(float cx, float cy, float size, float thick, bool flip = false)
        {
            var saved = GUI.matrix;
            GUIUtility.RotateAroundPivot(flip ? -45f : 45f, new Vector2(cx, cy));
            GUI.DrawTexture(new Rect(cx - size, cy - thick * 0.5f, size * 2f, thick), pixel);
            GUI.matrix = saved;
        }
    }
}
