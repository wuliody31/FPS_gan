using UnityEngine;

namespace FPSGan.Core
{
    /// <summary>
    /// 断电（SPEC §4.1 / §8）：relay B 切断后，标记为"可断电"的灯全灭，月光压暗。
    /// 应急灯和撤离信标不在名单里，所以保持常亮。
    /// </summary>
    public class BlackoutController : MonoBehaviour
    {
        public Light[] blackoutLights = new Light[0];
        public Light moonlight;
        [Range(0f, 1f)] public float moonlightScale = 0.45f;

        public bool Applied { get; private set; }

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
            if (moonlight != null) moonlight.intensity *= moonlightScale;
            Debug.Log($"[BLACKOUT] {off} lights off, moonlight x{moonlightScale}");
        }
    }
}
