using UnityEngine;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// 敌人的可见弹道（SPEC §7.2：无人机点射，60 m/s，可躲）。
    /// 逐帧扫掠前进：打中小队成员结算伤害，撞到场景就消失，穿过自己人（别的敌人）。只伤小队。
    /// </summary>
    public class EnemyBullet : MonoBehaviour
    {
        const float Radius = 0.1f;
        const float MaxLife = 2.5f;

        static readonly RaycastHit[] Hits = new RaycastHit[16];
        static readonly int UnlitColorId = Shader.PropertyToID("_UnlitColor");
        static Material mat;

        /// <summary>本局累计：发射数、打中小队成员的次数（自检与战报用）。</summary>
        public static int FiredCount { get; private set; }
        public static int HitCount { get; private set; }

        Vector3 velocity;
        float damage;
        float life;
        GameObject source;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            FiredCount = 0;
            HitCount = 0;
        }

        public static EnemyBullet Spawn(Vector3 origin, Vector3 velocity, float damage, GameObject source)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "EnemyBullet";
            var col = go.GetComponent<Collider>();
            col.enabled = false; // Destroy 要到帧末才生效，先关掉
            Destroy(col);
            go.transform.position = origin;
            go.transform.localScale = new Vector3(0.1f, 0.1f, 0.9f); // 拉长成一道光，才看得出方向
            if (velocity.sqrMagnitude > 0.001f) go.transform.rotation = Quaternion.LookRotation(velocity);

            if (mat == null)
            {
                mat = new Material(Shader.Find("HDRP/Unlit")) { hideFlags = HideFlags.DontSave };
                if (mat.HasProperty(UnlitColorId)) mat.SetColor(UnlitColorId, new Color(1f, 0.25f, 0.1f) * 10f);
            }
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var b = go.AddComponent<EnemyBullet>();
            b.velocity = velocity;
            b.damage = damage;
            b.source = source;
            FiredCount++;
            return b;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            life += dt;
            Vector3 step = velocity * dt;
            float dist = step.magnitude;
            if (dist < 0.0001f) return;

            int n = Physics.SphereCastNonAlloc(transform.position, Radius, step / dist, Hits, dist, ~0, QueryTriggerInteraction.Ignore);
            int best = -1;
            Health bestVictim = null;
            for (int i = 0; i < n; i++)
            {
                var hp = Hits[i].collider.GetComponentInParent<Health>();
                bool squad = SquadRegistry.IsMember(hp);
                if (!squad && Hits[i].collider.GetComponentInParent<IEnemy>() != null) continue; // 穿过自己人
                if (best >= 0 && Hits[i].distance >= Hits[best].distance) continue;
                best = i;
                bestVictim = squad ? hp : null;
            }

            if (best >= 0)
            {
                if (bestVictim != null && !bestVictim.IsDead)
                {
                    // 扫掠起点就在碰撞体里时，point 是零向量
                    Vector3 point = Hits[best].distance > 0f ? Hits[best].point : transform.position;
                    bestVictim.TakeDamage(damage, point, -step / dist, source);
                    HitCount++;
                }
                Destroy(gameObject);
                return;
            }

            transform.position += step;
            if (life >= MaxLife) Destroy(gameObject);
        }
    }
}
