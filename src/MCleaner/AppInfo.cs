using System.Reflection;

namespace MCleaner;

public static class AppInfo
{
    public const bool IsInsider = AppChannel.IsInsider;

    public const string AppName = "MCleaner";
    public const string Edition = "Classic Pro";
    public const string MakerLine = "Made by MachXel Technologies";
    public const string CompanyName = "MachXel Technologies";
    public const string ShortDescription =
        "A fast, transparent Windows system cleaner with 4,100+ open rules. Inspect every file and registry key before anything is removed.";

    // Placeholder contact links — replace with your live MachXel Technologies URLs before public release.
    public const string WebsitePlaceholder = "https://machxel.example";
    public const string ContactEmailPlaceholder = "support@machxel.example";

    public static string VersionString
    {
        get
        {
            var ver = Assembly.GetExecutingAssembly().GetName().Version;
            return ver is null ? "1.1.0" : $"{ver.Major}.{ver.Minor}.{ver.Build}";
        }
    }

    public static string DisplayVersion =>
        IsInsider ? $"{VersionString} (Insider)" : VersionString;

    public static string InsiderSubtitle => IsInsider ? "Insider" : "";

    public static bool IsEleven => Environment.OSVersion.Version.Build >= 22000;
}
