using UnityEngine;
using UnityEngine.SceneManagement;
using FPSGan.Core;

namespace FPSGan
{
    /// <summary>
    /// 每次加载"游戏场景"（场景里有 GameState）时，创建一个 [Runtime] 物体，挂上 HUD、战斗反馈和音效。
    /// 它们跟着场景一起销毁、一起重建，所以按 R / F5 重开之后不会留下上一局的引用。
    /// </summary>
    public static class RuntimeServices
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (Object.FindFirstObjectByType<GameState>() == null) return; // 不是游戏场景（比如模板场景）
            if (GameObject.Find("[Runtime]") != null) return;

            Gameplay.SquadNoise.ResetState(); // 上一局最后的枪声不能把新一局的狗引过来
            Gameplay.LastBullet.Reset();      // 上一局停在"最后一颗子弹"里重开的话，新一局不能还锁着枪

            var go = new GameObject("[Runtime]");
            go.AddComponent<Gameplay.CombatFeedback>();
            go.AddComponent<Gameplay.AirDropService>();
            go.AddComponent<UI.GameHud>();
            go.AddComponent<Audio.GameAudio>();
        }
    }
}
