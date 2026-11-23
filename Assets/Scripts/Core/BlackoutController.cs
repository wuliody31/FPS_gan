using UnityEngine;

namespace FPSGan.Core
{
    /// <summary>
    /// 断电（SPEC §4.1 / §8）：relay B 切断后，标记为"可断电"的灯全灭，月光压暗。
    /// 应急灯和撤离信标不在名单里，所以保持常亮。
    /// 灯具的灯头（发光的那块）跟着灯一起灭：不然灯不亮了、灯泡还亮着。
    /// </summary>
    public class BlackoutController : MonoBehaviour
    {
        public Light[] blackoutLights = new Light[0];
        [Tooltip("跟着断电一起熄灭的灯头（自发光的 renderer）")]
        public Renderer[] lampHeads = new Renderer[0];
        public Light moonlight;
        [Range(0f, 1f)] public float moonlightScale = 0.45f;

        public bool Applied { get; private set; }

        static readonly int EmissiveId = Shader.PropertyToID("_EmissiveColor");

        void Update()
        {
            var gs = GameState.Instance;
            if (!Applied && gs != null && gs.Blackout) Apply();
        }

        void Apply()
        {
            Applied = true;
            int off = 0;
            foreach (var l in blackoutLights)
            {
                if (l == null) continue;
                l.enabled = false;
                off++;
            }
            var block = new MaterialPropertyBlock();
            foreach (var r in lampHeads)
            {
                if (r == null) continue;
                r.GetPropertyBlock(block);
                block.SetColor(EmissiveId, Color.black);
                r.SetPropertyBlock(block);
            }
            if (moonlight != null) moonlight.intensity *= moonlightScale;
            Debug.Log($"[BLACKOUT] {off} lights off, moonlight x{moonlightScale}");
        }
    }
}
