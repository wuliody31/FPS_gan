using UnityEngine;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// 飞行中的瞬移信标：一个发紫光的小球。落到朝上的面上（地面、箱顶、敌人背上）就算落地；撞到墙不算，顺着墙掉下去。
    /// 飞满 maxFlight 秒还没落地，就按它正下方的地面算。落地后把落点交给 BlinkThrower，由它决定传不传。
    /// 只在运行时 AddComponent，不存进场景。
    /// </summary>
    public class BlinkBeacon : MonoBehaviour
    {
        static Material bodyMat;

        BlinkThrower owner;
        Collider body;
        float maxFlight;
        float age;
        bool done;

        public static BlinkBeacon Spawn(Vector3 origin, Vector3 velocity, float maxFlight, BlinkThrower owner)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "BlinkBeacon";
            go.transform.position = origin;
            go.transform.localScale = Vector3.one * 0.14f;

            if (bodyMat == null)
            {
                bodyMat = new Material(Shader.Find("HDRP/Lit")) { hideFlags = HideFlags.DontSave };
                bodyMat.SetColor("_BaseColor", new Color(0.22f, 0.1f, 0.35f));
                if (bodyMat.HasProperty("_EmissiveColor")) bodyMat.SetColor("_EmissiveColor", new Color(0.7f, 0.4f, 1f) * 6f);
            }
            go.GetComponent<MeshRenderer>().sharedMaterial = bodyMat;

            // 不和扔的人自己碰撞
            var col = go.GetComponent<Collider>();
            if (owner != null)
                foreach (var other in owner.GetComponentsInChildren<Collider>())
                    Physics.IgnoreCollision(col, other);

            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.4f;
            rb.linearDamping = 0f; // 不要空气阻力：TryThrowAt 的抛物线是按纯重力解的，有阻力会落在目标前面（17 m 短 1 m）
            rb.angularDamping = 0.5f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.linearVelocity = velocity;

            var b = go.AddComponent<BlinkBeacon>();
            b.owner = owner;
            b.body = col;
            b.maxFlight = Mathf.Max(0.2f, maxFlight);
            return b;
        }

        void Update()
        {
            if (done) return;
            age += Time.deltaTime;
            // 掉出地图（y 很低）也按超时处理
            if (age >= maxFlight || transform.position.y < -5f) Land(GroundBelow());
        }

        void OnCollisionEnter(Collision collision)
        {
            if (done) return;
            for (int i = 0; i < collision.contactCount; i++)
            {
                var contact = collision.GetContact(i);
                if (contact.normal.y <= 0.5f) continue; // 墙面：不算落地
                Land(contact.point);
                return;
            }
        }

        /// <summary>正下方的地面；下面什么都没有就用当前位置（多半找不到落脚点，信标会被返还）。</summary>
        Vector3 GroundBelow()
        {
            Vector3 p = transform.position;
            // 射线从自己的球心出发：起点在碰撞体里面的那个碰撞体不会被打到
            return Physics.Raycast(p, Vector3.down, out var hit, 60f, ~0, QueryTriggerInteraction.Ignore) ? hit.point : p;
        }

        void Land(Vector3 point)
        {
            done = true;
            if (body != null) body.enabled = false; // 别让自己挡住"落点能不能站人"的检查
            if (owner != null) owner.OnBeaconLanded(point);
            Destroy(gameObject);
        }
    }
}
