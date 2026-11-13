using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using FPSGan.Core;

/// <summary>
/// 重建 Bootstrap 场景里 SceneBuilder 的 "Generated" 子树并重新烘焙 NavMesh，然后保存场景。
/// 只动 Generated 子树；场景里手摆的其他物体不碰。
/// 如果当前打开的是别的场景且有未保存的改动，拒绝执行（切场景会丢掉那些改动）。
/// </summary>
public static class BakeNav
{
    const string ScenePath = "Assets/Scenes/Bootstrap.unity";

    public static string Run()
    {
        if (EditorApplication.isPlaying) return "REFUSED: editor is in Play Mode";

        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            if (scene.isDirty) return $"REFUSED: unsaved changes in '{scene.path}', save or discard them first";
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        var go = GameObject.Find("SceneBuilder");
        if (go == null) return "FAIL: no SceneBuilder object in scene";
        var sb = go.GetComponent<SceneBuilder>();
        sb.SetConfig(AssetDatabase.LoadAssetAtPath<LevelConfig>("Assets/Data/LevelConfig.asset"));
        sb.Build(true);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.Refresh();

        var tri = NavMesh.CalculateTriangulation();
        var gen = GameObject.Find("Generated");
        int rootCount = scene.rootCount;
        return $"gen={(gen != null)} children={(gen != null ? gen.transform.childCount : -1)} " +
               $"navVerts={tri.vertices.Length} navTris={tri.indices.Length / 3} sceneRoots={rootCount}";
    }
}
