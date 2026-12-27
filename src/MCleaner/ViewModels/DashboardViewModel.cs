using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MCleaner.Models;
using MCleaner.Services;
using Microsoft.UI;
using Microsoft.UI.Xaml.Media;

namespace MCleaner.ViewModels;

public partial class DashboardItemViewModel : ObservableObject
{
    public string GroupKey { get; init; } = "";
    public string Title { get; init; } = "";
    public string Subtitle { get; init; } = "";
    public long SizeBytes { get; init; }
    public string SizeText => ScanResult.FormatBytes(SizeBytes);
    public string? PrimaryPath { get; init; }
    public bool HasPath => !string.IsNullOrWhiteSpace(PrimaryPath);
    public ScanResult? ScanResult { get; init; }
    public DateTime Modified { get; init; }
    public string? LargeFilePath { get; init; }
    public bool IsLargeFile => !string.IsNullOrWhiteSpace(LargeFilePath);
    public bool HasRegistry => ScanResult is { RegistryToDelete.Count: > 0 };

    [ObservableProperty] public partial bool IsSelected { get; set; } = true;

    public Action? OnSelectionChanged { get; set; }

    partial void OnIsSelectedChanged(bool value) => OnSelectionChanged?.Invoke();
}

public partial class DashboardGroupCardViewModel : ObservableObject
{
    public string Key { get; init; } = "";
    public string Title { get; init; } = "";
    public string Description { get; init; } = "";
    public string Glyph { get; init; } = "\uE74C";
    public SolidColorBrush AccentBrush { get; init; } = new(Colors.DeepSkyBlue);
    public SolidColorBrush SoftBadgeBrush { get; init; } = new(Colors.LightSkyBlue);

    [ObservableProperty] public partial bool IsExpanded { get; set; }
    public ObservableCollection<DashboardItemViewModel> Items { get; } = [];

    public int ItemCount => Items.Count;
    public bool HasItems => Items.Count > 0;
    public bool IsEmpty => Items.Count == 0;
    public long TotalBytes => Items.Sum(i => i.SizeBytes);
    public string TotalSizeText => TotalBytes > 0 ? ScanResult.FormatBytes(TotalBytes) : "0 B";
    public int FileCount => Items.Sum(i => i.ScanResult?.FilesToDelete.Count ?? 1);
    public string CountLabel => Key.StartsWith("Basic") ? $"{FileCount:N0} files" : Items.Count == 1 ? "1 item" : $"{Items.Count} items";

    [RelayCommand]
    private void ToggleExpand() => IsExpanded = !IsExpanded;

    public void RefreshSummary()
    {
        OnPropertyChanged(nameof(ItemCount));
        OnPropertyChanged(nameof(HasItems));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(TotalBytes));
        OnPropertyChanged(nameof(TotalSizeText));
        OnPropertyChanged(nameof(CountLabel));
    }
}

public partial class DashboardViewModel : ObservableObject
{
    private readonly CleaningService _cleaner = new(new CleanerHost());
    private CancellationTokenSource? _cts;

    public ObservableCollection<DashboardGroupCardViewModel> Groups { get; } = [];

    [ObservableProperty] public partial int HealthScore { get; set; } = 100;
    [ObservableProperty] public partial string HealthLabel { get; set; } = "Ready to Scan";
    [ObservableProperty] public partial string HeroHeadline { get; set; } = "Check Your PC Health";
    [ObservableProperty] public partial string HeroSubtext { get; set; } = "Run a safe dry-run scan to preview junk files, caches, registry items, and large files before deleting anything.";
    [ObservableProperty] public partial string DiskSummary { get; set; } = "";
    [ObservableProperty] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial bool HasScanned { get; set; }
    [ObservableProperty] public partial double ScanProgress { get; set; }
    [ObservableProperty] public partial string LiveStatus { get; set; } = "";
    [ObservableProperty] public partial string LastActionBanner { get; set; } = "";
    [ObservableProperty] public partial bool HasBanner { get; set; }

