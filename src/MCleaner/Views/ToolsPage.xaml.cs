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

        Loaded += (_, _) =>
        {
            RefreshStartup();
            RefreshHistory();
        };
    }

    private void SwitchTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tab }) return;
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

        ToolStatusText.Text = $"Scanning {folder} for files >= {minMb} MB…";
        var results = await Task.Run(() => DiskToolsService.FindLargeFiles([folder], minMb * 1024 * 1024, 100));
        LargeFilesList.ItemsSource = results;
        ToolStatusText.Text = $"Found {results.Count} large file(s) ({ScanResult.FormatBytes(results.Sum(r => r.SizeBytes))})";
    }

    private void DeleteLargeFile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string path } || !File.Exists(path)) return;
        try
        {
            File.Delete(path);
            ToolStatusText.Text = $"Deleted {Path.GetFileName(path)}";
            ScanLargeFiles_Click(sender, e);
        }
        catch (Exception ex) { ToolStatusText.Text = $"Delete failed: {ex.Message}"; }
    }

    // --- Duplicate File Finder ------------------------------------------------

    private async void ScanDuplicates_Click(object sender, RoutedEventArgs e)
    {
        var folder = DupPathBox.Text.Trim();
        ToolStatusText.Text = $"Scanning {folder} for SHA-256 duplicates…";
        var results = await Task.Run(() => DiskToolsService.FindDuplicates(folder));
        DuplicatesList.ItemsSource = results;
        var wasted = results.Where(r => !r.IsPrimaryCopy).Sum(r => r.SizeBytes);
        ToolStatusText.Text = $"Found {results.Count} file(s) in duplicate groups ({ScanResult.FormatBytes(wasted)} reclaimable)";
    }

    private void DeleteDuplicate_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string path } || !File.Exists(path)) return;
        try
        {
            File.Delete(path);
            ToolStatusText.Text = $"Deleted duplicate {Path.GetFileName(path)}";
            ScanDuplicates_Click(sender, e);
        }
        catch (Exception ex) { ToolStatusText.Text = $"Delete failed: {ex.Message}"; }
    }

    // --- Disk Space Analyzer --------------------------------------------------

    private async void ScanDisk_Click(object sender, RoutedEventArgs e)
    {
        var folder = DiskPathBox.Text.Trim();
        ToolStatusText.Text = $"Analyzing disk usage in {folder}…";
        var results = await Task.Run(() => DiskToolsService.AnalyzeDiskSpace(folder));
        DiskList.ItemsSource = results;
        ToolStatusText.Text = $"Analyzed {results.Count} folders ({ScanResult.FormatBytes(results.Sum(r => r.SizeBytes))} total)";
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
