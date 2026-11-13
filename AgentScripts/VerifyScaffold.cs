using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
public static class VerifyScaffold
{
    public static string All()
    {
        var scene = EditorSceneManager.GetActiveScene();
        var root = GameObject.Find("SceneBuilder");
        var generated = GameObject.Find("Generated");
        var children = generated != null ? generated.transform.Cast<Transform>().Select(t => t.name).ToArray() : new string[0];
        var tri = NavMesh.CalculateTriangulation();
        var agent = root != null ? root.GetComponent<FPSGan.Core.SceneBuilder>() : null;
        var cfg = agent != null ? agent.Config : null;
        return $"scene={scene.path}; SceneBuilder={(root != null)}; config={(cfg != null)}; " +
               $"generatedChildren=[{string.Join(",", children)}]; navMeshVerts={tri.vertices.Length}; navMeshTris={tri.indices.Length / 3}";
    }
}
