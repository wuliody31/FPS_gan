using System.Collections.Generic;
using UnityEngine;
using FPSGan.AI;
using FPSGan.Core;
using FPSGan.Squad;

namespace FPSGan.Gameplay
{
    /// <summary>
    /// 世界空间里的战斗反馈：曳光、枪口闪光（闪光片 + 一盏很短的灯）、命中火花、弹孔、受击闪白、镜头震动；
    /// 并记录"刚刚命中"供 HUD 画击中标记。数值在 CombatConfig.feel（全是表现，不改任何战斗数值）。
    /// 由 RuntimeServices 在每次场景加载时创建，自己找场景里的玩家并订阅事件。
    ///
    /// 镜头震动只做两件事：绕视线滚转、上下左右挪一点位置。准星指的方向不变，所以震得再厉害子弹也不会偏。
    /// 震动量 0–1，各种事件往上加，随时间掉；画面上的幅度是它的平方（小事件很轻，大事件很重）。
    /// </summary>
    public class CombatFeedback : MonoBehaviour
    {
        [Header("手感参数")]
        public float hitMarkerTime = 0.15f;
        public float tracerLife = 0.05f;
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

        /// <summary>当前的震动量 0–1。</summary>
        public float Trauma { get; private set; }
        /// <summary>这一帧镜头滚转了多少度、挪了多少（相机的局部坐标）。</summary>
        public float ShakeRollDeg { get; private set; }
        public Vector3 ShakeOffset { get; private set; }
        public bool MuzzleFlashOn => muzzleFlash != null && muzzleFlash.gameObject.activeSelf;
        public bool MuzzleLightOn => muzzleLight != null && muzzleLight.enabled;
        public int SparksAlive
        {
            get
            {
                int n = 0;
                foreach (var s in sparks) if (s.until > Time.time) n++;
                return n;
            }
        }

        struct TracerShot
        {
            public LineRenderer line;
            public float endTime;
        }

        struct Spark
        {
            public Transform t;
            public Vector3 velocity;
            public float until;
        }

        static readonly int EmissiveId = Shader.PropertyToID("_EmissiveColor");

        FeelTuning F => weapon != null && weapon.config != null ? weapon.config.feel : FeelTuning.Default;

        Weapon weapon;
        Health playerHealth;
        MeleeSlam melee;
        Transform camT;
        Vector3 camBasePos;
        Quaternion camBaseRot = Quaternion.identity;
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
        Material sparkMat;
        Material sparkHotMat;
        Transform muzzleFlash;
        Light muzzleLight;
        float muzzleFlashUntil;
        Transform mateFlash;
        float mateFlashUntil;
        Spark[] sparks = new Spark[0];
        int nextSpark;

        void Start()
        {
            mpb = new MaterialPropertyBlock();

            tracerMat = Unlit(tracerColor * 4f); // _UnlitColorMap 是贴图，不能当颜色写
            flashMat = Unlit(new Color(1f, 0.75f, 0.3f) * 12f);
            sparkMat = Unlit(new Color(1f, 0.6f, 0.2f) * 6f);
            sparkHotMat = Unlit(new Color(1f, 0.95f, 0.8f) * 8f);

            decalMat = new Material(Shader.Find("HDRP/Lit")) { hideFlags = HideFlags.DontSave };
            if (decalMat.HasProperty("_BaseColor")) decalMat.SetColor("_BaseColor", new Color(0.02f, 0.02f, 0.02f));
            if (decalMat.HasProperty("_Smoothness")) decalMat.SetFloat("_Smoothness", 0f);

            // 枪口闪光：一颗核 + 一道顺着枪口方向的长焰 + 两道交叉的短焰（局部 z = 开火方向）
            var flashRoot = new GameObject("MuzzleFlash").transform;
            flashRoot.SetParent(transform, false);
            Blob(flashRoot, flashMat, new Vector3(0f, 0f, 0.1f), new Vector3(0.42f, 0.42f, 0.5f));
            Blob(flashRoot, flashMat, new Vector3(0f, 0f, 0.45f), new Vector3(0.2f, 0.2f, 1.1f));
            Blob(flashRoot, flashMat, new Vector3(0f, 0f, 0.12f), new Vector3(1f, 0.14f, 0.2f));
            Blob(flashRoot, flashMat, new Vector3(0f, 0f, 0.12f), new Vector3(0.14f, 1f, 0.2f));
            flashRoot.gameObject.SetActive(false);
            muzzleFlash = flashRoot;

            // 开枪那一下照亮周围的灯。核显：不投影
            var lightGo = new GameObject("MuzzleLight");
            lightGo.transform.SetParent(transform, false);
            muzzleLight = HdLight.Add(lightGo, LightType.Point, FeelTuning.Default.muzzleLightIntensity, new Color(1f, 0.78f, 0.45f), FeelTuning.Default.muzzleLightRange);
            muzzleLight.enabled = false;

            // 队友的枪口：只有一颗小的闪光，不带灯（实时灯的预算留给玩家）
            mateFlash = Blob(transform, flashMat, Vector3.zero, Vector3.one * 0.16f);
            mateFlash.name = "MateMuzzleFlash";
            mateFlash.gameObject.SetActive(false);

            sparks = new Spark[48];
            for (int i = 0; i < sparks.Length; i++)
            {
                var t = Blob(transform, sparkMat, Vector3.zero, Vector3.one * 0.04f);
                t.name = "Spark";
                t.gameObject.SetActive(false);
                sparks[i].t = t;
            }

            BindPlayer();
        }

