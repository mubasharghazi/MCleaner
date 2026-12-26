using System.Diagnostics;
using System.Globalization;
using System.Xml.Linq;
using MCleaner.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace MCleaner.Views;

// Automatic history cleaner for Chrome, Edge and Brave. Only the file named exactly "History"
// in Default / Profile N is ever removed. Opt-in per browser, kept in its own small file.
internal sealed partial class BrowserCare : UserControl
{
    private const string TaskName = "MCleaner Browser History Cleanup";

    private sealed record Browser(string Key, string Name, string Process, string[] Root, string? SettingsAddress);

    private static readonly Browser[] Browsers =
    [
        // Chrome has no native "clear history on exit" setting, so there is no address for it
        new("chrome", "Google Chrome", "chrome", ["Google", "Chrome", "User Data"], null),
        new("edge", "Microsoft Edge", "msedge", ["Microsoft", "Edge", "User Data"], "edge://settings/clearBrowsingDataOnClose"),
        new("brave", "Brave", "brave", ["BraveSoftware", "Brave-Browser", "User Data"], "brave://settings/clearBrowserData"),
    ];

    private sealed record Target(Browser Browser, string Profile, string Path, long Size, DateTime Modified);
    private sealed record Plan(List<Target> Targets, List<string> Skipped);
    private sealed record Outcome(int Removed, long Bytes, List<string> Skipped);
    private sealed record Config(HashSet<string> Enabled, TimeSpan? Time);

    private static string DataDir => AppSettings.IsPortable
        ? AppContext.BaseDirectory
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MCleaner");

    private static string ConfigFile => Path.Combine(DataDir, "browser-history.txt");

    private readonly Dictionary<string, CheckBox> _optIns = [];
    private readonly TimePicker _time = new() { Header = "Daily cleanup time", ClockIdentifier = "24HourClock" };
    private readonly TextBlock _schedule = Text("Schedule status: not checked yet.");
    private readonly TextBlock _summary = Text("");
    private bool _busy;

