using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using FPSGan.Core;

public static class BakeNav
{
    public static string Run()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Bootstrap.unity", OpenSceneMode.Single);
        var go = GameObject.Find("SceneBuilder");
        var sb = go.GetComponent<SceneBuilder>();
        sb.SetConfig(AssetDatabase.LoadAssetAtPath<LevelConfig>("Assets/Data/LevelConfig.asset"));
        sb.Build(true);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, "Assets/Scenes/Bootstrap.unity");
        AssetDatabase.Refresh();
        var tri = NavMesh.CalculateTriangulation();
        var gen = GameObject.Find("Generated");
        return $"gen={(gen != null)} children={(gen != null ? gen.transform.childCount : -1)} " +
               $"navVerts={tri.vertices.Length} navTris={tri.indices.Length / 3}";
    }
}
