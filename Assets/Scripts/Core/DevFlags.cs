namespace FPSGan.Core
{
    /// <summary>
    /// 开发期开关。
    /// 编辑器里存 EditorPrefs，所以进 Play Mode（域重载）不会丢。
    /// 打包后的程序默认全是 false；冒烟测试时用命令行参数打开（v0.9.5，美术管线）：
    ///   FPS_gan.exe -selftest            跑一遍自检，结果在 Player.log 里搜 [SELFTEST]
    ///   FPS_gan.exe -autoplay            bot 自动打一局，日志在 exe 旁边的 Autoplay/
    ///   -only relay,command              自检只跑点名的探针
    ///   -order BC                        bot 切 B、C 的顺序
    ///   -mute                            静音
    ///   -quitwhendone                    自检 / bot 跑完自己退出（自动化用）
    /// </summary>
    public static class DevFlags
    {
        public const string AutoPlayKey = "FPSGan.AutoPlayBot.Enabled";
        public const string SelfTestKey = "FPSGan.DevSelfTest";
        public const string MuteKey = "FPSGan.MuteAudio";

        public static bool AutoPlay
        {
            get => Get(AutoPlayKey, "-autoplay");
            set => Set(AutoPlayKey, value);
        }

        public static bool SelfTest
        {
            get => Get(SelfTestKey, "-selftest");
            set => Set(SelfTestKey, value);
        }

        /// <summary>静音（占位音效是程序合成的，嫌吵可以关）。</summary>
        public static bool MuteAudio
        {
            get => Get(MuteKey, "-mute");
            set => Set(MuteKey, value);
        }

        /// <summary>有自动化在驱动游戏：不锁鼠标、不读鼠标视角，免得抢走正在用电脑的人的光标。</summary>
        public static bool Automated => AutoPlay || SelfTest;

        /// <summary>自检 / bot 跑完之后程序自己退出。只在打包后的程序里有意义（编辑器里永远是 false）。</summary>
        public static bool QuitWhenDone
        {
            get
            {
#if UNITY_EDITOR
                return false;
#else
                return HasArg("-quitwhendone");
#endif
            }
        }

        public const string BotOrderKey = "FPSGan.AutoPlayBot.Order";
        public const string SelfTestOnlyKey = "FPSGan.DevSelfTest.Only";

        /// <summary>
        /// 自检只跑点名的几个探针（逗号分隔，名字见 DevSelfTest.Start，例如 "relay,command"）；留空 = 全跑。
        /// 调一个探针时用（整套要 5 分钟），用完改回空。
        /// </summary>
        public static string SelfTestOnly
        {
            get
            {
#if UNITY_EDITOR
                return UnityEditor.EditorPrefs.GetString(SelfTestOnlyKey, "");
#else
                return ArgValue("-only");
#endif
            }
        }

        /// <summary>bot 切 B、C 的顺序："BC" / "CB"；留空 = 哪个近先切哪个。验收要两种顺序都跑通（SPEC §13）。</summary>
        public static string BotOrder
        {
            get
            {
#if UNITY_EDITOR
                return UnityEditor.EditorPrefs.GetString(BotOrderKey, "");
#else
                return ArgValue("-order");
#endif
            }
        }

        static bool Get(string key, string arg)
        {
#if UNITY_EDITOR
            return UnityEditor.EditorPrefs.GetBool(key, false);
#else
            return HasArg(arg);
#endif
        }

        static void Set(string key, bool value)
        {
#if UNITY_EDITOR
            UnityEditor.EditorPrefs.SetBool(key, value);
#endif
        }

#if !UNITY_EDITOR
        static string[] args;

        static string[] Args => args ?? (args = System.Environment.GetCommandLineArgs());

        static bool HasArg(string name)
        {
            foreach (var a in Args)
                if (string.Equals(a, name, System.StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>"-name value" 里的 value；没有这个参数返回空串。</summary>
        static string ArgValue(string name)
        {
            var a = Args;
            for (int i = 0; i < a.Length - 1; i++)
                if (string.Equals(a[i], name, System.StringComparison.OrdinalIgnoreCase)) return a[i + 1];
            return "";
        }
#endif
    }
}
