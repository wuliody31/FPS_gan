using UnityEngine;

namespace FPSGan.Core
{
    /// <summary>
    /// 资产引用唯一入口（铁律 2：禁止散落硬编码路径）。
    /// 所有代码要加载的资产路径集中写在这里。
    /// </summary>
    public static class AssetRefs
    {
        public const string LevelConfigPath = "Assets/Data/LevelConfig.asset";
        public const string CombatConfigPath = "Assets/Data/CombatConfig.asset";

        // 场景名（Build Settings 里注册的场景）
        public const string BootstrapScene = "Assets/Scenes/Bootstrap.unity";
    }
}
