namespace FPSGan.Core
{
    /// <summary>
    /// 开发期开关。存 EditorPrefs，所以进 Play Mode（域重载）不会丢；打包后一律为 false。
    /// </summary>
    public static class DevFlags
    {
        public const string AutoPlayKey = "FPSGan.AutoPlayBot.Enabled";
        public const string SelfTestKey = "FPSGan.DevSelfTest";
        public const string MuteKey = "FPSGan.MuteAudio";

        public static bool AutoPlay
        {
            get => Get(AutoPlayKey);
            set => Set(AutoPlayKey, value);
        }

        public static bool SelfTest
        {
            get => Get(SelfTestKey);
            set => Set(SelfTestKey, value);
        }

        /// <summary>静音（占位音效是程序合成的，嫌吵可以关）。</summary>
        public static bool MuteAudio
        {
            get => Get(MuteKey);
            set => Set(MuteKey, value);
        }

        /// <summary>有自动化在驱动游戏：不锁鼠标、不读鼠标视角，免得抢走正在用电脑的人的光标。</summary>
        public static bool Automated => AutoPlay || SelfTest;

        static bool Get(string key)
        {
#if UNITY_EDITOR
            return UnityEditor.EditorPrefs.GetBool(key, false);
#else
            return false;
#endif
        }

        static void Set(string key, bool value)
        {
#if UNITY_EDITOR
            UnityEditor.EditorPrefs.SetBool(key, value);
#endif
        }
    }
}
