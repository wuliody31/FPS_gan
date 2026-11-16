using System.Collections.Generic;
using UnityEngine;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// 迫击炮的落点（SPEC §7.3）：地上一个自发光的预警圈（黑暗里也看得见），fuse 秒后爆炸，只伤圈内的小队成员。
    /// 圈里那块亮斑从圆心长到圈边的时候就是落地的时候。队友和 bot 通过 Threatens 查询自己是不是站在圈里。
    /// </summary>
    public class MortarShell : MonoBehaviour
    {
        /// <summary>还没落地的炮弹。</summary>
        public static readonly List<MortarShell> Active = new List<MortarShell>();
        /// <summary>预警圈出现：(圆心)。</summary>
        public static event System.Action<Vector3> Launched;
        /// <summary>落地：(圆心, 炸到的小队成员数)。</summary>
        public static event System.Action<Vector3, int> Exploded;
        /// <summary>本局累计：落了几发、炸到小队成员几人次（自检与战报用）。</summary>
        public static int FiredCount { get; private set; }
        public static int HitCount { get; private set; }

        public Vector3 Center { get; private set; }
        public float Radius { get; private set; }
        public float Remaining => Mathf.Max(0f, fuse - age);

        static readonly int UnlitColorId = Shader.PropertyToID("_UnlitColor");
        static readonly Color RingColor = new Color(0.9f, 0.08f, 0.04f);
        // _UnlitColor 不是 HDR 属性，写进去的值按伽马解释（亮度约为它的 2.2 次方）：
        // 0.3 时圈面近乎黑红，2 以上整片过曝成亮橙色并盖住 HUD。这两个值之间是"看得出是红色"的范围
        const float RingDim = 0.75f, RingBright = 1.1f;
        static Material mat;

        float damage, fuse, age;
        GameObject source;
        Transform core;
        Renderer ringRenderer;
        MaterialPropertyBlock mpb;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Active.Clear();
            Launched = null;
            Exploded = null;
            FiredCount = 0;
            HitCount = 0;
        }

        public static MortarShell Spawn(Vector3 groundPoint, float radius, float damage, float fuse, GameObject source)
        {
            // 贴到地面上：目标可能站在高一点的地方
            if (Physics.Raycast(groundPoint + Vector3.up * 2f, Vector3.down, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore) &&
                hit.collider.GetComponentInParent<Health>() == null)
                groundPoint = hit.point;

            var go = new GameObject("MortarShell");
            go.transform.position = groundPoint;
            var shell = go.AddComponent<MortarShell>();
            shell.Center = groundPoint;
            shell.Radius = radius;
            shell.damage = damage;
            shell.fuse = Mathf.Max(0.1f, fuse);
            shell.source = source;
            shell.mpb = new MaterialPropertyBlock();

            if (mat == null) mat = new Material(Shader.Find("HDRP/Unlit")) { hideFlags = HideFlags.DontSave };
            // 圈面是一整片 4 m 的盘，站在圈里的人下半个屏幕都是它：亮度要压在"看得出是红色"的范围里（截图 selftest_elite_mortar.png）
            shell.ringRenderer = Disc(go.transform, "Ring", radius, 0.03f, RingColor * RingDim).GetComponent<Renderer>();
            shell.core = Disc(go.transform, "Core", radius, 0.05f, new Color(1.1f, 0.62f, 0.2f));
            shell.core.localScale = new Vector3(0.01f, 0.02f, 0.01f);
            // 一根细光柱：隔着掩体、从远处也看得到落点在哪。它很细，亮一点没关系
            var beam = Disc(go.transform, "Beam", 0.08f, 0f, new Color(1f, 0.15f, 0.05f) * 3f);
            beam.localPosition = Vector3.up * 6f;
            beam.localScale = new Vector3(0.16f, 6f, 0.16f);

            FiredCount++;
            Launched?.Invoke(groundPoint);
            return shell;
        }

        static Transform Disc(Transform parent, string name, float radius, float lift, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            var col = go.GetComponent<Collider>();
            col.enabled = false; // Destroy 要到帧末才生效，先关掉
            Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.up * lift;
            go.transform.localScale = new Vector3(radius * 2f, 0.02f, radius * 2f);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var block = new MaterialPropertyBlock();
            block.SetColor(UnlitColorId, color);
            r.SetPropertyBlock(block);
            return go.transform;
        }

        void OnEnable() { if (!Active.Contains(this)) Active.Add(this); }
        void OnDisable() => Active.Remove(this);

        void Update()
        {
            age += Time.deltaTime;
            float k = Mathf.Clamp01(age / fuse);
            float d = Mathf.Max(0.02f, Radius * 2f * k);
            core.localScale = new Vector3(d, 0.02f, d);

            // 越接近落地闪得越快
            float pulse = 0.5f + 0.5f * Mathf.Sin(age * Mathf.Lerp(10f, 40f, k));
            mpb.SetColor(UnlitColorId, RingColor * Mathf.Lerp(RingDim, RingBright, pulse));
            ringRenderer.SetPropertyBlock(mpb);

            if (age >= fuse) Explode();
        }

        void Explode()
        {
            int victims = 0;
            foreach (var m in SquadRegistry.Members.ToArray()) // 拷贝：被炸死的队友会从名单里退出
            {
                if (m == null || m.IsDead) continue;
                Vector3 to = m.transform.position - Center;
                if (Mathf.Abs(to.y) > 3f) continue;
                to.y = 0f;
                if (to.magnitude > Radius) continue;
                m.TakeDamage(damage, m.transform.position, Vector3.up, source);
                victims++;
            }
            HitCount += victims;
            ExplosionFlash.Spawn(Center + Vector3.up * 0.5f, Radius);
            Exploded?.Invoke(Center, victims);
            Destroy(gameObject);
        }

        /// <summary>p 是不是站在某个还没落地的预警圈里（外加 margin 米的余量）。是的话给出最急的那一发的圆心和半径。</summary>
        public static bool Threatens(Vector3 p, float margin, out Vector3 center, out float radius)
        {
            center = Vector3.zero;
            radius = 0f;
            float soonest = float.MaxValue;
            foreach (var s in Active)
            {
                if (s == null) continue;
                Vector3 to = p - s.Center;
                to.y = 0f;
                if (to.magnitude > s.Radius + margin || s.Remaining >= soonest) continue;
                soonest = s.Remaining;
                center = s.Center;
                radius = s.Radius;
            }
            return soonest < float.MaxValue;
        }
    }
}
