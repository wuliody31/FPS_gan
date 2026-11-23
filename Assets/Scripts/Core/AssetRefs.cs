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
        /// <summary>画面基线（后处理 / 雾 / 阴影设置的 VolumeProfile）。由 AgentScripts/Look.cs 生成，之后可以在 Inspector 里手调。</summary>
        public const string LookProfilePath = "Assets/Data/LookProfile.asset";
        /// <summary>
        /// 美术替换表（ArtSet）：哪个灰盒换成哪个 prefab，由用户在 Inspector 里填。不存在时 BakeNav 建一张空表（空表 = 全是灰盒）。
        /// 美术的模型 / 贴图 / prefab 本身放在 Assets/Art/ 下面（只有那里和 Assets/Audio/ 走 Git LFS）。
        /// </summary>
        public const string ArtSetPath = "Assets/Data/ArtSet.asset";
        /// <summary>夜空的 HDRI（Poly Haven，CC0）。画面基线（AgentScripts/Look.cs）用它当天空和环境光；不存在时退回渐变天空。</summary>
        public const string NightSkyPath = "Assets/Art/Source/PolyHaven/kloppenheim_07_puresky/kloppenheim_07_puresky_4k.hdr";
        // 美术的目录（结构见 ART.md §5）。脚本生成的东西只放在后三个里；Source 是下载来的原件，不改
        public const string ArtSourceDir = "Assets/Art/Source";
        public const string ArtMaterialsDir = "Assets/Art/Materials";
        public const string ArtGeneratedDir = "Assets/Art/Generated";
        public const string ArtPrefabsDir = "Assets/Art/Prefabs";

        // 场景名（Build Settings 里注册的场景）
        public const string BootstrapScene = "Assets/Scenes/Bootstrap.unity";
        /// <summary>
        /// 烘出来的 NavMesh 数据。单独存成资产，不嵌在场景里：NavMeshData 永远按二进制序列化，
        /// 嵌在场景里会把整个 Bootstrap.unity 逼成二进制（v0.9.4 及之前就是这样：场景不能 diff、不能合并）。
        /// 由 SceneBuilder.Build 每次重建时覆盖；它是烘焙产物，不要手改。
        /// </summary>
        public const string NavMeshDataPath = "Assets/Scenes/Bootstrap/NavMesh.asset";
    }
}
