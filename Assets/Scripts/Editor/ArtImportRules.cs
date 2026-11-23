using System.IO;
using UnityEditor;
using UnityEngine;

namespace FPSGan.EditorTools
{
    /// <summary>
    /// Assets/Art/ 下面素材的导入规则（按文件名约定，见 ART.md §5）。放在这里而不是手工点：换一台机器、重新导入，结果都一样。
    ///   贴图  *_nor_gl_* = 法线图；*_mask_* / *_arm_* / *_rough_* / *_disp_* / *_ao_* / *_metal_* = 线性数据（不是颜色）；其余按颜色（sRGB）。
    ///         全部开 mipmap 和贴图流送（核显的显存和内存是一回事）。
    ///   天空  .hdr / .exr = 立方体贴图。
    ///   模型  不导相机 / 灯 / 动画（静态道具）；材质由 AgentScripts/ArtIntake.cs 建好之后重映射，这里只保留材质槽的名字。
    ///         面数多的自动生成 Mesh LOD（Unity 6.2+），不用手工做 LOD。
    /// 只管 Assets/Art/：别处的资产（HDRP 模板遗留的东西）不碰。
    /// </summary>
    public class ArtImportRules : AssetPostprocessor
    {
        const string Root = "Assets/Art/";
        /// <summary>改了规则就加一：Unity 会把 Assets/Art/ 下的东西重新导入一遍。</summary>
        public override uint GetVersion() => 3;

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Root)) return;
            var ti = (TextureImporter)assetImporter;
            string name = Path.GetFileNameWithoutExtension(assetPath).ToLowerInvariant();
            string ext = Path.GetExtension(assetPath).ToLowerInvariant();

            if (ext == ".hdr" || ext == ".exr")
            {
                ti.textureShape = TextureImporterShape.TextureCube;
                ti.sRGBTexture = false;
                ti.mipmapEnabled = true;
                ti.maxTextureSize = 4096;
                ti.wrapMode = TextureWrapMode.Clamp;
                return;
            }

            if (name.Contains("_nor_")) ti.textureType = TextureImporterType.NormalMap;
            else
            {
                ti.textureType = TextureImporterType.Default;
                bool data = name.Contains("_mask_") || name.Contains("_arm_") || name.Contains("_rough_") || name.Contains("_disp_") ||
                            name.Contains("_ao_") || name.Contains("_metal_") || name.Contains("_layermask");
                ti.sRGBTexture = !data;
                // mask 的 alpha 是光滑度：必须留着
                if (name.Contains("_mask_")) ti.alphaSource = TextureImporterAlphaSource.FromInput;
            }
            ti.mipmapEnabled = true;
            ti.streamingMipmaps = true;
            ti.anisoLevel = 8;
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.maxTextureSize = 2048;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
        }

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Root)) return;
            var mi = (ModelImporter)assetImporter;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importAnimation = false;
            mi.animationType = ModelImporterAnimationType.None;
            mi.isReadable = false;
            mi.importBlendShapes = false;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
            mi.meshCompression = ModelImporterMeshCompression.Off;
            mi.importNormals = ModelImporterNormals.Import;
            mi.importTangents = ModelImporterTangents.CalculateMikk;
            // 自动 Mesh LOD 只给下载来的扫描模型（几万面）。脚本生成的件（Assets/Art/Generated）本来就只有几千面，
            // 而且有单面的薄板（集装箱的波纹板）：自动减面会把它们减成一张歪的三角片——集装箱在 8 m 外就塌成了一个楔子
            mi.generateMeshLods = !assetPath.StartsWith("Assets/Art/Generated/");
        }
    }
}
