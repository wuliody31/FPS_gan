using System.Collections.Generic;
using System.IO;
using System.Linq;
using FPSGan.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

/// <summary>
/// 角色 / 武器模型的近景截图（和 ArtShots 的固定机位互补：那边看环境，这边看场景里的角色长什么样）。
///   script run --file AgentScripts/CharShots.cs --entry CharShots.Run --args '["Temp/art/ingame", "v2"]'
///   → <目录>/<前缀>_<谁>_<机位>.png（1280 × 720）
/// 编辑模式下跑。每种角色取场景里的第一只，拍两遍：scene = 只有场景自己的光（玩家实际看到的亮度），
/// lit = 另加一盏临时的平行光（看清模型本身，这盏灯拍完就删）。第一人称的枪从玩家相机的位置拍。
/// </summary>
public static class CharShots
{
    public static string Run(string dir, string prefix)
    {
        if (EditorApplication.isPlaying) return "REFUSED: editor is in Play Mode";
        Directory.CreateDirectory(dir);
        const int W = 1280, H = 720;

        var go = new GameObject("__CharShots") { hideFlags = HideFlags.HideAndDontSave };
        var cam = go.AddComponent<Camera>();
        var hd = go.AddComponent<HDAdditionalCameraData>();
        hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        cam.nearClipPlane = 0.03f;
        cam.farClipPlane = 1000f;
        var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        cam.targetTexture = rt;

        var lampGo = new GameObject("__CharShotsLamp") { hideFlags = HideFlags.HideAndDontSave };
        var lamp = lampGo.AddComponent<Light>();
        lamp.type = LightType.Directional;
        lamp.shadows = LightShadows.None;
        lamp.color = new Color(1f, 0.97f, 0.92f);
        lampGo.AddComponent<HDAdditionalLightData>();
        lamp.intensity = 2.5f; // 勒克斯；固定曝光 EV -0.3 下这已经是"打了灯"
        lampGo.SetActive(false);

        var done = new List<string>();
        void Snap(string name)
        {
            for (int i = 0; i < 4; i++) cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(Path.Combine(dir, $"{prefix}_{name}.png"), tex.EncodeToPNG());
            done.Add(name);
        }

        try
        {
            var subjects = new List<(string name, Transform t, float height, float dist)>();
            void First<T>(string name, float height, float dist) where T : Component
            {
                var x = Object.FindObjectsByType<T>(FindObjectsInactive.Exclude, FindObjectsSortMode.InstanceID).OrderBy(c => c.name).FirstOrDefault();
                if (x != null) subjects.Add((name, x.transform, height, dist));
            }
            First<FPSGan.AI.DogAI>("dog", 0.5f, 2.6f);
            First<FPSGan.AI.GunnerAI>("gunner", 0.95f, 3.6f);
            First<FPSGan.AI.EliteAI>("elite", 1.6f, 8.5f);   // 3.2 m 高：退远一点才拍得全
            First<FPSGan.AI.DroneAI>("drone", 0f, 2.2f);
            First<FPSGan.Squad.SquadMate>("mate", 0.95f, 3.6f);

            foreach (var s in subjects)
            {
                // 角色的"脚下"：逻辑根的碰撞体底面（狗的根在身体中心，不在地上）
                var col = s.t.GetComponent<Collider>();
                Vector3 feet = col != null ? new Vector3(s.t.position.x, col.bounds.min.y, s.t.position.z) : s.t.position;
                Vector3 target = feet + Vector3.up * s.height;
                if (s.name == "drone") target = s.t.position;
                var views = new (string n, float yaw, float pitch)[] { ("front34", 30f, 8f), ("side", 90f, 4f), ("back34", 150f, 12f), ("front", 0f, 2f) };
                foreach (var v in views)
                {
                    // yaw 0 = 站在它正前方看它
                    Vector3 away = Quaternion.AngleAxis(v.yaw, Vector3.up) * s.t.forward;
                    Vector3 eye = target + away * s.dist * Mathf.Cos(v.pitch * Mathf.Deg2Rad) + Vector3.up * s.dist * Mathf.Sin(v.pitch * Mathf.Deg2Rad);
                    go.transform.position = eye;
                    go.transform.rotation = Quaternion.LookRotation(target - eye, Vector3.up);
                    cam.fieldOfView = 40f;
                    lampGo.transform.rotation = Quaternion.LookRotation((target - eye).normalized + Vector3.down * 0.6f + go.transform.right * 0.5f);
                    lampGo.SetActive(true);
                    Snap($"{s.name}_{v.n}_lit");
                    lampGo.SetActive(false);
                    if (v.n == "front34") Snap($"{s.name}_{v.n}_scene");
                }
            }

            // 第一人称：从玩家相机拍（和游戏里同一个视角）
            var main = Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).FirstOrDefault(c => c != cam && c.CompareTag("MainCamera"));
            if (main != null)
            {
                go.transform.SetPositionAndRotation(main.transform.position, main.transform.rotation);
                cam.fieldOfView = main.fieldOfView;
                Snap("view_scene");
                lampGo.transform.rotation = Quaternion.LookRotation(main.transform.forward + Vector3.down * 0.7f + main.transform.right * 0.4f);
                lampGo.SetActive(true);
                Snap("view_lit");
                lampGo.SetActive(false);
            }
        }
        finally
        {
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(go);
            Object.DestroyImmediate(lampGo);
        }
        return $"shots={done.Count} -> {dir}/{prefix}_*.png [{string.Join(", ", done)}]";
    }

    /// <summary>
    /// 开镜的画面：把枪模摆到 Weapon.viewAdsPosition、相机用开镜的视野（CombatConfig.player.adsFov），从玩家相机拍，拍完摆回去。
    ///   script run --file AgentScripts/CharShots.cs --entry CharShots.Ads --args '["Temp/art/ingame", "v5"]'   → <前缀>_ads_scene.png / _ads_lit.png
    /// 改了第一人称的枪之后跑它：瞄准线（屏幕正中）周围不许有东西挡着。
    /// </summary>
    public static string Ads(string dir, string prefix)
    {
        if (EditorApplication.isPlaying) return "REFUSED: editor is in Play Mode";
        Directory.CreateDirectory(dir);
        var weapon = Object.FindObjectsByType<FPSGan.Gameplay.Weapon>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).FirstOrDefault();
        if (weapon == null || weapon.viewModel == null || weapon.cam == null) return "no Weapon / viewModel / cam in the scene";
        const int W = 1280, H = 720;
        var go = new GameObject("__AdsShot") { hideFlags = HideFlags.HideAndDontSave };
        var cam = go.AddComponent<Camera>();
        var hd = go.AddComponent<HDAdditionalCameraData>();
        hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        cam.nearClipPlane = weapon.cam.nearClipPlane;
        cam.farClipPlane = 1000f;
        float fov = weapon.config != null ? weapon.config.player.adsFov : 33f;
        cam.fieldOfView = fov;
        go.transform.SetPositionAndRotation(weapon.cam.transform.position, weapon.cam.transform.rotation);
        var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        cam.targetTexture = rt;
        var lampGo = new GameObject("__AdsShotLamp") { hideFlags = HideFlags.HideAndDontSave };
        var lamp = lampGo.AddComponent<Light>();
        lamp.type = LightType.Directional;
        lamp.shadows = LightShadows.None;
        lampGo.AddComponent<HDAdditionalLightData>();
        lamp.intensity = 2.5f;
        lampGo.transform.rotation = Quaternion.LookRotation(weapon.cam.transform.forward + Vector3.down * 0.7f + weapon.cam.transform.right * 0.4f);
        Vector3 hip = weapon.viewModel.localPosition;
        try
        {
            weapon.viewModel.localPosition = weapon.viewAdsPosition;
            foreach (var (name, lit) in new[] { ("scene", false), ("lit", true) })
            {
                lampGo.SetActive(lit);
                for (int i = 0; i < 4; i++) cam.Render();
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(Path.Combine(dir, $"{prefix}_ads_{name}.png"), tex.EncodeToPNG());
            }
        }
        finally
        {
            weapon.viewModel.localPosition = hip;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(go);
            Object.DestroyImmediate(lampGo);
        }
        return $"ads shots -> {dir}/{prefix}_ads_*.png fov={fov} adsPos={weapon.viewAdsPosition} near={weapon.cam.nearClipPlane}";
    }
}
