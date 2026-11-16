using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 检查当前打开的场景：有没有"脚本丢失"的组件，以及各种玩法组件各有几个。
/// 重建场景（BakeNav.Run）之后跑一下，确认生成物是完整的。
///   script run --file AgentScripts/VerifyScene.cs --entry VerifyScene.Run
/// </summary>
public static class VerifyScene
{
    public static string Run()
    {
        var scene = EditorSceneManager.GetActiveScene();
        var missing = new List<string>();
        var counts = new SortedDictionary<string, int>();

        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                // 两种查法都用：脚本类和文件名对不上的组件，前一种数不出来，但 GetComponents 里是 null
                int n = Mathf.Max(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject),
                    t.GetComponents<Component>().Count(c => c == null));
                if (n > 0) missing.Add($"{Path(t)} x{n}");
                foreach (var mb in t.GetComponents<MonoBehaviour>())
                {
                    if (mb == null) continue;
                    var type = mb.GetType();
                    if (type.Namespace == null || !type.Namespace.StartsWith("FPSGan")) continue;
                    counts.TryGetValue(type.Name, out int c);
                    counts[type.Name] = c + 1;
                }
            }
        }

        string list = string.Join(" ", counts.Select(kv => $"{kv.Key}={kv.Value}"));
        string miss = missing.Count == 0 ? "none" : string.Join("; ", missing.Take(12));
        return $"scene={scene.name} missingScripts={missing.Count} [{miss}] components: {list}";
    }

    static string Path(Transform t)
    {
        string p = t.name;
        for (var cur = t.parent; cur != null; cur = cur.parent) p = cur.name + "/" + p;
        return p;
    }
}
