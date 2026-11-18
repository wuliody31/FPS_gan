using System.Collections.Generic;
using UnityEngine;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// 飞行中的 EMP 手雷：一个会弹的小球，引信烧完就炸——一次脉冲（狗 / 枪兵瘫痪、无人机坠毁、精英露出散热口）
    /// 加上范围伤害（落点最疼，越靠边越轻）。只影响敌人。
    /// </summary>
    public class EmpGrenade : MonoBehaviour
    {
        static Material bodyMat;

        /// <summary>本局手雷的范围伤害一共打掉了多少血、炸死了几个（bot 日志和自检用）。</summary>
        public static float DamageDealtTotal { get; private set; }
        public static int KillsTotal { get; private set; }

        float fuse, radius, height, damage, damageEdge;
        float age;
        bool done;
        GameObject thrower;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            DamageDealtTotal = 0f;
            KillsTotal = 0;
        }

        public static EmpGrenade Spawn(Vector3 origin, Vector3 velocity, float fuse, float radius, float height,
            float damage, float damageEdge, GameObject thrower)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "EmpGrenade";
            go.transform.position = origin;
            go.transform.localScale = Vector3.one * 0.14f;

            if (bodyMat == null)
            {
                bodyMat = new Material(Shader.Find("HDRP/Lit")) { hideFlags = HideFlags.DontSave };
                bodyMat.SetColor("_BaseColor", new Color(0.1f, 0.2f, 0.35f));
                if (bodyMat.HasProperty("_EmissiveColor")) bodyMat.SetColor("_EmissiveColor", new Color(0.2f, 0.7f, 1f) * 6f);
            }
            go.GetComponent<MeshRenderer>().sharedMaterial = bodyMat;

            // 不和扔的人自己碰撞
            var col = go.GetComponent<Collider>();
            if (thrower != null)
                foreach (var other in thrower.GetComponentsInChildren<Collider>())
                    Physics.IgnoreCollision(col, other);

            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.4f;
            rb.linearDamping = 0.1f;
            rb.angularDamping = 0.5f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.linearVelocity = velocity;

            var g = go.AddComponent<EmpGrenade>();
            g.fuse = fuse;
            g.radius = radius;
            g.height = height;
            g.damage = damage;
            g.damageEdge = damageEdge;
            g.thrower = thrower;
            return g;
        }

        void Update()
        {
            age += Time.deltaTime;
            if (!done && age >= fuse) Detonate();
        }

        void Detonate()
        {
            done = true;
            Vector3 center = transform.position;
            int affected = Blast(center, radius, height, damage, damageEdge, thrower);
            GrenadeThrower.NotifyDetonated(center, radius, affected);
            ExplosionFlash.Spawn(center, radius, new Color(0.25f, 0.7f, 1f) * 6f, 0.4f);
            SquadNoise.ReportLoud(center);
            Destroy(gameObject);
        }

        /// <summary>
        /// 只放一次 EMP 脉冲、不带伤害：水平 radius 内、上下 height 内（一个竖着的圆柱）的所有敌人各吃一次 OnEmp。返回影响到的数量。
        /// 用圆柱而不是球：手雷多半落在地上，球形的话够不着头顶的无人机。
        /// </summary>
        public static int Pulse(Vector3 center, float radius, float height) => Blast(center, radius, height, 0f, 1f, null);

        /// <summary>
        /// 手雷炸开：圆柱里的敌人先吃脉冲，再吃范围伤害——落点处是 damage，半径边缘是 damage × edgeFraction，中间线性过渡（按水平距离算）。
        /// 伤害直接结算，不看护甲和暗杀倍率（和油桶一样）；只伤登记在 EnemyRegistry 里的敌人，小队和油桶不受影响。
        /// 返回吃到脉冲的敌人数量。
        /// </summary>
        public static int Blast(Vector3 center, float radius, float height, float damage, float edgeFraction, GameObject source)
        {
            // 先收集再触发：脉冲可能让敌人当场从登记表里消失（无人机坠毁）
            var inside = new List<(IEnemy enemy, float distance)>();
            foreach (var e in EnemyRegistry.All)
            {
                if (e == null || !e.IsAlive) continue;
                Vector3 d = e.AimPoint - center;
                if (Mathf.Abs(d.y) > height) continue;
                d.y = 0f;
                if (d.magnitude > radius) continue;
                inside.Add((e, d.magnitude));
            }

            // 脉冲在前：瘫痪中的狗 / 枪兵不会被接下来的伤害打出硬直（硬直比瘫痪短，会把瘫痪顶掉）
            int affected = 0;
            foreach (var (enemy, _) in inside)
            {
                if (!(enemy is IEmpTarget t)) continue;
                t.OnEmp(center);
                affected++;
            }

            if (damage <= 0f) return affected;
            foreach (var (enemy, distance) in inside)
            {
                if ((enemy as Object) == null || !enemy.IsAlive) continue; // 刚才的脉冲已经把它解决了（无人机）
                var hp = enemy.Health;
                if (hp == null || hp.IsDead) continue;

                float falloff = Mathf.Lerp(1f, Mathf.Clamp01(edgeFraction), radius > 0f ? Mathf.Clamp01(distance / radius) : 0f);
                float before = hp.currentHP;
                Vector3 at = enemy.AimPoint;
                Vector3 push = at - center;
                hp.TakeDamage(damage * falloff, at, push.sqrMagnitude > 0.0001f ? push.normalized : Vector3.up, source);
                DamageDealtTotal += before - hp.currentHP;
                if (hp.IsDead) KillsTotal++;
            }
            return affected;
        }
    }
}