    public BrowserCare()
    {
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(new TextBlock { Text = "Automatic history cleaner", FontSize = 18, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        panel.Children.Add(Text("Opt in per browser. Removes the History database (visits, search terms and download list) " +
            "from the Default and Profile N folders of closed browsers. Passwords, bookmarks, cookies and sessions are not touched. " +
            "Global exclusions apply. Browser sync may restore history. Press Schedule daily to save a new selection, or Disable to stop the existing task."));

        foreach (var browser in Browsers)
        {
            var box = new CheckBox { Content = $"Clean {browser.Name} history" };

            _optIns[browser.Key] = box;
            panel.Children.Add(box);
        }

        panel.Children.Add(Button("Preview and clean now…", "Preview history files, then confirm removal", PreviewAsync));

        AutomationProperties.SetName(_time, "Daily history cleanup time");
        panel.Children.Add(_time);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        actions.Children.Add(Button("Schedule daily", "Create or update the daily history cleanup task", EnableScheduleAsync));
        actions.Children.Add(Button("Disable", "Remove the daily history cleanup task", DisableScheduleAsync));
        actions.Children.Add(Button("Check status", "Check the daily history cleanup task", RefreshStatusAsync));
        panel.Children.Add(actions);
        panel.Children.Add(_schedule);

        panel.Children.Add(Text("Built-in alternative: paste an address into that browser to set up clearing on exit " +
            "(in Brave, use the On exit tab). Chrome has no equivalent setting for history."));
        var links = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var browser in Browsers.Where(b => b.SettingsAddress is not null))
            links.Children.Add(Button($"Copy {browser.Name} address", $"Copy the {browser.Name} clear on exit settings address", () =>
            {
                var data = new DataPackage();
                data.SetText(browser.SettingsAddress!);
                Clipboard.SetContent(data);
                _summary.Text = $"Copied {browser.SettingsAddress}";
                return Task.CompletedTask;
            }));
        panel.Children.Add(links);

        AutomationProperties.SetLiveSetting(_summary, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
        panel.Children.Add(_summary);

        Content = panel;
        IsEnabled = false;   // until the saved choices are shown, so they can't be overwritten
        Loaded += async (_, _) => await LoadAsync();
    }

    // Entry point for /HISTORYONLY. No UI; the caller exits afterwards.
    public static async Task RunScheduledAsync()
    {
        if (AppSettings.LoadFailed) { Environment.ExitCode = 1; return; }
        string line;
        try
        {
            var outcome = await Task.Run(() =>
            {
                var plan = BuildPlan(LoadConfig().Enabled);
                var result = Delete(plan.Targets);
                result.Skipped.InsertRange(0, plan.Skipped);
                return result;
            });
            // counts only; no user paths in scheduled logs
            line = $"removed {outcome.Removed} History file(s), {Size(outcome.Bytes)}, {outcome.Skipped.Count} skipped";
        }
        catch (Exception ex)
        {
            Environment.ExitCode = 1;
            line = $"failed: {ex.GetType().Name}";
        }

        if (!AppSettings.Instance.CleanHistoryEnabled) return;
        try
        {
            Directory.CreateDirectory(DataDir);
            await File.AppendAllTextAsync(Path.Combine(DataDir, "history-auto.log"),
                $"[{DateTime.Now:yyyy-MM-dd HH:mm}] /HISTORYONLY {line}{Environment.NewLine}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"History cleanup log could not be written: {ex.Message}");
        }
    }

    // --- UI actions -------------------------------------------------

    private async Task LoadAsync()
    {
        try
        {
            var config = LoadConfig();
            foreach (var (key, box) in _optIns) box.IsChecked = config.Enabled.Contains(key);
            _time.SelectedTime = config.Time;
        }
        catch (Exception ex) { _summary.Text = $"Could not read saved choices: {ex.Message}"; }
        IsEnabled = true;
        await RefreshStatusAsync();
    }

    private HashSet<string> Chosen() => _optIns.Where(p => p.Value.IsChecked == true).Select(p => p.Key).ToHashSet();

    private bool SaveChoices(HashSet<string> approved, TimeSpan time)
    {
        try
        {
            Directory.CreateDirectory(DataDir);
            var lines = approved.ToList();
            lines.Add("time=" + time.ToString(@"hh\:mm", CultureInfo.InvariantCulture));
            var temp = ConfigFile + ".tmp";
            File.WriteAllLines(temp, lines);
            File.Move(temp, ConfigFile, overwrite: true);
            return true;
        }
        catch (Exception ex)
        {
            _summary.Text = $"Could not save your choices: {ex.Message}";
            return false;
        }
    }

    private async Task PreviewAsync()
    {
        var chosen = Chosen();
        if (chosen.Count == 0) { _summary.Text = "Select at least one browser first."; return; }

        var plan = await Task.Run(() => BuildPlan(chosen));
        if (plan.Targets.Count == 0)
        {
            _summary.Text = Lines(["Nothing to clean.", .. plan.Skipped]);
            return;
        }

        var list = Lines([.. plan.Targets.Select(t => $"{t.Browser.Name} · {t.Profile} · {Size(t.Size)}\n{t.Path}"), .. plan.Skipped]);
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Title = $"Delete {plan.Targets.Count} history database(s)?",
            Content = new ScrollViewer
            {
                MaxHeight = 280,
                Content = new TextBlock { Text = list, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true }
            },
            PrimaryButtonText = "Delete history",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary) { _summary.Text = "Cancelled. Nothing was deleted."; return; }

        var outcome = await Task.Run(() => Delete(plan.Targets));
        _summary.Text = Lines([$"Removed {outcome.Removed} History file(s), {Size(outcome.Bytes)}.", .. plan.Skipped, .. outcome.Skipped]);
    }

    private async Task EnableScheduleAsync()
    {
        if (Chosen().Count == 0) { _summary.Text = "Select at least one browser first."; return; }
        if (_time.SelectedTime is not { } time) { _summary.Text = "Choose a cleanup time first."; return; }
        var approved = Chosen();
        var confirm = new ContentDialog { XamlRoot = XamlRoot, Title = "Enable permanent daily deletion?",
            Content = $"At {time:hh\\:mm}, delete local history, search terms and download lists for closed browsers: {string.Join(", ", approved)}. This runs without another prompt. Changing the checkboxes alone does not update an existing task.",
            PrimaryButtonText = "Schedule deletion", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Close };
        if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;

        var exe = AppPaths.ExePath;
        if (string.IsNullOrWhiteSpace(exe)) { _summary.Text = "Could not find the MCleaner executable."; return; }

        var at = time.ToString(@"hh\:mm", CultureInfo.InvariantCulture);
        var result = await RunSchtasksAsync("/Create", "/TN", TaskName, "/TR", $"\"{exe}\" /HISTORYONLY", "/SC", "DAILY", "/ST", at, "/F");
        if (result.ExitCode == 0 && !SaveChoices(approved, time))
        {
            await RunSchtasksAsync("/Delete", "/TN", TaskName, "/F");
            await RefreshStatusAsync();
            return;
        }
        _summary.Text = result.ExitCode == 0 ? "Daily history cleanup scheduled." : $"Scheduling failed: {result.Output}";
        await RefreshStatusAsync();
    }

    private async Task DisableScheduleAsync()
    {
        if ((await RunSchtasksAsync("/Query", "/TN", TaskName)).ExitCode != 0)
            _summary.Text = "No history cleanup task was found to remove.";
        else
        {
            var result = await RunSchtasksAsync("/Delete", "/TN", TaskName, "/F");
            _summary.Text = result.ExitCode == 0 ? "Daily history cleanup disabled." : $"Could not disable: {result.Output}";
        }
        await RefreshStatusAsync();
    }

    private async Task RefreshStatusAsync()
    {
        // XML output is the same on every Windows display language
        var result = await RunSchtasksAsync("/Query", "/TN", TaskName, "/XML");
        if (result.ExitCode != 0) { _schedule.Text = "Schedule status: no task found."; return; }

        try
        {
            var xml = XDocument.Parse(result.Output);
            var disabled = xml.Descendants().Any(e => e.Name.LocalName == "Enabled" && e.Value == "false");
            var start = xml.Descendants().FirstOrDefault(e => e.Name.LocalName == "StartBoundary")?.Value;
            var at = DateTimeOffset.TryParse(start, CultureInfo.InvariantCulture, DateTimeStyles.None, out var when)
                ? $" daily at {when:HH:mm}" : "";
            _schedule.Text = disabled
                ? $"Schedule status: task exists{at} but is disabled in Task Scheduler."
                : $"Schedule status: enabled{at}.";
        }
        catch (System.Xml.XmlException) { _schedule.Text = "Schedule status: task exists, details unavailable."; }
    }

    // --- Cleanup ----------------------------------------------------

    private static Config LoadConfig()
    {
        var enabled = new HashSet<string>();
        TimeSpan? time = null;
        if (!File.Exists(ConfigFile)) return new(enabled, time);

        foreach (var line in File.ReadAllLines(ConfigFile))
        {
            if (Browsers.Any(b => b.Key == line)) enabled.Add(line);
            else if (line.StartsWith("time=", StringComparison.Ordinal) &&
                     TimeSpan.TryParseExact(line[5..], @"hh\:mm", CultureInfo.InvariantCulture, out var parsed))
                time = parsed;
        }
        return new(enabled, time);
    }

    private static Plan BuildPlan(HashSet<string> enabled)
    {
        if (AppSettings.LoadFailed) throw new InvalidOperationException("Settings unreadable. Repair exclusions before cleaning.");
        var plan = new Plan([], []);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(local)) return plan;
        var cleaner = new CleaningService(new CleanerHost());

        foreach (var browser in Browsers.Where(b => enabled.Contains(b.Key)))
        {
            try
            {
                var root = Path.Combine([local, .. browser.Root]);
                if (!Directory.Exists(root)) continue;
                if (IsRunning(browser)) { plan.Skipped.Add($"{browser.Name}: skipped, still running (check background processes)."); continue; }

                foreach (var folder in Directory.EnumerateDirectories(root))
                {
                    var profile = Path.GetFileName(folder);
                    if (!IsProfile(profile)) continue;
                    var path = Path.Combine(folder, "History");
                    if (!File.Exists(path)) continue;

                    var reason = SkipReason(path, cleaner);
                    if (reason is null) plan.Targets.Add(new(browser, profile, path, new FileInfo(path).Length, File.GetLastWriteTimeUtc(path)));
                    else plan.Skipped.Add($"{browser.Name} · {profile}: skipped, {reason}.");
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                plan.Skipped.Add($"{browser.Name}: skipped, {ex.Message}");
            }
        }
        return plan;
    }

    private static Outcome Delete(List<Target> targets)
    {
        var cleaner = new CleaningService(new CleanerHost());
        var skipped = new List<string>();
        var removed = 0;
        long bytes = 0;

        foreach (var target in targets)
        {
            var label = $"{target.Browser.Name} · {target.Profile}";
            try
            {
                if (!File.Exists(target.Path)) continue;
                var reason = IsRunning(target.Browser) ? "browser is running" : SkipReason(target.Path, cleaner);
                if (reason is not null) { skipped.Add($"{label}: skipped, {reason}."); continue; }

                if (new FileInfo(target.Path).Length != target.Size || File.GetLastWriteTimeUtc(target.Path) != target.Modified)
                { skipped.Add($"{label}: changed since preview. Scan again."); continue; }
                long size;
                // exclusive handle: fails if anything has the database open, and nothing can open it until it's gone
                using (var file = new FileStream(target.Path, FileMode.Open, FileAccess.Read, FileShare.None, 1, FileOptions.DeleteOnClose))
                    size = file.Length;
                removed++;
                bytes += size;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                skipped.Add($"{label}: skipped, file is locked or inaccessible.");
            }
        }
        return new(removed, bytes, skipped);
    }

    private static string? SkipReason(string path, CleaningService cleaner)
    {
        if (cleaner.IsFileProtected(path)) return "protected by your exclusions";

        for (var current = path; !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                return "path contains a link or junction";

        // a non-empty journal / WAL means unfinished writes; an empty one is normal after a clean exit
        foreach (var suffix in new[] { "-journal", "-wal", "-shm" })
        {
            var sidecar = new FileInfo(path + suffix);
            if (sidecar.Exists && sidecar.Length > 0)
                return "database has pending changes (open and close the browser, then retry)";
        }
        return null;
    }

    private static bool IsProfile(string name) =>
        name.Equals("Default", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase) && name.Length > 8 && name[8..].All(char.IsAsciiDigit);

    private static bool IsRunning(Browser browser)
    {
        var processes = Process.GetProcessesByName(browser.Process);
        foreach (var process in processes) process.Dispose();
        return processes.Length > 0;
    }

    private static async Task<(int ExitCode, string Output)> RunSchtasksAsync(params string[] args)
    {
        try
        {
            var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"))
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            foreach (var arg in args) info.ArgumentList.Add(arg);

            using var process = Process.Start(info);
            if (process is null) return (-1, "Task Scheduler could not be started.");
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            var code = process.ExitCode;
            return (code, (code == 0 ? await output : await output + await error).Trim());
        }
        catch (Exception ex) { return (-1, ex.Message); }
    }

    // --- Helpers ----------------------------------------------------

    private Button Button(string label, string accessibleName, Func<Task> action)
    {
        var button = new Button { Content = label };
        AutomationProperties.SetName(button, accessibleName);
        button.Click += async (_, _) =>
        {
            if (_busy) return;
            _busy = true;
            try { await action(); }
            catch (Exception ex) { _summary.Text = $"Action failed: {ex.Message}"; }
            finally { _busy = false; }
        };
        return button;
    }

    private static TextBlock Text(string value) => new() { Text = value, TextWrapping = TextWrapping.Wrap };

    private static string Lines(IEnumerable<string> lines) => string.Join("\n", lines);

    private static string Size(long bytes) => MCleaner.Models.ScanResult.FormatBytes(bytes);
}
