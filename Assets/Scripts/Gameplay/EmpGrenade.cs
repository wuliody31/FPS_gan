using System.Collections.Generic;
using UnityEngine;

namespace FPSGan.Gameplay
{
    /// <summary>飞行中的 EMP 手雷：一个会弹的小球，引信烧完就放出脉冲。</summary>
    public class EmpGrenade : MonoBehaviour
    {
        static Material bodyMat;

        float fuse, radius, height;
        float age;
        bool done;

        public static EmpGrenade Spawn(Vector3 origin, Vector3 velocity, float fuse, float radius, float height, GameObject thrower)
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
            int affected = Pulse(center, radius, height);
            GrenadeThrower.NotifyDetonated(center, radius, affected);
            ExplosionFlash.Spawn(center, radius, new Color(0.25f, 0.7f, 1f) * 6f, 0.4f);
            SquadNoise.ReportLoud(center);
            Destroy(gameObject);
        }

        /// <summary>
        /// 放出一次 EMP 脉冲：水平 radius 内、上下 height 内（一个竖着的圆柱）的所有敌人各吃一次 OnEmp。返回影响到的数量。
        /// 用圆柱而不是球：手雷多半落在地上，球形的话够不着头顶的无人机。
        /// </summary>
        public static int Pulse(Vector3 center, float radius, float height)
        {
            // 先收集再触发：OnEmp 可能让敌人从登记表里消失（无人机坠毁）
            var targets = new List<IEmpTarget>();
            foreach (var e in EnemyRegistry.All)
            {
                if (e == null || !e.IsAlive) continue;
                Vector3 d = e.AimPoint - center;
                if (Mathf.Abs(d.y) > height) continue;
                d.y = 0f;
                if (d.magnitude > radius) continue;
                if (e is IEmpTarget t) targets.Add(t);
            }
            foreach (var t in targets) t.OnEmp(center);
            return targets.Count;
        }
    }
}
