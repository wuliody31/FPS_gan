using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class FinalCheck
{
    public static string Run()
    {
        EditorPrefs.SetBool("FPSGan.DevSelfTest", false);
        var rp = GraphicsSettings.defaultRenderPipeline;
        var qrp = QualitySettings.renderPipeline;
        return $"selfTestEnabled={EditorPrefs.GetBool("FPSGan.DevSelfTest", true)} " +
               $"autoplayEnabled={EditorPrefs.GetBool("FPSGan.AutoPlayBot.Enabled", false)} " +
               $"defaultRP={(rp != null ? rp.name : "null")} qualityLevel={QualitySettings.names[QualitySettings.GetQualityLevel()]} " +
               $"qualityRP={(qrp != null ? qrp.name : "null")} playing={EditorApplication.isPlaying} " +
               $"scene={UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().path} dirty={UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().isDirty}";
    }
}
