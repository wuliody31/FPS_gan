using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using FPSGan.Core;

/// <summary>
/// 画面基线的"作者脚本"：把下面这组天空 / 曝光 / 后处理 / 雾 / 阴影设置写进 Assets/Data/LookProfile.asset（一个 VolumeProfile）。
/// SceneBuilder 生成的全局 Volume 引用这份资产，所以在 Inspector 里手调它、重建场景都不会丢。
///   script run --file AgentScripts/Look.cs --entry Look.Apply      # 资产不存在就新建；存在就按这里的基线整体覆盖（会冲掉手调）
///   script run --file AgentScripts/Look.cs --entry Look.Describe   # 列出资产里现在有哪些组件
/// 画面方向见 ART_BIBLE.md：雨后的夜，七成暗部，低饱和，冷的天光对琥珀色的钠灯。
/// 只用 Performant 档允许的东西（CLAUDE.md 渲染铁律）：ACES、Bloom、暗角、调色、接触阴影、环境光遮蔽、非体积雾。没有 SSGI / SSR / 体积雾。
/// 曝光是固定的：自动曝光会把"断电"补回来，断电前后看不出差别。
/// </summary>
public static class Look
{
    const string Path = AssetRefs.LookProfilePath;

    // EV −0.3 ≈ 曝光倍率 1：工程里所有发光 / Unlit 的颜色（敌人的眼睛、预警圈、弹道、散热口…）都是按这个倍率调的。
    // 所以是灯的强度迁就它，不是反过来——动这个数，那些发光物会一起变亮 / 变暗。
    // 在这个曝光下：反照率 0.2 的面被 E lux 照到，画面亮度约 0.065 × E。月光 0.6 lux、天光 0.3 lux 是"看得见形状的暗"，灯下 6–10 lux 是亮部。
    const float FixedExposure = -0.3f;

    // 天空：Poly Haven 的 kloppenheim_07_puresky（CC0）——碎云，月亮在云后面。它既是背景，也是环境光的来源（影子里有多黑由它定）。
    // 这张图原值的上半球照度是 1.03 lux（AgentScripts/art/sky_stats.py 量的）；想要 SkyLux，倍率 = SkyLux ÷ 1.03
    const float SkyLux = 0.32f;
    const float SkyNativeLux = 1.0304f;
    // 把图里月亮的方位转到月光（SceneBuilder.BuildMoonlight）照过来的方向上
    const float SkyRotation = 246f;