        static Material Unlit(Color color)
        {
            var m = new Material(Shader.Find("HDRP/Unlit")) { hideFlags = HideFlags.DontSave };
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", color);
            return m;
        }

        static Transform Blob(Transform parent, Material mat, Vector3 localPos, Vector3 localScale)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }

        void OnEnable()
        {
            ExplosiveBarrel.Detonated += OnBlast;
            MortarShell.Exploded += OnMortar;
            GrenadeThrower.Detonated += OnGrenade;
            DroneAI.Crashed += OnBlast;
            EliteAI.Stomped += OnEliteStomp;
            EliteAI.ChargeEnded += OnEliteChargeEnd;
            EnemyRegistry.Killed += OnEnemyKilled;
            SquadMate.Fired += OnMateFired;
        }

        void OnDisable()
        {
            ExplosiveBarrel.Detonated -= OnBlast;
            MortarShell.Exploded -= OnMortar;
            GrenadeThrower.Detonated -= OnGrenade;
            DroneAI.Crashed -= OnBlast;
            EliteAI.Stomped -= OnEliteStomp;
            EliteAI.ChargeEnded -= OnEliteChargeEnd;
            EnemyRegistry.Killed -= OnEnemyKilled;
            SquadMate.Fired -= OnMateFired;
        }

        void OnDestroy() => UnbindPlayer();

        void Update()
        {
            // 玩家可能比本组件晚出现
            if (weapon == null) BindPlayer();

            for (int i = tracers.Count - 1; i >= 0; i--)
            {
                if (Time.time < tracers[i].endTime) continue;
                tracers[i].line.enabled = false;
                tracers.RemoveAt(i);
                tracerInUse = Mathf.Max(0, tracerInUse - 1);
            }

            if (Time.time >= muzzleFlashUntil)
            {
                if (muzzleFlash.gameObject.activeSelf) muzzleFlash.gameObject.SetActive(false);
                if (muzzleLight.enabled) muzzleLight.enabled = false;
            }
            if (mateFlash.gameObject.activeSelf && Time.time >= mateFlashUntil) mateFlash.gameObject.SetActive(false);

            float dt = Time.deltaTime;
            for (int i = 0; i < sparks.Length; i++)
            {
                if (!sparks[i].t.gameObject.activeSelf) continue;
                if (Time.time >= sparks[i].until)
                {
                    sparks[i].t.gameObject.SetActive(false);
                    continue;
                }
                sparks[i].velocity += Vector3.down * (14f * dt);
                sparks[i].t.position += sparks[i].velocity * dt;
            }
        }

