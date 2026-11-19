using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using FPSGan.Core;

/// <summary>
/// 画面基线的"作者脚本"：把下面这组后处理 / 雾 / 阴影设置写进 Assets/Data/LookProfile.asset（一个 VolumeProfile）。
/// SceneBuilder 生成的全局 Volume 引用这份资产，所以在 Inspector 里手调它、重建场景都不会丢。
///   script run --file AgentScripts/Look.cs --entry Look.Apply      # 资产不存在就新建；存在就按这里的基线整体覆盖（会冲掉手调）
///   script run --file AgentScripts/Look.cs --entry Look.Describe   # 列出资产里现在有哪些组件
/// 只用 Performant 档允许的东西（CLAUDE.md 渲染铁律）：ACES、Bloom、暗角、调色、接触阴影、非体积雾。没有 SSGI / SSR / 体积雾。
/// 曝光是固定的：自动曝光会把"断电"补回来，断电前后看不出差别。
/// </summary>
public static class Look
{
    const string Path = AssetRefs.LookProfilePath;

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

        // 天空：一片夜空的渐变（数值是亮度，单位 nit）。工程默认的天空是白天的亮度，配夜间的曝光会整片过曝；
        // 天空同时是环境光的来源，所以它也决定了影子里有多黑
        var env = Add<VisualEnvironment>(profile);
        env.skyType.Override((int)SkyType.Gradient);
        env.skyAmbientMode.Override(SkyAmbientMode.Dynamic);
        var sky = Add<GradientSky>(profile);
        sky.top.Override(new Color(0.024f, 0.048f, 0.12f));
        sky.middle.Override(new Color(0.12f, 0.22f, 0.36f));
        sky.bottom.Override(new Color(0.08f, 0.12f, 0.18f));
        sky.gradientDiffusion.Override(2f);

        // 曝光：固定。数值越大画面越暗。见下面 FixedExposure 的说明
        var exposure = Add<Exposure>(profile);
        exposure.mode.Override(ExposureMode.Fixed);
        exposure.fixedExposure.Override(FixedExposure);

        var tone = Add<Tonemapping>(profile);
        tone.mode.Override(TonemappingMode.ACES);

        // Bloom：只让真正亮的东西（relay 灯、敌人的眼睛、预警圈、枪口）晕开
        var bloom = Add<Bloom>(profile);
        // 强度和扩散都压着：贴脸的大面积发光（弹反时狗头闪白、精英的散热口）不能把半个屏幕糊掉
        bloom.threshold.Override(1.1f);
        bloom.intensity.Override(0.18f);
        bloom.scatter.Override(0.55f);

        var vignette = Add<Vignette>(profile);
        vignette.intensity.Override(0.3f);
        vignette.smoothness.Override(0.35f);

        var color = Add<ColorAdjustments>(profile);
        color.contrast.Override(14f);
        color.saturation.Override(8f);

        // 冷暗部 + 暖亮部：冷月光对暖灯光的反差
        var split = Add<SplitToning>(profile);
        split.shadows.Override(new Color(0.40f, 0.48f, 0.62f));
        split.highlights.Override(new Color(0.62f, 0.52f, 0.40f));
        split.balance.Override(-10f);

        // 距离雾（不是体积雾）：远处的东西沉进夜色里，有纵深，也盖住地图边缘那圈墙
        var fog = Add<Fog>(profile);
        fog.enabled.Override(true);
        fog.enableVolumetricFog.Override(false);
        fog.meanFreePath.Override(130f);
        fog.baseHeight.Override(0f);
        fog.maximumHeight.Override(60f);
        fog.colorMode.Override(FogColorMode.ConstantColor);
        fog.color.Override(new Color(0.08f, 0.14f, 0.22f));

        // 月光的阴影：只算近处两级
        var shadows = Add<HDShadowSettings>(profile);
        shadows.maxShadowDistance.Override(70f);
        shadows.cascadeShadowSplitCount.Override(2);

        var contact = Add<ContactShadows>(profile);
        contact.enable.Override(true);

        // 关掉运动模糊：转身时看不清敌人
        var blur = Add<MotionBlur>(profile);
        blur.intensity.Override(0f);

        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
        return $"{(created ? "created" : "overwrote")} {Path}: {profile.components.Count} components, fixedExposure={FixedExposure}";
    }

    // EV −0.3 ≈ 曝光倍率 1：工程里所有发光 / Unlit 的颜色（敌人的眼睛、预警圈、弹道、散热口…）都是按这个倍率调的。
    // 所以是灯的强度迁就它（月光 8 lux、点光几百坎德拉），不是反过来——动这个数，那些发光物会一起变亮 / 变暗
    const float FixedExposure = -0.3f;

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
