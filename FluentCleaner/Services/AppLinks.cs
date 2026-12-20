namespace FluentCleaner.Services;

// External project URLs for MCleaner
public static class AppLinks
{
    public const string LatestRelease = "https://github.com/mubasharghazi/MCleaner/releases/latest";
    public const string Issues        = "https://github.com/mubasharghazi/MCleaner/issues";
    public const string Donate        = "https://github.com/mubasharghazi/MCleaner";
    public const string Faq           = "https://github.com/mubasharghazi/MCleaner#readme";
    public const string Site          = "https://github.com/mubasharghazi/MCleaner";
    public const string Upstream      = "https://github.com/builtbybel/FluentCleaner";

    public static string CreateUpdateUrl(string edition, string version) =>
        LatestRelease;

    public static async Task OpenAsync(string url)
    {
        await Windows.System.Launcher.LaunchUriAsync(new Uri(url));
    }
}
