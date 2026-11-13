using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using FPSGan.Core;

public static class Scaffold
{
    const string ScenePath = "Assets/Scenes/Bootstrap.unity";
    const string DataDir = "Assets/Data";
    const string ConfigPath = "Assets/Data/LevelConfig.asset";

    public static string Create()
    {
        Directory.CreateDirectory(DataDir);
        Directory.CreateDirectory("Assets/Scenes");

        // ---- LevelConfig 数据（示意布局，用户可在 Inspector 调）----
        var cfg = AssetDatabase.LoadAssetAtPath<LevelConfig>(ConfigPath);
        if (cfg == null)
        {
            cfg = ScriptableObject.CreateInstance<LevelConfig>();
            AssetDatabase.CreateAsset(cfg, ConfigPath);
        }

        cfg.playerSpawn = new Vector3(0, 0, -80);
        cfg.relays = new[]
        {
            new LevelConfig.RelayDef { id = "A", position = new Vector3(0, 0, -10), fixedFirst = true },
            new LevelConfig.RelayDef { id = "B", position = new Vector3(60, 0, -20) },
            new LevelConfig.RelayDef { id = "C", position = new Vector3(0, 0, 60) },
        };
        cfg.exfilBeacon = new Vector3(0, 0, 90);
        cfg.landingPad = new Vector3(0, 0, 115);
        cfg.defenseEntrances = new[]
        {
            new LevelConfig.PointDef { label = "West", position = new Vector3(-18, 0, 90) },
            new LevelConfig.PointDef { label = "North", position = new Vector3(0, 0, 100) },
            new LevelConfig.PointDef { label = "East", position = new Vector3(18, 0, 90) },
        };
        cfg.enemySpawnPoints = new[]
        {
            new LevelConfig.PointDef { label = "S1", position = new Vector3(-15, 0, -50) },
            new LevelConfig.PointDef { label = "S2", position = new Vector3(15, 0, -50) },
            new LevelConfig.PointDef { label = "A1", position = new Vector3(-25, 0, -5) },
            new LevelConfig.PointDef { label = "A2", position = new Vector3(25, 0, -5) },
            new LevelConfig.PointDef { label = "B1", position = new Vector3(50, 0, -35) },
            new LevelConfig.PointDef { label = "B2", position = new Vector3(50, 0, -5) },
            new LevelConfig.PointDef { label = "C1", position = new Vector3(-20, 0, 55) },
            new LevelConfig.PointDef { label = "C2", position = new Vector3(20, 0, 55) },
            new LevelConfig.PointDef { label = "D1", position = new Vector3(-20, 0, 75) },
            new LevelConfig.PointDef { label = "D2", position = new Vector3(20, 0, 75) },
        };
        cfg.supplyPoints = new[]
        {
            new LevelConfig.PointDef { label = "A", position = new Vector3(10, 0, -10) },
            new LevelConfig.PointDef { label = "Corridor", position = new Vector3(30, 0, 20) },
            new LevelConfig.PointDef { label = "B", position = new Vector3(60, 0, -35) },
            new LevelConfig.PointDef { label = "C1", position = new Vector3(-8, 0, 60) },
            new LevelConfig.PointDef { label = "C2", position = new Vector3(8, 0, 60) },
            new LevelConfig.PointDef { label = "Dock", position = new Vector3(0, 0, 85) },
        };
        cfg.barrelPoints = new[]
        {
            new LevelConfig.PointDef { label = "A1", position = new Vector3(-5, 0, -18) },
            new LevelConfig.PointDef { label = "A2", position = new Vector3(6, 0, 2) },
            new LevelConfig.PointDef { label = "A3", position = new Vector3(-8, 0, 5) },
            new LevelConfig.PointDef { label = "B1", position = new Vector3(55, 0, -15) },
            new LevelConfig.PointDef { label = "C1", position = new Vector3(-10, 0, 68) },
        };
        cfg.lights = new[]
        {
            new LevelConfig.LightDef { label = "SpawnWarm", position = new Vector3(0, 0, -80), blackoutable = true, range = 18, intensity = 400, color = new Color(1f, 0.75f, 0.5f) },
            new LevelConfig.LightDef { label = "AWarm", position = new Vector3(-10, 0, -10), blackoutable = true, range = 20, intensity = 400, color = new Color(1f, 0.7f, 0.45f) },
            new LevelConfig.LightDef { label = "AEmergency", position = new Vector3(10, 0, -10), blackoutable = false, range = 10, intensity = 80, color = new Color(1f, 0.15f, 0.1f) },
            new LevelConfig.LightDef { label = "BCool", position = new Vector3(60, 0, -20), blackoutable = true, range = 20, intensity = 350, color = new Color(0.6f, 0.75f, 1f) },
            new LevelConfig.LightDef { label = "CEmergency", position = new Vector3(-8, 0, 60), blackoutable = false, range = 12, intensity = 80, color = new Color(1f, 0.15f, 0.1f) },
            new LevelConfig.LightDef { label = "Exfil", position = new Vector3(0, 0, 90), blackoutable = false, range = 25, intensity = 500, color = new Color(1f, 0.95f, 0.85f) },
        };
        cfg.patrolRoutes = new[]
        {
            new LevelConfig.PatrolRoute { label = "Intro1", waypoints = new[] { new Vector3(-12, 0, -60), new Vector3(-12, 0, -40) } },
            new LevelConfig.PatrolRoute { label = "Intro2", waypoints = new[] { new Vector3(12, 0, -62), new Vector3(12, 0, -42) } },
            new LevelConfig.PatrolRoute { label = "A1", waypoints = new[] { new Vector3(-25, 0, -10), new Vector3(25, 0, -10) } },
        };
        cfg.airWaypoints = new[]
        {
            new Vector3(0, 8, -60), new Vector3(-20, 8, -20), new Vector3(20, 8, 20), new Vector3(0, 8, 60),
        };

        EditorUtility.SetDirty(cfg);
        AssetDatabase.SaveAssets();

        // ---- Bootstrap 场景（新建空场景，不碰 OutdoorsScene）----
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var root = new GameObject("SceneBuilder");
        var gs = root.AddComponent<GameState>();
        var sb = root.AddComponent<SceneBuilder>();
        sb.SetConfig(cfg);
        sb.Build(true);
        EditorSceneManager.SaveScene(scene, ScenePath);

        // ---- 注册到 Build Settings ----
        var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        if (!scenes.Exists(s => s.path == ScenePath))
        {
            scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        AssetDatabase.Refresh();
        return $"OK scene={ScenePath} config={ConfigPath} relays={cfg.relays.Length} lights={cfg.lights.Length}";
    }
}