    public bool IsNotBusy => !IsBusy;
    public string HealthScoreText => HasScanned ? HealthScore.ToString() : "—";
    public double HealthRingValue => HasScanned ? HealthScore : 100;
    public int SelectedCount => Groups.SelectMany(g => g.Items).Count(i => i.IsSelected);
    public long SelectedBytes => Groups.SelectMany(g => g.Items).Where(i => i.IsSelected).Sum(i => i.SizeBytes);
    public string SelectedSummary => SelectedCount > 0
        ? $"{SelectedCount} selected · {ScanResult.FormatBytes(SelectedBytes)}"
        : HasScanned
            ? "No items selected."
            : "Scan first to preview items. No changes until you confirm.";
    public bool CanCleanSelected => !IsBusy && SelectedCount > 0;
    public string CleanButtonLabel => SelectedCount > 0
        ? $"Review ({ScanResult.FormatBytes(SelectedBytes)})"
        : "Review selection";

    public DashboardViewModel()
    {
        OnModeIndexChanged(0);
        LoadDiskSummary();
    }

    private void InitializeGroups()
    {
        Groups.Clear();
        if (ModeIndex == 0)
        {
            void Category(string key, string title, string description, string glyph, byte r, byte g, byte b) =>
                Groups.Add(new DashboardGroupCardViewModel { Key = key, Title = title, Description = description, Glyph = glyph,
                    AccentBrush = new SolidColorBrush(ColorHelper.FromArgb(255, r, g, b)),
                    SoftBadgeBrush = new SolidColorBrush(ColorHelper.FromArgb(34, r, g, b)) });
            Category("BasicTemp", "Temporary files", "Local .tmp files older than 7 days", "\uE8B7", 24, 141, 203);
            Category("BasicLogs", "Temporary logs", "Older than 14 days · Optional", "\uE9D5", 142, 100, 214);
            Category("BasicDumps", "Crash reports", "Older than 30 days · Optional", "\uE9D9", 204, 122, 20);
            return;
        }
        Groups.Add(new DashboardGroupCardViewModel
        {
            Key = "Browsers",
            Title = "Browsers",
            Description = "Caches, temp sessions & web data",
            Glyph = "\uE774",
            AccentBrush = new SolidColorBrush(ColorHelper.FromArgb(255, 14, 165, 233)),
            SoftBadgeBrush = new SolidColorBrush(ColorHelper.FromArgb(36, 14, 165, 233))
        });
        Groups.Add(new DashboardGroupCardViewModel
        {
            Key = "System",
            Title = "System",
            Description = "Windows temp, logs & Storage Sense",
            Glyph = "\uE7F4",
            AccentBrush = new SolidColorBrush(ColorHelper.FromArgb(255, 99, 102, 241)),
            SoftBadgeBrush = new SolidColorBrush(ColorHelper.FromArgb(36, 99, 102, 241))
        });
        Groups.Add(new DashboardGroupCardViewModel
        {
            Key = "Apps",
            Title = "Apps",
            Description = "Third-party application caches",
            Glyph = "\uECAA",
            AccentBrush = new SolidColorBrush(ColorHelper.FromArgb(255, 139, 92, 246)),
            SoftBadgeBrush = new SolidColorBrush(ColorHelper.FromArgb(36, 139, 92, 246))
        });
        Groups.Add(new DashboardGroupCardViewModel
        {
            Key = "Registry",
            Title = "Registry",
            Description = "Auto-backed up before cleaning",
            Glyph = "\uE74C",
            AccentBrush = new SolidColorBrush(ColorHelper.FromArgb(255, 217, 119, 6)),
            SoftBadgeBrush = new SolidColorBrush(ColorHelper.FromArgb(36, 217, 119, 6))
        });
        Groups.Add(new DashboardGroupCardViewModel
        {
            Key = "LargeFiles",
            Title = "Large Files",
            Description = "Files 50 MB+ in Downloads & Temp",
            Glyph = "\uE8B7",
            AccentBrush = new SolidColorBrush(ColorHelper.FromArgb(255, 225, 29, 72)),
            SoftBadgeBrush = new SolidColorBrush(ColorHelper.FromArgb(36, 225, 29, 72))
        });
    }

