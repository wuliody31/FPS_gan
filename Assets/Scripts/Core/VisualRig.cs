using System;
using System.Collections.Generic;
using UnityEngine;

namespace FPSGan.Core
{
    /// <summary>外观接口里用到的名字。玩法代码和美术 prefab 靠这些字符串对上，改名两边都要改（清单见 ART.md）。</summary>
    public static class VisualIds
    {
        // 信号灯（会被玩法代码改发光颜色 / 开关的 renderer）
        public const string Head = "head";   // 狗的头灯：弹反窗口闪白就是它；枪兵的面罩
        public const string Eye = "eye";     // 无人机、精英的眼灯
        public const string Vent = "vent";   // 精英背部的散热口
        public const string Lamp = "lamp";   // relay 的顶灯
        public const string Beam = "beam";   // relay 的光柱（只开关，不改颜色）
        public const string Body = "body";   // 枪模：手里是强力武器时整把枪发一点微光

        // 挂点
        public const string Barrel = "barrel"; // 枪模的枪管（占位外观：强力武器的枪管更粗）
        public const string Muzzle = "muzzle";
    }

    /// <summary>
    /// 外观接口（v0.9.5，美术管线）：玩法代码只通过它碰"看得见的东西"，不再按名字找方块。
    ///
    /// 挂在每个角色 / 机关的逻辑根上。逻辑根不缩放，上面是碰撞体、导航、AI；看得见的东西都在子物体 artRoot（"Visual"）下面：
    ///   - 灰盒：SceneBuilder 用方块搭出来，登记成信号灯 / 挂点，同时记进 greybox；
    ///   - 美术：ArtSet 里配了 prefab 的话，SceneBuilder 把它实例化到 artRoot 下。prefab 的根上也挂一个 VisualRig（isArt = true），
    ///     由美术在 Inspector 里把信号灯 / 挂点 / Animator 填好；逻辑根上的这个会把调用转给它，并把灰盒藏起来。
    /// 所以玩法代码不知道、也不需要知道现在显示的是灰盒还是模型。
    ///
    /// artRoot 的约定：原点在脚下（地面），+Z 朝前，1 单位 = 1 米，不缩放。飞行单位的原点在机身中心。
    /// 信号灯要是单独的 renderer（或者单独的子网格）：这里用 MaterialPropertyBlock 改整个 renderer 的 _EmissiveColor。
    /// </summary>
    public class VisualRig : MonoBehaviour
    {
        [Serializable]
        public class Signal
        {
            public string id;
            public Renderer[] renderers = new Renderer[0];
        }

        [Serializable]
        public class Socket
        {
            public string id;
            public Transform transform;
        }

        [Tooltip("信号灯：玩法代码按 id 改它们的发光颜色 / 开关。id 见 VisualIds")]
        public Signal[] signals = new Signal[0];
        [Tooltip("挂点：枪口、枪管这类位置。id 见 VisualIds")]
        public Socket[] sockets = new Socket[0];
        [Tooltip("可选。有的话，玩法状态一变就 CrossFade 到同名的状态（状态名 = 玩法代码里的枚举名，例如 Windup / Pounce / Dead）")]
        public Animator animator;
        [Tooltip("美术 prefab 根上的那个填 true；逻辑根上的（SceneBuilder 加的）是 false")]
        public bool isArt;
        [Tooltip("美术挂在这里：不缩放、原点在脚下、+Z 朝前。由 SceneBuilder 建")]
        public Transform artRoot;
        [Tooltip("占位的方块。下面挂了美术 prefab 之后会被藏起来（碰撞体不在这里，藏了不影响玩法）")]
        public Renderer[] greybox = new Renderer[0];

        static readonly int EmissiveId = Shader.PropertyToID("_EmissiveColor");
        static MaterialPropertyBlock block;

        VisualRig art;          // artRoot 下面美术 prefab 的那个 rig；没有美术时是 null
        Renderer[][] resolved;  // 每个信号灯实际要改的 renderer（灰盒的 + 美术的）
        bool ready;

        /// <summary>现在显示的是不是美术模型。</summary>
        public bool HasArt { get { Resolve(); return art != null; } }

        /// <summary>取这个物体上的 rig；没有就加一个空的（所有调用都是空操作），玩法代码不用判空。</summary>
        public static VisualRig Of(Component owner)
        {
            var rig = owner.GetComponent<VisualRig>();
            return rig != null ? rig : owner.gameObject.AddComponent<VisualRig>();
        }

        void Awake() => Resolve();

        void Resolve()
        {
            if (ready) return;
            ready = true;
            if (!isArt)
            {
                foreach (var r in GetComponentsInChildren<VisualRig>(true))
                    if (r != this && r.isArt) { art = r; break; }
                if (art != null)
                    foreach (var g in greybox)
                        if (g != null) g.enabled = false;
            }

            resolved = new Renderer[signals.Length][];
            for (int i = 0; i < signals.Length; i++)
            {
                var list = new List<Renderer>();
                if (signals[i].renderers != null) list.AddRange(signals[i].renderers);
                if (art != null)
                    foreach (var s in art.signals)
                        if (s.id == signals[i].id && s.renderers != null) list.AddRange(s.renderers);
                list.RemoveAll(r => r == null);
                resolved[i] = list.ToArray();
            }
        }

