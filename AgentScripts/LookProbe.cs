using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

/// <summary>
/// 画面诊断（只读）：列出当前场景里每盏灯的类型、单位、强度、是否投影，以及有没有 HDAdditionalLightData。
///   script run --file AgentScripts/LookProbe.cs --entry LookProbe.Lights
/// 定曝光之前先看这个：Light.intensity 写进去的数在 HDRP 里是什么单位，不看不知道。
/// </summary>
public static class LookProbe
{
    public static string Lights()
    {
        var sb = new StringBuilder();
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var hd = l.GetComponent<HDAdditionalLightData>();
            sb.Append($"{l.name}: {l.type} unit={l.lightUnit} intensity={l.intensity:G4} range={l.range:G3} shadows={l.shadows} " +
                      $"enabled={l.enabled} hd={(hd != null)} | ");
        }
        return sb.Length > 0 ? sb.ToString() : "no lights";
    }
}