        void BindPlayer()
        {
            var player = GameObject.FindGameObjectWithTag("Player");
            if (player == null) return;
            var w = player.GetComponent<Weapon>();
            if (w == null || w == weapon) return;
            UnbindPlayer();
            weapon = w;
            weapon.Tracer += OnTracer;
            weapon.Hit += OnHit;
            weapon.Impact += OnImpact;
            playerHealth = player.GetComponent<Health>();
            if (playerHealth != null) playerHealth.DamagedFrom += OnPlayerHurt;
            melee = player.GetComponent<MeleeSlam>();
            if (melee != null)
            {
                melee.Slammed += OnSlam;
                melee.PerfectSlammed += OnPerfectSlam;
            }
            camT = weapon.cam != null ? weapon.cam.transform : null;
            if (camT != null)
            {
                camBasePos = camT.localPosition;
                camBaseRot = camT.localRotation;
            }
        }

        void UnbindPlayer()
        {
            if (weapon != null)
            {
                weapon.Tracer -= OnTracer;
                weapon.Hit -= OnHit;
                weapon.Impact -= OnImpact;
            }
            if (playerHealth != null) playerHealth.DamagedFrom -= OnPlayerHurt;
            if (melee != null)
            {
                melee.Slammed -= OnSlam;
                melee.PerfectSlammed -= OnPerfectSlam;
            }
            weapon = null;
            playerHealth = null;
            melee = null;
        }

        // ---------- 镜头震动 ----------

        /// <summary>加震动量。cap &lt; 1 时：这一下最多把震动量抬到 cap（已经更高就不动它）。</summary>
        public void AddTrauma(float amount, float cap = 1f)
        {
            if (amount <= 0f || Trauma >= cap) return;
            Trauma = Mathf.Min(cap, Trauma + amount);
        }

        /// <summary>爆炸类的震动：贴脸时 blastShake × scale，随距离线性降到 0。</summary>
        void BlastAt(Vector3 at, float scale = 1f)
        {
            if (camT == null) return;
            float k = 1f - Vector3.Distance(camT.position, at) / Mathf.Max(1f, F.blastShakeRange);
            if (k > 0f) AddTrauma(F.blastShake * scale * k);
        }

        void OnBlast(Vector3 at) => BlastAt(at);
        void OnMortar(Vector3 at, int hits) => BlastAt(at);
        void OnGrenade(Vector3 at, float radius, int affected) => BlastAt(at, 0.8f);
        void OnEliteStomp(EliteAI e) { if (e != null) BlastAt(e.transform.position); }
        void OnEliteChargeEnd(EliteAI e, bool crashed) { if (e != null && crashed) BlastAt(e.transform.position); }
        void OnPlayerHurt(float damage, Vector3 from) => AddTrauma(F.hurtShake + damage * F.hurtShakePerDamage);
        void OnSlam(int hits) { if (hits > 0) AddTrauma(F.slamShake); }
        void OnPerfectSlam() => AddTrauma(F.parryShake);

        void OnEnemyKilled(IEnemy e)
        {
            // 只算"刚被玩家的子弹打中就死了"的：击中标记还亮着、而且那一枪是致命的
            if (LastHitKill && Time.time < hitMarkerUntil) AddTrauma(F.killShake);
        }

        void LateUpdate()
        {
            TickHitFlash();

            Trauma = Mathf.Max(0f, Trauma - F.shakeDecay * Time.deltaTime);
            float a = Trauma * Trauma;
            float t = Time.time * F.shakeFrequency;
            ShakeRollDeg = a * F.shakeRollDeg * (Mathf.PerlinNoise(t, 3.7f) * 2f - 1f);
            ShakeOffset = new Vector3(Mathf.PerlinNoise(t, 11.3f) * 2f - 1f, Mathf.PerlinNoise(t, 27.9f) * 2f - 1f, 0f) * (a * F.shakeOffset);
            if (camT == null) return;
            camT.localPosition = camBasePos + ShakeOffset;
            camT.localRotation = camBaseRot * Quaternion.Euler(0f, 0f, ShakeRollDeg);
        }

        // ---------- 开火 ----------

        void OnTracer(Vector3 from, Vector3 to)
        {
            // 强力武器：曳光更粗、留得更久，闪光更大，震得更厉害（按它的 kick）
            float kick = weapon != null ? Mathf.Max(0.5f, weapon.KickScale) : 1f;
            float width = weapon != null ? weapon.TracerWidth : 0.02f;
            var line = GetTracerLine();
            line.startWidth = width;
            line.endWidth = width * 0.4f;
            line.SetPosition(0, from);
            line.SetPosition(1, to);
            line.enabled = true;
            tracers.Add(new TracerShot { line = line, endTime = Time.time + tracerLife * (width > 0.05f ? 3f : 1f) });

            ShowMuzzleFlash(from, to - from, F.muzzleFlashLife, Mathf.Lerp(1f, 1.7f, Mathf.InverseLerp(1f, 3f, kick)));
            AddTrauma(F.fireShake * kick, Mathf.Min(0.9f, F.fireShakeCap * Mathf.Max(1f, kick)));
        }

