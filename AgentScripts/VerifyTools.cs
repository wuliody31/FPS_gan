using System.Linq;
public static class VerifyTools
{
    public static string All()
    {
        var asms = System.AppDomain.CurrentDomain.GetAssemblies();
        string Find(string n) => asms.Any(a => a.GetType(n) != null) ? "OK" : "MISSING";
        return $"ScreenshotTool={Find("FPSGan.ScreenshotTool")}; " +
               $"AutoPlayBot={Find("FPSGan.AutoPlayBot")}; " +
               $"BuildScript={Find("FPSGan.Editor.BuildScript")}";
    }
}