        /// <summary>信号灯的序号（在 Awake 里取一次存起来）；没有这个灯返回 -1，之后对它的调用都是空操作。</summary>
        public int Index(string id)
        {
            for (int i = 0; i < signals.Length; i++)
                if (signals[i].id == id) return i;
            return -1;
        }

        /// <summary>改信号灯的发光颜色（HDR，直接写 _EmissiveColor）。</summary>
        public void Set(int signal, Color emissive)
        {
            if (signal < 0) return;
            Resolve();
            if (block == null) block = new MaterialPropertyBlock();
            foreach (var r in resolved[signal])
            {
                if (r == null) continue;
                r.GetPropertyBlock(block);
                block.SetColor(EmissiveId, emissive);
                r.SetPropertyBlock(block);
            }
        }

        /// <summary>开关信号灯的 renderer（relay 的光柱）。</summary>
        public void Show(int signal, bool visible)
        {
            if (signal < 0) return;
            Resolve();
            foreach (var r in resolved[signal])
                if (r != null && r.enabled != visible && (art == null || Array.IndexOf(greybox, r) < 0)) r.enabled = visible;
        }

        /// <summary>这个信号灯下面所有的 renderer（灰盒的 + 美术的）。打中闪白要自己逐个改它们。</summary>
        public Renderer[] Renderers(int signal)
        {
            if (signal < 0) return NoRenderers;
            Resolve();
            return resolved[signal];
        }

        static readonly Renderer[] NoRenderers = new Renderer[0];

        /// <summary>挂点：美术的优先，没有就用灰盒的；都没有返回 null。</summary>
        public Transform Find(string id)
        {
            Resolve();
            if (art != null)
                foreach (var s in art.sockets)
                    if (s.id == id && s.transform != null) return s.transform;
            foreach (var s in sockets)
                if (s.id == id && s.transform != null) return s.transform;
            return null;
        }

        Animator Anim { get { Resolve(); return art != null && art.animator != null ? art.animator : animator; } }

        /// <summary>
        /// 玩法状态变了：Animator 里有同名的状态就过渡过去，返回 true。
        /// 没有 Animator、或者没有这个状态，返回 false——调用方这时自己做占位表现（比如死亡时把灰盒放倒）。
        /// </summary>
        public bool Play(string state, float fade = 0.1f)
        {
            var a = Anim;
            if (a == null || !a.isActiveAndEnabled) return false;
            int hash = Animator.StringToHash(state);
            if (!a.HasState(0, hash)) return false;
            a.CrossFadeInFixedTime(hash, fade);
            return true;
        }

        /// <summary>Animator 里有没有这个状态。有的话，占位表现（把根放倒）就不做了，姿态归动画管。</summary>
        public bool Has(string state)
        {
            var a = Anim;
            return a != null && a.isActiveAndEnabled && a.HasState(0, Animator.StringToHash(state));
        }

        /// <summary>设 Animator 的 bool 参数（例如 Downed）。没有 Animator 或者没有这个参数返回 false。</summary>
        public bool SetBool(string parameter, bool value)
        {
            var a = Anim;
            if (a == null || !HasParameter(a, parameter)) return false;
            a.SetBool(parameter, value);
            return true;
        }

        /// <summary>设 Animator 的 float 参数（例如 Speed）。没有就什么都不做。</summary>
        public void SetFloat(string parameter, float value)
        {
            var a = Anim;
            if (a != null && HasParameter(a, parameter)) a.SetFloat(parameter, value);
        }

        static bool HasParameter(Animator a, string name)
        {
            foreach (var p in a.parameters)
                if (p.name == name) return true;
            return false;
        }

#if UNITY_EDITOR
        // ---- SceneBuilder 搭灰盒时用 ----

        /// <summary>建 artRoot：逻辑根下面一个不缩放的 "Visual" 子物体，localPosition 把它放到脚下（地面）。</summary>
        public Transform CreateArtRoot(Vector3 localGround)
        {
            var go = new GameObject("Visual");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localGround;
            artRoot = go.transform;
            return artRoot;
        }

        public void AddSignal(string id, params Renderer[] renderers)
        {
            var list = new List<Signal>(signals) { new Signal { id = id, renderers = renderers } };
            signals = list.ToArray();
        }

        public void AddSocket(string id, Transform t)
        {
            var list = new List<Socket>(sockets) { new Socket { id = id, transform = t } };
            sockets = list.ToArray();
        }

        /// <summary>把 artRoot 下面现有的 renderer 全记成灰盒（搭完方块之后调一次）。</summary>
        public void MarkGreybox()
        {
            greybox = (artRoot != null ? artRoot : transform).GetComponentsInChildren<Renderer>(true);
        }
#endif
    }
}