        void ShowMuzzleFlash(Vector3 from, Vector3 dir, float life, float scale = 1f)
        {
            if (dir.sqrMagnitude < 0.0001f) dir = Vector3.forward;
            dir.Normalize();
            muzzleFlash.position = from;
            muzzleFlash.rotation = Quaternion.LookRotation(dir) * Quaternion.Euler(0f, 0f, Random.Range(0f, 90f));
            muzzleFlash.localScale = Vector3.one * (F.muzzleFlashSize * scale * Random.Range(0.75f, 1.25f));
            muzzleFlash.gameObject.SetActive(true);
            muzzleFlashUntil = Time.time + life;

            if (F.muzzleLightIntensity > 0f)
            {
                // 灯放在枪口前面一点：照亮前方的地面和墙，不是把枪自己照成一片白
                muzzleLight.transform.position = from + dir * 0.6f;
                muzzleLight.intensity = F.muzzleLightIntensity;
                muzzleLight.range = F.muzzleLightRange;
                muzzleLight.enabled = true;
            }
        }

        /// <summary>测试用：把枪口闪光和灯在 from 处亮 seconds 秒（正常只有 0.05 s，截图抓不住）。</summary>
        public void DebugHoldFlash(Vector3 from, Vector3 dir, float seconds) => ShowMuzzleFlash(from, dir, seconds);

        void OnMateFired(SquadMate m)
        {
            if (m == null) return;
            // 和 SquadMate.Shoot 里的枪口位置一致：胸口高度、右侧偏 0.5 m，再往前一点
            mateFlash.position = m.transform.position + Vector3.up * 0.5f + m.transform.right * 0.5f + m.transform.forward * 0.45f;
            mateFlash.localScale = Vector3.one * Random.Range(0.12f, 0.2f);
            mateFlash.gameObject.SetActive(true);
            mateFlashUntil = Time.time + 0.04f;
        }

        // ---------- 命中 ----------

        /// <summary>弹孔只贴在场景几何体上：没打中东西不贴，打在角色身上也不贴（角色会动，贴上去会留在原地）。火花两种都溅。</summary>
        void OnImpact(Vector3 point, Vector3 normal, bool hitCharacter)
        {
            if (!hitCharacter) SpawnDecal(point, normal);
            SpawnSparks(point, normal, hitCharacter);
        }

        void SpawnSparks(Vector3 point, Vector3 normal, bool hot)
        {
            int n = Mathf.Clamp(F.impactSparks + (hot ? 2 : 0), 0, 12);
            for (int k = 0; k < n; k++)
            {
                int i = nextSpark;
                nextSpark = (nextSpark + 1) % sparks.Length;
                var t = sparks[i].t;
                t.position = point + normal * 0.03f;
                t.localScale = Vector3.one * Random.Range(0.025f, 0.055f);
                t.GetComponent<MeshRenderer>().sharedMaterial = hot ? sparkHotMat : sparkMat;
                t.gameObject.SetActive(true);
                sparks[i].velocity = (normal + Random.insideUnitSphere * 0.9f).normalized * Random.Range(2.5f, 6.5f);
                sparks[i].until = Time.time + Random.Range(0.14f, 0.3f);
            }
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
            // 只闪身体（外观接口里的 body）；头部灯是状态提示，不能盖掉。没登记 body 的（枪兵、精英）不闪
            var rig = c.GetComponent<VisualRig>();
            int body = rig != null ? rig.Index(VisualIds.Body) : -1;
            if (body >= 0)
            {
                foreach (var part in rig.Renderers(body))
                    if (part != null) flashRenderers[part] = Time.time + F.hitFlashTime;
                return;
            }
            var r = c.GetComponent<Renderer>();
            if (r != null) flashRenderers[r] = Time.time + F.hitFlashTime;
        }

        void TickHitFlash()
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
