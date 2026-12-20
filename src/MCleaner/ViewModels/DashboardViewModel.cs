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
    public string CountLabel => Items.Count == 1 ? "1 item" : $"{Items.Count} items";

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
        ? $"Dry-run preview: {SelectedCount} selected · {ScanResult.FormatBytes(SelectedBytes)} ready to reclaim"
        : HasScanned
            ? "Your PC looks clean — no items selected."
            : "Run a scan to preview reclaimable space across all 5 categories.";
    public bool CanCleanSelected => !IsBusy && SelectedCount > 0;
    public string CleanButtonLabel => SelectedCount > 0
        ? $"Clean Selected ({ScanResult.FormatBytes(SelectedBytes)})"
        : "Clean Selected";

    public DashboardViewModel()
    {
        InitializeGroups();
        LoadDiskSummary();
    }

    private void InitializeGroups()
    {
        Groups.Clear();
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
        int itemCount = Groups.Sum(g => g.ItemCount);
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
        HeroHeadline = "Scanning Your PC…";
        HeroSubtext = "Dry-run preview in progress — no files or registry keys will be modified.";
        LiveStatus = "Loading cleaning rules…";

        foreach (var g in Groups)
        {
            g.Items.Clear();
            g.IsExpanded = false;
            g.RefreshSummary();
        }

        try
        {
            var paths = CleanerPageViewModel.DatabasePaths();
            var allEntries = await Task.Run(() =>
            {
                var parser = new Winapp2Parser();
                var detector = new DetectionService();
                var parsed = new List<CleanerEntry>();
                foreach (var p in paths.Where(File.Exists))
                    parsed.AddRange(parser.Parse(p));

                return parsed
                    .Where(e => e.Default && detector.IsInstalled(e))
                    .ToList();
            }, token);

            var totalSteps = Math.Max(1, allEntries.Count + 1);
            int done = 0;

            var bucketed = new Dictionary<string, List<DashboardItemViewModel>>
            {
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
                done++;
                ScanProgress = Math.Round(done * 90.0 / totalSteps, 1);

                if (res.TotalBytes <= 0 && res.FilesToDelete.Count == 0 && res.RegistryToDelete.Count == 0)
                    continue;

                var groupKey = ClassifyEntry(entry, res);
                var firstPath = res.FilesToDelete.FirstOrDefault();
                var subtitle = BuildSubtitle(res);

                bucketed[groupKey].Add(new DashboardItemViewModel
                {
                    GroupKey = groupKey,
                    Title = entry.Name,
                    Subtitle = subtitle,
                    SizeBytes = res.TotalBytes,
                    PrimaryPath = firstPath,
                    ScanResult = res,
                    IsSelected = true,
                    OnSelectionChanged = NotifySelectionSummary
                });
            }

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
                bucketed["LargeFiles"].Add(new DashboardItemViewModel
                {
                    GroupKey = "LargeFiles",
                    Title = lf.Name,
                    Subtitle = $"{lf.Folder} · Modified {lf.ModifiedText}",
                    SizeBytes = lf.SizeBytes,
                    PrimaryPath = lf.FullPath,
                    LargeFilePath = lf.FullPath,
                    IsSelected = false, // Large personal files require explicit opt-in
                    OnSelectionChanged = NotifySelectionSummary
                });
            }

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
            var totalCount = Groups.Sum(g => g.ItemCount);
            HeroHeadline = totalCount > 0
                ? $"{ScanResult.FormatBytes(totalFound)} Found Across {totalCount} Items"
                : "Your PC Is Clean";
            HeroSubtext = totalCount > 0
                ? "Dry-run preview complete. Review cards below, use inline row actions, or clean selected items from the bottom bar."
                : "No reclaimable junk or large temporary files were detected.";
            LiveStatus = "Dry-run preview ready.";
        }
        catch (OperationCanceledException)
        {
            HeroHeadline = "Scan Cancelled";
            HeroSubtext = "Click Scan PC anytime to run a fresh dry-run preview.";
            LiveStatus = "Cancelled.";
        }
        finally
        {
            IsBusy = false;
            LoadDiskSummary();
        }
    }

    public async Task CleanSingleItemAsync(DashboardItemViewModel item)
    {
        if (IsBusy) return;
        IsBusy = true;
        var sw = Stopwatch.StartNew();
        try
        {
            string backupPath = "";
            int removed = 0;
            long reclaimed = 0;

            if (item.IsLargeFile && item.LargeFilePath is { } fp && File.Exists(fp))
            {
                var len = new FileInfo(fp).Length;
                await Task.Run(() => File.Delete(fp));
                removed = 1;
                reclaimed = len;
            }
            else if (item.ScanResult is { } sr)
            {
                if (sr.RegistryToDelete.Count > 0)
                {
                    LiveStatus = "Creating automatic registry backup…";
                    var bk = await RegistryBackupService.BackupBeforeRegistryCleanAsync([sr]);
                    backupPath = bk.BackupFolder ?? "";
                }

                var (count, bytes) = await _cleaner.CleanAsync(sr);
                removed = count;
                reclaimed = bytes;
            }

            RemoveItemFromGroup(item);
            sw.Stop();

            CleaningHistoryService.Append(new CleaningHistoryRecord
            {
                Timestamp = DateTime.Now,
                ItemsCleaned = 1,
                FilesRemoved = removed,
                BytesReclaimed = reclaimed,
                Categories = item.GroupKey,
                BackupPath = backupPath,
                DurationSeconds = sw.Elapsed.TotalSeconds
            });

            LastActionBanner = string.IsNullOrEmpty(backupPath)
                ? $"Cleaned {item.Title} — {ScanResult.FormatBytes(reclaimed)} reclaimed."
                : $"Cleaned {item.Title} — {ScanResult.FormatBytes(reclaimed)} reclaimed (registry backed up).";
            HasBanner = true;
        }
        catch (Exception ex)
        {
            LastActionBanner = $"Could not clean {item.Title}: {ex.Message}";
            HasBanner = true;
        }
        finally
        {
            IsBusy = false;
            NotifySelectionSummary();
            LoadDiskSummary();
        }
    }

    public async Task CleanSelectedAsync()
    {
        var selected = Groups.SelectMany(g => g.Items).Where(i => i.IsSelected).ToList();
        if (IsBusy || selected.Count == 0) return;

        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        IsBusy = true;
        HasBanner = false;
        ScanProgress = 0;
        var sw = Stopwatch.StartNew();

        try
        {
            // Automatic registry backup before any registry cleaning
            var regResults = selected
                .Select(i => i.ScanResult)
                .OfType<ScanResult>()
                .Where(r => r.RegistryToDelete.Count > 0)
                .ToList();

            string backupPath = "";
            if (regResults.Count > 0)
            {
                LiveStatus = "Creating automatic registry backup before cleaning…";
                var backup = await RegistryBackupService.BackupBeforeRegistryCleanAsync(regResults, token);
                backupPath = backup.BackupFolder ?? "";
            }

            int totalRemoved = 0;
            long totalReclaimed = 0;
            var cleanedCategories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < selected.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                var item = selected[i];
                LiveStatus = $"Cleaning {item.Title}…";
                ScanProgress = Math.Round((i + 1) * 100.0 / selected.Count, 1);

                try
                {
                    if (item.IsLargeFile && item.LargeFilePath is { } fp && File.Exists(fp))
                    {
                        var len = new FileInfo(fp).Length;
                        await Task.Run(() => File.Delete(fp), token);
                        totalRemoved += 1;
                        totalReclaimed += len;
                        cleanedCategories.Add(item.GroupKey);
                        RemoveItemFromGroup(item);
                    }
                    else if (item.ScanResult is { } sr)
                    {
                        var (count, bytes) = await _cleaner.CleanAsync(sr, null, token);
                        totalRemoved += count;
                        totalReclaimed += bytes;
                        cleanedCategories.Add(item.GroupKey);
                        RemoveItemFromGroup(item);
                    }
                }
                catch { /* skip locked items cleanly */ }
            }

            sw.Stop();
            CleaningHistoryService.Append(new CleaningHistoryRecord
            {
                Timestamp = DateTime.Now,
                ItemsCleaned = selected.Count,
                FilesRemoved = totalRemoved,
                BytesReclaimed = totalReclaimed,
                Categories = string.Join(", ", cleanedCategories),
                BackupPath = backupPath,
                DurationSeconds = sw.Elapsed.TotalSeconds
            });

            HeroHeadline = $"{ScanResult.FormatBytes(totalReclaimed)} Reclaimed";
            HeroSubtext = string.IsNullOrEmpty(backupPath)
                ? $"Removed {totalRemoved:N0} items in {sw.Elapsed.TotalSeconds:0.1}s. Saved to Cleaning History."
                : $"Removed {totalRemoved:N0} items in {sw.Elapsed.TotalSeconds:0.1}s. Registry backed up to {Path.GetFileName(backupPath)}.";
            LastActionBanner = HeroSubtext;
            HasBanner = true;
            LiveStatus = "Cleanup complete.";
        }
        catch (OperationCanceledException)
        {
            LastActionBanner = "Cleanup cancelled.";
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
        var settings = AppSettings.Instance;
        string? rule = null;

        if (!string.IsNullOrWhiteSpace(item.PrimaryPath))
        {
            var dir = Path.GetDirectoryName(item.PrimaryPath);
            var file = Path.GetFileName(item.PrimaryPath);
            rule = item.IsLargeFile && !string.IsNullOrEmpty(dir) && !string.IsNullOrEmpty(file)
                ? $"FILE|{dir}|{file}"
                : !string.IsNullOrEmpty(dir) ? $"PATH|{dir}" : null;
        }
        else if (item.ScanResult?.RegistryToDelete.FirstOrDefault() is { } reg)
        {
            rule = $"REG|{reg.KeyPath}";
        }

        if (rule is not null && !settings.GlobalExclusions.Contains(rule, StringComparer.OrdinalIgnoreCase))
        {
            settings.GlobalExclusions.Add(rule);
            settings.GlobalExclusionsEnabled = true;
            settings.Save();
        }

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
            $"Estimated space to reclaim: {ScanResult.FormatBytes(selected.Sum(i => i.SizeBytes))}",
            ""
        };

        foreach (var g in Groups)
        {
            var gSel = g.Items.Where(i => i.IsSelected).ToList();
            if (gSel.Count == 0) continue;
            lines.Add($"• {g.Title}: {gSel.Count} item(s) — {ScanResult.FormatBytes(gSel.Sum(i => i.SizeBytes))}");
        }

        var regCount = selected.Sum(i => i.ScanResult?.RegistryToDelete.Count ?? 0);
        if (regCount > 0)
        {
            lines.Add("");
            lines.Add($"Automatic safety: {regCount} registry key(s)/value(s) will be backed up to %AppData%\\MCleaner\\Backups before removal.");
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