    private void LoadDiskSummary()
    {
        try
        {
            var sysRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
            var drive = new DriveInfo(sysRoot);
            if (drive.IsReady)
            {
                var free = ScanResult.FormatBytes(drive.AvailableFreeSpace);
                var total = ScanResult.FormatBytes(drive.TotalSize);
                DiskSummary = $"{drive.Name.TrimEnd('\\')}  {free} free of {total}";
            }
        }
        catch { }
    }

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(IsNotBusy));
        OnPropertyChanged(nameof(CanCleanSelected));
    }

    partial void OnHasScannedChanged(bool value)
    {
        OnPropertyChanged(nameof(HealthScoreText));
        OnPropertyChanged(nameof(HealthRingValue));
    }

    partial void OnHealthScoreChanged(int value)
    {
        OnPropertyChanged(nameof(HealthScoreText));
        OnPropertyChanged(nameof(HealthRingValue));
    }

    public void NotifySelectionSummary()
    {
        foreach (var g in Groups) g.RefreshSummary();
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(SelectedBytes));
        OnPropertyChanged(nameof(SelectedSummary));
        OnPropertyChanged(nameof(CanCleanSelected));
        OnPropertyChanged(nameof(CleanButtonLabel));
        RecalculateHealthScore();
    }

    private void RecalculateHealthScore()
    {
        if (!HasScanned) return;
        long junkBytes = Groups.Where(g => g.Key != "LargeFiles").Sum(g => g.TotalBytes);
        int itemCount = Groups.Where(g => g.Key != "LargeFiles").Sum(g => g.ItemCount);
        double mb = junkBytes / (1024.0 * 1024.0);

        int penalty = (int)Math.Min(45, mb / 40.0) + Math.Min(15, itemCount / 4);
        HealthScore = Math.Clamp(100 - penalty, 38, 100);
        HealthLabel = HealthScore switch
        {
            >= 90 => "Excellent",
            >= 75 => "Good",
            >= 55 => "Needs Cleanup",
            _     => "Heavy Clutter"
        };
    }

    [RelayCommand]
    private void Cancel() => _cts?.Cancel();

    [RelayCommand]
    private void SelectAll()
    {
        foreach (var item in Groups.SelectMany(g => g.Items)) item.IsSelected = true;
        NotifySelectionSummary();
    }

    [RelayCommand]
    private void SelectNone()
    {
        foreach (var item in Groups.SelectMany(g => g.Items)) item.IsSelected = false;
        NotifySelectionSummary();
    }

    [ObservableProperty] public partial int ModeIndex { get; set; }

    partial void OnModeIndexChanged(int value)
    {
        InitializeGroups();
        HasScanned = false;
        HasBanner = false;
        HeroHeadline = value == 0 ? "Basic Cleaning" : "Advanced Cleaning";
        HeroSubtext = value == 0 ? "Check old temporary files, logs and crash reports. Your documents, history and registry stay out of this scan." : "Preview selected rules and large files. Nothing is preselected for removal.";
        HealthLabel = "Not scanned";
        NotifySelectionSummary();
    }

    [RelayCommand]
    public async Task ScanAsync()
    {
        if (IsBusy) return;

        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        IsBusy = true;
        HasBanner = false;
        ScanProgress = 0;
        HasScanned = false;
        HealthLabel = "Scanning";
        HeroHeadline = "Scanning Your PC…";
        HeroSubtext = "Dry-run preview in progress — no files or registry keys will be modified.";
        LiveStatus = "Loading cleaning rules…";

        foreach (var g in Groups)
        {
            g.Items.Clear();
            g.IsExpanded = false;
            g.RefreshSummary();
        }

        NotifySelectionSummary();
        try
        {
            if (AppSettings.LoadFailed) throw new InvalidOperationException("Cannot load exclusions.");
            bool basic = ModeIndex == 0;
            var scanTime = DateTime.UtcNow;
            List<CleanerEntry> allEntries;
            if (basic)
            {
                allEntries = BasicScan.Entries(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
            }
            else
            {
                var paths = CleanerPageViewModel.DatabasePaths();
                var catalogue = await CleanerPageViewModel.ReadCatalogueAsync(paths);
                if (catalogue.Total == 0 && catalogue.Installed.Count == 0)
                    throw new InvalidDataException("No rules loaded. Check the databases in Settings.");
                var settings = AppSettings.Instance;
                allEntries = catalogue.Installed.Where(e => settings.HasSavedCleanerSelection
                    ? settings.SelectedEntries.Contains(e.Name) : e.Default).ToList();
            }
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var totalSteps = Math.Max(1, allEntries.Count + (basic ? 0 : 1));
            int done = 0;

            var bucketed = new Dictionary<string, List<DashboardItemViewModel>>
            {
                ["BasicTemp"] = [], ["BasicLogs"] = [], ["BasicDumps"] = [],
                ["Browsers"] = [],
                ["System"] = [],
                ["Apps"] = [],
                ["Registry"] = [],
                ["LargeFiles"] = []
            };

            foreach (var entry in allEntries)
            {
                token.ThrowIfCancellationRequested();
                LiveStatus = $"Inspecting {entry.Name}…";

                var res = await _cleaner.AnalyzeAsync(entry, null, token);
                if (basic) await Task.Run(() => BasicScan.Filter(res, scanTime, token), token);
                done++;
                ScanProgress = Math.Round(done * 90.0 / totalSteps, 1);

                if (res.TotalBytes <= 0 && res.FilesToDelete.Count == 0 && res.RegistryToDelete.Count == 0)
                    continue;

                if (entry.VolumeCache is null)
                {
                    res.FilesToDelete.RemoveAll(f => !seen.Add(f));
                    res.TotalBytes = res.FilesToDelete.Sum(f => res.FileSizes.GetValueOrDefault(f));
                    if (res.FilesToDelete.Count == 0 && res.RegistryToDelete.Count == 0) continue;
                }
                var groupKey = basic ? (entry.Name switch { BasicScan.Temp => "BasicTemp", BasicScan.Logs => "BasicLogs", _ => "BasicDumps" }) : res.RegistryToDelete.Count > 0 ? "Registry" : ClassifyEntry(entry, res);
                var firstPath = res.FilesToDelete.FirstOrDefault(Path.IsPathFullyQualified);
                var subtitle = BuildSubtitle(res) + (string.IsNullOrEmpty(entry.Warning) ? "" : " • " + entry.Warning);

                bucketed[groupKey].Add(new DashboardItemViewModel
                {
                    GroupKey = groupKey,
                    Title = entry.Name,
                    Subtitle = subtitle,
                    SizeBytes = res.TotalBytes,
                    PrimaryPath = firstPath,
                    ScanResult = res,
                    IsSelected = basic && entry.Name == BasicScan.Temp,
                    OnSelectionChanged = NotifySelectionSummary
                });
            }

            if (!basic)
            {
                // Large files scan (Downloads & Temp, 50 MB+, non-destructive preview; unchecked by default for safety!)
                LiveStatus = "Scanning Downloads & Temp for large files (50 MB+)…";
                ScanProgress = 94;
                var userDownloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                var tempDir = Path.GetTempPath();
                var largeFiles = await Task.Run(
                    () => DiskToolsService.FindLargeFiles([userDownloads, tempDir], 50L * 1024 * 1024, 25, token),
                    token);

                foreach (var lf in largeFiles)
                {
                    if (!seen.Add(lf.FullPath) || _cleaner.IsFileProtected(lf.FullPath)) continue;
                    bucketed["LargeFiles"].Add(new DashboardItemViewModel
                    {
                        GroupKey = "LargeFiles",
                        Title = lf.Name,
                        Subtitle = $"{lf.Folder} · Modified {lf.ModifiedText}",
                        SizeBytes = lf.SizeBytes,
                        PrimaryPath = lf.FullPath,
                        LargeFilePath = lf.FullPath, Modified = lf.LastModified,
                        IsSelected = false, // Large personal files require explicit opt-in
                        OnSelectionChanged = NotifySelectionSummary
                    });
                }

            }

            token.ThrowIfCancellationRequested();
            foreach (var g in Groups)
            {
                foreach (var item in bucketed[g.Key].OrderByDescending(i => i.SizeBytes))
                    g.Items.Add(item);
                g.IsExpanded = g.Items.Count > 0 && g.Key != "LargeFiles";
                g.RefreshSummary();
            }

            HasScanned = true;
            ScanProgress = 100;
            NotifySelectionSummary();

            var totalFound = Groups.Sum(g => g.TotalBytes);
            var totalCount = Groups.Sum(g => basic ? g.FileCount : g.ItemCount);
            HeroHeadline = totalCount > 0
                ? $"{ScanResult.FormatBytes(totalFound)} found · {totalCount:N0} {(basic ? "files" : "items")}"
                : "No matches in this scan";
            HeroSubtext = totalCount > 0
                ? basic ? "Only old .tmp files are selected by default. Review the list before removing anything." : "Select the items you want to remove, then review your selection."
                : basic ? "No old files found in the locations checked. Use Advanced Cleaning for a broader scan." : "No matching items. You can adjust the scan in Rules.";
            LiveStatus = "Dry-run preview ready.";
        }
        catch (OperationCanceledException)
        {
            HeroHeadline = "Scan Cancelled";
            HeroSubtext = "Click Scan PC anytime to run a fresh dry-run preview.";
            LiveStatus = "Cancelled.";
            HealthLabel = "Not scanned";
        }
        catch (Exception)
        {
            HealthLabel = "Unavailable";
            HeroHeadline = "Scan incomplete";
            HeroSubtext = "Check the rule databases and folder permissions, then retry.";
        }
        finally
        {
            IsBusy = false;
            LoadDiskSummary();
        }
    }

    public Task CleanSingleItemAsync(DashboardItemViewModel item) => CleanAsync([item]);
    public Task CleanReviewedAsync(List<DashboardItemViewModel> reviewed) => CleanAsync(reviewed);

    private async Task CleanAsync(List<DashboardItemViewModel> selected)
    {
        if (IsBusy || selected.Count == 0) return;
        _cts?.Dispose();
        _cts = new();
        var token = _cts.Token;
        IsBusy = true;
        HasBanner = false;
        var watch = Stopwatch.StartNew();
        int removed = 0, completed = 0;
        long reclaimed = 0;
        var categories = new HashSet<string>();
        var backups = new List<string>();
        try
        {
            for (int i = 0; i < selected.Count && !token.IsCancellationRequested; i++)
            {
                var item = selected[i];
                LiveStatus = $"Cleaning {item.Title}…";
                ScanProgress = 100.0 * i / selected.Count;
                try
                {
                    int count;
                    long bytes;
                    if (item.LargeFilePath is { } path)
                    {
                        FileSafety.Recycle(path, item.SizeBytes, item.Modified);
                        count = 1;
                        bytes = 0; // space is not reclaimed until the Recycle Bin is emptied
                    }
                    else if (item.ScanResult is { } result)
                    {
                        // Finish one rule at a time; cancellation occurs between rules.
                        (count, bytes) = await _cleaner.CleanAsync(result);
                        if (result.BackupFolder.Length > 0) backups.Add(result.BackupFolder);
                    }
                    else continue;
                    if (count == 0 && bytes == 0) continue;
                    removed += count;
                    reclaimed += bytes;
                    completed++;
                    categories.Add(item.GroupKey);
                    RemoveItemFromGroup(item);
                }
                catch (Exception) { /* Keep failed rules visible for review. */ }
            }
            CleaningHistoryService.Append(new CleaningHistoryRecord
            {
                ItemsCleaned = completed, FilesRemoved = removed, BytesReclaimed = reclaimed,
                Categories = string.Join(", ", categories), BackupPath = string.Join("; ", backups),
                DurationSeconds = watch.Elapsed.TotalSeconds
            });
            HeroHeadline = $"{ScanResult.FormatBytes(reclaimed)} reclaimed";
            HeroSubtext = $"{removed} items processed. {selected.Count - completed} rules skipped or unfinished. Scan again to check remaining files.";
            LastActionBanner = (token.IsCancellationRequested ? "Cancelled. " : "") + HeroSubtext +
                (backups.Count > 0 ? $" Backups: {RegistryBackupService.BackupsRoot}" : "");
            HasBanner = true;
        }
        finally
        {
            IsBusy = false;
            NotifySelectionSummary();
            LoadDiskSummary();
        }
    }

    public void ExcludeItem(DashboardItemViewModel item)
    {
        if (IsBusy) return;
        var settings = AppSettings.Instance;
        if (item.LargeFilePath is { } file)
        {
            settings.GlobalExclusions.Add($"FILE|{Path.GetDirectoryName(file)}|{Path.GetFileName(file)}");
            settings.GlobalExclusionsEnabled = true;
        }
        else
        {
            settings.GlobalExclusions.Add($"RULE|{item.Title}");
            settings.GlobalExclusionsEnabled = true;
        }
        settings.Save();
        RemoveItemFromGroup(item);
        LastActionBanner = $"Added {item.Title} to Whitelist / Exclusions.";
        HasBanner = true;
        NotifySelectionSummary();
    }

    public void OpenItemLocation(DashboardItemViewModel item)
    {
        if (string.IsNullOrWhiteSpace(item.PrimaryPath)) return;
        try
        {
            if (File.Exists(item.PrimaryPath))
                Process.Start("explorer.exe", $"/select,\"{item.PrimaryPath}\"");
            else if (Directory.Exists(item.PrimaryPath))
                Process.Start("explorer.exe", $"\"{item.PrimaryPath}\"");
            else if (Path.GetDirectoryName(item.PrimaryPath) is { } dir && Directory.Exists(dir))
                Process.Start("explorer.exe", $"\"{dir}\"");
        }
        catch { }
    }

    public string BuildDryRunReportText()
    {
        var selected = Groups.SelectMany(g => g.Items).Where(i => i.IsSelected).ToList();
        var lines = new List<string>
        {
            $"Total items selected: {selected.Count}",
            $"Selected size (large files go to Recycle Bin): {ScanResult.FormatBytes(selected.Sum(i => i.SizeBytes))}",
            ""
        };

        foreach (var g in Groups)
        {
            var gSel = g.Items.Where(i => i.IsSelected).ToList();
            if (gSel.Count == 0) continue;
            lines.Add($"• {g.Title}: {gSel.Count} item(s) — {ScanResult.FormatBytes(gSel.Sum(i => i.SizeBytes))}");
        }

        foreach (var item in selected)
            lines.Add($"{item.Title} — {item.SizeText} {item.ScanResult?.Entry.Warning} {item.LargeFilePath}");
        var regCount = selected.Sum(i => i.ScanResult?.RegistryToDelete.Count ?? 0);
        if (regCount > 0)
        {
            lines.Add("");
            lines.Add($"Automatic safety: {regCount} registry key(s)/value(s) will be backed up to %LocalAppData%\\MCleaner\\Backups before removal.");
        }

        return string.Join(Environment.NewLine, lines);
    }

    private void RemoveItemFromGroup(DashboardItemViewModel item)
    {
        var grp = Groups.FirstOrDefault(g => g.Key == item.GroupKey);
        grp?.Items.Remove(item);
        grp?.RefreshSummary();
    }

    private static string ClassifyEntry(CleanerEntry entry, ScanResult res)
    {
        int code = entry.LangSecRef ?? -1;
        if (code is 3006 or 3026 or 3027 or 3029 or 3033 or 3034 or 3035)
            return "Browsers";

        var section = entry.Section ?? "";
        var name = entry.Name ?? "";
        if (section.Contains("Browser", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Chrome", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Edge", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Firefox", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Brave", StringComparison.OrdinalIgnoreCase))
            return "Browsers";

        if (res.RegistryToDelete.Count > 0 && res.FilesToDelete.Count == 0)
            return "Registry";

        if (code is 3001 or 3002 or 3003 or 3004 or 3005 or 3025
            || section.Contains("Windows", StringComparison.OrdinalIgnoreCase)
            || section.Contains("System", StringComparison.OrdinalIgnoreCase))
            return "System";

        return "Apps";
    }

    private static string BuildSubtitle(ScanResult res)
    {
        var parts = new List<string>();
        if (res.FilesToDelete.Count > 0)
            parts.Add($"{res.FilesToDelete.Count:N0} file(s)");
        if (res.RegistryToDelete.Count > 0)
            parts.Add($"{res.RegistryToDelete.Count:N0} registry entry(s)");
        if (parts.Count == 0 && res.TotalBytes > 0)
            parts.Add("Windows Storage Sense handler");
        return string.Join(" · ", parts);
    }
}
