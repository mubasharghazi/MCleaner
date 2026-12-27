using System.Diagnostics;
using MCleaner.Models;
using MCleaner.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace MCleaner.Views;

public sealed partial class ToolsPage : Page
{
    public ToolsPage()
    {
        InitializeComponent();

        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var downloads = Path.Combine(userProfile, "Downloads");
        LargePathBox.Text = Directory.Exists(downloads) ? downloads : userProfile;
        DupPathBox.Text = Directory.Exists(downloads) ? downloads : userProfile;
        DiskPathBox.Text = userProfile;

        Unloaded += (_, _) => _scan?.Cancel();
        ToolPicker.SelectedIndex = 0;
    }

    internal async Task VerifyPanelsAsync()
    {
        for (int i = 0; i < 6; i++)
        {
            ToolPicker.SelectedIndex = i;
            await Task.Delay(300);
            if (CareBody.Content is not UserControl control || !control.IsLoaded || control.ActualWidth <= 0 ||
                _tools.Count != i + 1 || CareScroll.Visibility != Visibility.Visible)
                throw new InvalidOperationException($"Tool panel {i} did not load");
        }
    }

    internal void OpenTool(string tag) => ToolPicker.SelectedItem = ToolPicker.Items.OfType<ComboBoxItem>().First(i => Equals(i.Tag, tag));

    private CancellationTokenSource? _scan;
    private void CancelScan_Click(object sender, RoutedEventArgs args) => _scan?.Cancel();
    private void SetScanControls(bool enabled)
    {
        ToolPicker.IsEnabled = LargePathBox.IsEnabled = LargeThresholdBox.IsEnabled = enabled;
        DupPathBox.IsEnabled = DiskPathBox.IsEnabled = enabled;
        StartLargeFiles.IsEnabled = StartDuplicates.IsEnabled = StartDisk.IsEnabled = enabled;
    }

    private async Task ScanFolderAsync(string folder, Func<CancellationToken, Task> work)
    {
        if (_scan != null) return;
        if (!Directory.Exists(folder)) { ToolStatusText.Text = "Choose an accessible folder first."; return; }
        using var source = new CancellationTokenSource();
        _scan = source;
        SetScanControls(false);
        CancelTool.Visibility = ToolSpinner.Visibility = Visibility.Visible;
        ToolSpinner.IsActive = true;
        try { await work(source.Token); }
        catch (OperationCanceledException) { ToolStatusText.Text = "Scan cancelled. No files changed."; }
        catch (Exception) { ToolStatusText.Text = "Scan failed. Check folder access and try again."; }
        finally
        {
            _scan = null;
            SetScanControls(true);
            ToolSpinner.IsActive = false;
            CancelTool.Visibility = ToolSpinner.Visibility = Visibility.Collapsed;
        }
    }

    private readonly Dictionary<string, UserControl> _tools = new();

