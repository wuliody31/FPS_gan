using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace FPSGan.Core
{
    /// <summary>
    /// 在代码里建灯的唯一入口。
    /// 直接 AddComponent&lt;Light&gt;() 再写 intensity 是不行的：HDRP 之后给这盏灯补 HDAdditionalLightData 时，
    /// 会把强度重置成它的默认值（方向光 10 万 lux、点光 / 聚光 600 流明）。v0.9 之前场景里的月光和补光就这样成了两个"太阳"，
    /// 自动曝光再把画面压回来——暖光灯、发光的 relay 和敌人的眼睛、"断电变暗"全都看不出来。
    /// 这里先把附加组件加上，再写强度，写进去的数就不会被改掉。
    /// </summary>
    public static class HdLight
    {
        /// <param name="intensity">方向光是 lux；点光 / 聚光是坎德拉（1 m 处的 lux 数）。</param>
        public static Light Add(GameObject go, LightType type, float intensity, Color color, float range = 10f,
            LightShadows shadows = LightShadows.None)
        {
            var light = go.AddComponent<Light>();
            light.type = type;
            if (go.GetComponent<HDAdditionalLightData>() == null) go.AddComponent<HDAdditionalLightData>();
            light.lightUnit = type == LightType.Directional ? LightUnit.Lux : LightUnit.Candela;
            light.intensity = intensity;
            light.color = color;
            light.range = range;
            light.shadows = shadows;
            return light;
        }
    }
}
