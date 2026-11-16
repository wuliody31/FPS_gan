using System.Collections.Generic;
using UnityEngine;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// 爆炸油桶（SPEC §8）：半径 4 m，对敌人 60 伤害，对小队成员 20 伤害。
    /// 任何伤害把它的血打空就会引爆；爆炸会引爆范围内的其他油桶（连锁），爆炸声会惊动周围的敌人。
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class ExplosiveBarrel : MonoBehaviour
    {
        [Header("数值（SPEC §8）")]
        public float radius = 4f;
        public float enemyDamage = 60f;
        public float squadDamage = 20f;
        [Tooltip("被引爆到真正爆炸的延迟；连锁时让油桶一个接一个炸，而不是同一帧全炸")]
        public float fuse = 0.12f;

        /// <summary>本局累计爆炸次数（战报与自检用）。</summary>
        public static int ExplosionCount { get; private set; }
        /// <summary>(爆炸中心)。音效与镜头震动用。</summary>
        public static event System.Action<Vector3> Detonated;
        public bool Exploded { get; private set; }

        Health health;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnLoad()
        {
            ExplosionCount = 0;
            Detonated = null;
        }

        void Awake()
        {
            health = GetComponent<Health>();
            health.Died += Ignite;
        }

        void Ignite()
        {
            if (!Exploded) Invoke(nameof(Explode), fuse);
        }

        void Explode()
        {
            if (Exploded) return;
            Exploded = true;
            ExplosionCount++;

            Vector3 center = transform.position;
            SquadNoise.ReportLoud(center);

            var seen = new HashSet<Health> { health };
            foreach (var col in Physics.OverlapSphere(center, radius, ~0, QueryTriggerInteraction.Ignore))
            {
                var hp = col.GetComponentInParent<Health>();
                if (hp == null || hp.IsDead || !seen.Add(hp)) continue;

                float dmg = SquadRegistry.IsMember(hp) ? squadDamage : enemyDamage;
                Vector3 push = hp.transform.position - center;
                hp.TakeDamage(dmg, col.bounds.ClosestPoint(center), push.normalized, gameObject);
            }

            ExplosionFlash.Spawn(center, radius);
            Detonated?.Invoke(center);
            Destroy(gameObject);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.5f, 0f);
            Gizmos.DrawWireSphere(transform.position, radius);
        }
    }

    /// <summary>爆炸 / 脉冲的占位视觉：一个迅速膨胀后消失的发光球。正式特效留到 M3。</summary>
    public class ExplosionFlash : MonoBehaviour
    {
        static readonly Color Fire = new Color(8f, 3.2f, 0.6f);
        static readonly int UnlitColorId = Shader.PropertyToID("_UnlitColor");
        static Material mat;

        float age, life, maxScale;

        public static void Spawn(Vector3 center, float radius) => Spawn(center, radius, Fire, 0.3f);

        public static void Spawn(Vector3 center, float radius, Color color, float life)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "ExplosionFlash";
            var col = go.GetComponent<Collider>();
            col.enabled = false;
            Destroy(col);
            go.transform.position = center;
            go.transform.localScale = Vector3.one * 0.5f;

            if (mat == null) mat = new Material(Shader.Find("HDRP/Unlit")) { hideFlags = HideFlags.DontSave };
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var mpb = new MaterialPropertyBlock();
            mpb.SetColor(UnlitColorId, color);
            renderer.SetPropertyBlock(mpb);

            var flash = go.AddComponent<ExplosionFlash>();
            flash.maxScale = radius * 1.2f;
            flash.life = Mathf.Max(0.05f, life);
        }

        void Update()
        {
            age += Time.deltaTime;
            float k = Mathf.Clamp01(age / life);
            transform.localScale = Vector3.one * Mathf.Lerp(0.5f, maxScale, Mathf.Sqrt(k));
            if (age >= life) Destroy(gameObject);
        }
    }
}