    public static string Apply()
    {
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(Path);
        bool created = profile == null;
        if (created)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, Path);
        }
        else
        {
            foreach (var old in new List<VolumeComponent>(profile.components))
                if (old != null) Object.DestroyImmediate(old, true);
            profile.components.Clear();
        }

        var env = Add<VisualEnvironment>(profile);
        env.skyAmbientMode.Override(SkyAmbientMode.Dynamic);
        var cube = AssetDatabase.LoadAssetAtPath<Cubemap>(AssetRefs.NightSkyPath);
        string skyNote;
        if (cube != null)
        {
            env.skyType.Override((int)SkyType.HDRI);
            var sky = Add<HDRISky>(profile);
            sky.hdriSky.Override(cube);
            sky.skyIntensityMode.Override(SkyIntensityMode.Multiplier);
            sky.multiplier.Override(SkyLux / SkyNativeLux);
            sky.rotation.Override(SkyRotation);
            sky.updateMode.Override(EnvironmentUpdateMode.OnChanged);
            skyNote = $"sky=HDRI x{SkyLux / SkyNativeLux:F3}";
        }
        else
        {
            // 天空贴图没下载（Assets/Art 不在）：退回一片夜空的渐变，亮度和上面对齐
            env.skyType.Override((int)SkyType.Gradient);
            var sky = Add<GradientSky>(profile);
            sky.top.Override(new Color(0.02f, 0.03f, 0.045f));
            sky.middle.Override(new Color(0.06f, 0.075f, 0.09f));
            sky.bottom.Override(new Color(0.05f, 0.055f, 0.06f));
            sky.gradientDiffusion.Override(2f);
            skyNote = $"sky=gradient (no cubemap at {AssetRefs.NightSkyPath})";
        }

        var exposure = Add<Exposure>(profile);
        exposure.mode.Override(ExposureMode.Fixed);
        exposure.fixedExposure.Override(FixedExposure);

        var tone = Add<Tonemapping>(profile);
        tone.mode.Override(TonemappingMode.ACES);

        // Bloom：只让真正亮的东西（灯头、relay 灯、敌人的眼睛、预警圈、枪口）晕开。
        // 强度和扩散都压着：贴脸的大面积发光（弹反时狗头闪白、精英的散热口）不能把半个屏幕糊掉
        var bloom = Add<Bloom>(profile);
        bloom.threshold.Override(1.0f);
        bloom.intensity.Override(0.2f);
        bloom.scatter.Override(0.6f);

        var vignette = Add<Vignette>(profile);
        vignette.intensity.Override(0.28f);
        vignette.smoothness.Override(0.4f);

        // 低饱和；对比度靠灯光，后期只轻轻推一点
        var color = Add<ColorAdjustments>(profile);
        color.contrast.Override(8f);
        color.saturation.Override(-14f);

        // 暗部略偏青、亮部略偏暖：冷的天光对钠灯的反差。幅度小——颜色主要来自灯本身
        var split = Add<SplitToning>(profile);
        split.shadows.Override(new Color(0.44f, 0.5f, 0.56f));
        split.highlights.Override(new Color(0.58f, 0.52f, 0.44f));
        split.balance.Override(-15f);

        // 一点颗粒：盖住暗部的色带，也让画面不那么"干净"
        var grain = Add<FilmGrain>(profile);
        grain.type.Override(FilmGrainLookup.Thin1);
        grain.intensity.Override(0.22f);
        grain.response.Override(0.8f);

        // 距离雾（不是体积雾）：颜色取天空的，所以亮度永远和天空对得上；远处的东西融进去，留下剪影
        var fog = Add<Fog>(profile);
        fog.enabled.Override(true);
        fog.enableVolumetricFog.Override(false);
        fog.meanFreePath.Override(95f);
        fog.baseHeight.Override(0f);
        fog.maximumHeight.Override(45f);
        fog.maxFogDistance.Override(600f);
        fog.colorMode.Override(FogColorMode.SkyColor);
        fog.mipFogNear.Override(0f);
        fog.mipFogFar.Override(80f);
        fog.mipFogMaxMip.Override(0.65f);
        fog.tint.Override(new Color(1.15f, 1.15f, 1.15f));

        // 阴影：月光只算近处两级；灯的阴影是缓存的（SceneBuilder.BuildLights）
        var shadows = Add<HDShadowSettings>(profile);
        shadows.maxShadowDistance.Override(70f);
        shadows.cascadeShadowSplitCount.Override(2);

        var contact = Add<ContactShadows>(profile);
        contact.enable.Override(true);

        // 环境光遮蔽：墙根、箱子底下压暗一点，东西才"落地"
        var ao = Add<ScreenSpaceAmbientOcclusion>(profile);
        ao.intensity.Override(0.9f);
        ao.radius.Override(1.6f);
        ao.directLightingStrength.Override(0.25f);

        // 天空对物体的环境光单独放大：天空本身要暗（不然像黄昏），但灯照不到的地面和墙面不能是死黑——要看得出裂缝和板缝。
        // 湿地面映出来的天空也跟着亮一点
        var indirect = Add<IndirectLightingController>(profile);
        indirect.indirectDiffuseLightingMultiplier.Override(3.2f);
        indirect.reflectionLightingMultiplier.Override(1.8f);

        // 关掉运动模糊：转身时看不清敌人
        var blur = Add<MotionBlur>(profile);
        blur.intensity.Override(0f);

        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
        return $"{(created ? "created" : "overwrote")} {Path}: {profile.components.Count} components, fixedExposure={FixedExposure}, {skyNote}";
    }

    public static string Describe()
    {
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(Path);
        if (profile == null) return $"FAIL: {Path} not found (run Look.Apply)";
        var names = new List<string>();
        foreach (var c in profile.components) names.Add(c != null ? c.GetType().Name + (c.active ? "" : "(off)") : "null");
        return $"{Path}: {string.Join(", ", names)}";
    }

    static T Add<T>(VolumeProfile profile) where T : VolumeComponent
    {
        var c = profile.Add<T>(false);
        c.name = typeof(T).Name;
        c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
        AssetDatabase.AddObjectToAsset(c, profile);
        return c;
    }
}
