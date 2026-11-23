using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using FPSGan.Core;

/// <summary>
/// 重建 Bootstrap 场景里 SceneBuilder 的 "Generated" 子树并重新烘焙 NavMesh，然后保存场景。
/// 只动 Generated 子树；场景里手摆的其他物体不碰。
/// 如果当前打开的是别的场景且有未保存的改动，拒绝执行（切场景会丢掉那些改动）。
/// CombatConfig.asset 不存在时按代码默认值新建；已存在就原样使用，不覆盖。
/// </summary>
public static class BakeNav
{
    const string ScenePath = "Assets/Scenes/Bootstrap.unity";
    const string LevelPath = "Assets/Data/LevelConfig.asset";
    const string CombatPath = "Assets/Data/CombatConfig.asset";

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
        var level = AssetDatabase.LoadAssetAtPath<LevelConfig>(LevelPath);
        if (level == null) return "FAIL: LevelConfig.asset not found";

        bool createdCombat = false;
        var combat = AssetDatabase.LoadAssetAtPath<CombatConfig>(CombatPath);
        if (combat == null)
        {
            combat = ScriptableObject.CreateInstance<CombatConfig>();
            AssetDatabase.CreateAsset(combat, CombatPath);
            AssetDatabase.SaveAssets();
            createdCombat = true;
        }

        var sb = go.GetComponent<SceneBuilder>();
        sb.SetConfig(level);
        sb.SetCombatConfig(combat);
        // 画面基线：有就挂上，没有就不生成 Volume（Look.Apply 负责生成，这里不替它建）
        var look = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.VolumeProfile>(AssetRefs.LookProfilePath);
        sb.SetLook(look);
        // 美术替换表：用户在 Inspector 里填。没有就建一张空的（空表 = 全是灰盒），已有的不动
        var art = AssetDatabase.LoadAssetAtPath<ArtSet>(AssetRefs.ArtSetPath);
        if (art == null)
        {
            art = ScriptableObject.CreateInstance<ArtSet>();
            AssetDatabase.CreateAsset(art, AssetRefs.ArtSetPath);
            AssetDatabase.SaveAssets();
        }
        sb.SetArt(art);
        int artEntries = 0;
        foreach (var e in art.entries)
            if (e != null && e.prefab != null) artEntries++;
        sb.Build(true);
        EditorUtility.SetDirty(sb);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.Refresh();

        var gen = GameObject.Find("Generated");
        // Refresh 会把刚存的 NavMesh.asset 重新导入一遍，场景里已经加载的那份导航数据跟着失效（查出来是 0 个三角形，
        // 要等下次打开场景才恢复）。这里重新挂一次，后面的 CheckLayout / 进 Play 才用得上
        var surface = gen != null ? gen.GetComponent<Unity.AI.Navigation.NavMeshSurface>() : null;
        if (surface != null) { surface.RemoveData(); surface.AddData(); }
        var tri = NavMesh.CalculateTriangulation();
        return $"gen={(gen != null)} children={(gen != null ? gen.transform.childCount : -1)} " +
               $"navVerts={tri.vertices.Length} navTris={tri.indices.Length / 3} sceneRoots={scene.rootCount} " +
               $"combatConfig={(createdCombat ? "created" : "existing")} look={(look != null ? "attached" : "MISSING (run Look.Apply)")} artEntries={artEntries}";
    }
}