    private void ToolChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ToolPicker.SelectedItem is not ComboBoxItem { Tag: string tab }) return;
        ToolStatusText.Text = "";
        CareScroll.Visibility = Visibility.Collapsed;
        if (tab is "Optimize" or "Cloud" or "Updates" or "Browser" or "Restore" or "Info")
        {
            if (!_tools.TryGetValue(tab, out var tool))
            {
                tool = tab switch
                {
                    "Cloud" => new CloudCare(), "Updates" => new UpdateCare(),
                    "Browser" => new BrowserCare(), "Restore" => new RestoreCare(),
                    _ => new MachineCare(tab == "Info", () => ToolPicker.SelectedIndex = 6)
                };
                _tools.Add(tab, tool);
            }
            CareBody.Content = tool;
            CareScroll.Visibility = Visibility.Visible;
            CareScroll.ChangeView(null, 0, null, true);
        }
        if (tab == "Startup") RefreshStartup();
        PanelStartup.Visibility    = tab == "Startup"    ? Visibility.Visible : Visibility.Collapsed;
        PanelLarge.Visibility      = tab == "Large"      ? Visibility.Visible : Visibility.Collapsed;
        PanelDuplicates.Visibility = tab == "Duplicates" ? Visibility.Visible : Visibility.Collapsed;
        PanelDisk.Visibility       = tab == "Disk"       ? Visibility.Visible : Visibility.Collapsed;
        PanelHistory.Visibility    = tab == "History"    ? Visibility.Visible : Visibility.Collapsed;

        if (tab == "History") RefreshHistory();
    }

    // --- Startup Manager ------------------------------------------------------

    private void RefreshStartup_Click(object sender, RoutedEventArgs e) => RefreshStartup();

    private void RefreshStartup()
    {
        var items = StartupManagerService.LoadAll();
        StartupList.ItemsSource = items;
        ToolStatusText.Text = $"{items.Count} startup entries detected";
    }

    private void ToggleStartup_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: StartupItem item }) return;
        if (StartupManagerService.Toggle(item))
        {
            RefreshStartup();
            ToolStatusText.Text = $"{item.Name} is now {item.StateLabel}";
        }
        else
        {
            ToolStatusText.Text = $"Could not toggle {item.Name} (try running as Administrator)";
        }
    }

    // --- Large File Finder ----------------------------------------------------

    private async void ScanLargeFiles_Click(object sender, RoutedEventArgs e)
    {
        var folder = LargePathBox.Text.Trim();
        long minMb = 50;
        if (LargeThresholdBox.SelectedItem is ComboBoxItem { Tag: string s } && long.TryParse(s, out var parsed))
            minMb = parsed;

        await ScanFolderAsync(folder, async ct =>
        {
            LargeFilesList.ItemsSource = null;
            ToolStatusText.Text = $"Scanning {folder} for files >= {minMb} MB…";
            var results = await Task.Run(() => DiskToolsService.FindLargeFiles([folder], minMb * 1024 * 1024, 100, ct), ct);
            ct.ThrowIfCancellationRequested();
            results.RemoveAll(x => FileSafety.Protected(x.FullPath));
            LargeFilesList.ItemsSource = results;
            ToolStatusText.Text = $"Found {results.Count} large file(s) ({ScanResult.FormatBytes(results.Sum(r => r.SizeBytes))})";
        });
    }

    private async void DeleteLargeFile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: LargeFileEntry item }) return;

        var dialog = new ContentDialog { XamlRoot = XamlRoot, RequestedTheme = ActualTheme,
            Title = "Move to Recycle Bin?", Content = item.FullPath + " • " + item.SizeText,
            PrimaryButtonText = "Continue", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Close };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        try
        {
            FileSafety.Recycle(item.FullPath, item.SizeBytes, item.LastModified);
            CleaningHistoryService.Append(new CleaningHistoryRecord { ItemsCleaned = 1, FilesRemoved = 1, Categories = "LargeFile • Recycle Bin" });
            ScanLargeFiles_Click(sender, e);
        }
        catch (Exception) { ToolStatusText.Text = "Not removed. Check exclusions and scan again."; }
    }

    // --- Duplicate File Finder ------------------------------------------------

    private async void ScanDuplicates_Click(object sender, RoutedEventArgs e)
    {
        var folder = DupPathBox.Text.Trim();
        await ScanFolderAsync(folder, async ct =>
        {
            DuplicatesList.ItemsSource = null;
            ToolStatusText.Text = $"Scanning {folder} for SHA-256 duplicates…";
            var results = await Task.Run(() => DiskToolsService.FindDuplicates(folder, ct: ct), ct);
            ct.ThrowIfCancellationRequested();
            results.RemoveAll(x => FileSafety.Protected(x.FullPath) || FileSafety.Protected(x.KeepPath));
            DuplicatesList.ItemsSource = results;
            var wasted = results.Where(r => !r.IsPrimaryCopy).Sum(r => r.SizeBytes);
            ToolStatusText.Text = $"Found {results.Count} file(s) in duplicate groups ({ScanResult.FormatBytes(wasted)} reclaimable)";
        });
    }

    private async void DeleteDuplicate_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: DuplicateFileEntry item }) return;
        if (item.IsPrimaryCopy) return;
        var dialog = new ContentDialog { XamlRoot = XamlRoot, RequestedTheme = ActualTheme,
            Title = "Move to Recycle Bin?", Content = item.FullPath + " • " + item.SizeText,
            PrimaryButtonText = "Continue", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Close };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        try
        {
            FileSafety.Recycle(item.FullPath, item.SizeBytes, item.Modified, item.KeepPath);
            CleaningHistoryService.Append(new CleaningHistoryRecord { ItemsCleaned = 1, FilesRemoved = 1, Categories = "Duplicate • Recycle Bin" });
            ScanDuplicates_Click(sender, e);
        }
        catch (Exception) { ToolStatusText.Text = "Not removed. Check exclusions and scan again."; }
    }

    // --- Disk Space Analyzer --------------------------------------------------

    private async void ScanDisk_Click(object sender, RoutedEventArgs e)
    {
        var folder = DiskPathBox.Text.Trim();
        await ScanFolderAsync(folder, async ct =>
        {
            DiskList.ItemsSource = null;
            ToolStatusText.Text = $"Analyzing disk usage in {folder}…";
            var results = await Task.Run(() => DiskToolsService.AnalyzeDiskSpace(folder, ct: ct), ct);
            ct.ThrowIfCancellationRequested();
            DiskList.ItemsSource = results;
            ToolStatusText.Text = $"Analyzed {results.Count} folders ({ScanResult.FormatBytes(results.Sum(r => r.SizeBytes))} total)";
        });
    }

    // --- Cleaning History & Report Export -------------------------------------

    private void RefreshHistory_Click(object sender, RoutedEventArgs e) => RefreshHistory();

    private void RefreshHistory()
    {
        var list = CleaningHistoryService.Load();
        HistoryList.ItemsSource = list;
        var total = list.Sum(r => r.BytesReclaimed);
        HistorySummaryText.Text = $"Cleaning History ({list.Count} runs · {ScanResult.FormatBytes(total)} reclaimed)";
    }

    private void ExportHistory_Click(object sender, RoutedEventArgs e)
    {
        var list = CleaningHistoryService.Load();
        var path = CleaningHistoryService.ExportMarkdownReport(list);
        ToolStatusText.Text = $"Report exported to {path}";
        OpenInExplorer(path);
    }

    private void ClearHistory_Click(object sender, RoutedEventArgs e)
    {
        CleaningHistoryService.Clear();
        RefreshHistory();
        ToolStatusText.Text = "Cleaning history cleared.";
    }

    // --- Shared inline helpers ------------------------------------------------

    private void OpenPath_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string path }) OpenInExplorer(path);
    }

    private void ExcludePath_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string path } || string.IsNullOrWhiteSpace(path)) return;
        var dir = Path.GetDirectoryName(path);
        var file = Path.GetFileName(path);
        if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(file)) return;

        var rule = $"FILE|{dir}|{file}";
        var settings = AppSettings.Instance;
        if (!settings.GlobalExclusions.Contains(rule, StringComparer.OrdinalIgnoreCase))
        {
            settings.GlobalExclusions.Add(rule);
            settings.GlobalExclusionsEnabled = true;
            settings.Save();
        }
        ToolStatusText.Text = $"Added {file} to global whitelist.";
    }

    private static void OpenInExplorer(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            if (File.Exists(path)) Process.Start("explorer.exe", $"/select,\"{path}\"");
            else if (Directory.Exists(path)) Process.Start("explorer.exe", $"\"{path}\"");
        }
        catch { }
    }
}
