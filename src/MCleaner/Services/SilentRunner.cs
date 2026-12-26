using MCleaner.Models;
using System.Text;

namespace MCleaner.Services;

//Handles /AUTO and /AUTO /SHUTDOWN command-line flags for silent cleaning without UI interaction.
// Called from App.OnLaunched when the flag is detected; writes a detailed log and exits
public static class SilentRunner
{
    private static readonly string LogFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "MCleaner", "auto.log");

    public static async Task RunAsync(bool shutdown)
    {
        if (AppSettings.LoadFailed) { Microsoft.UI.Xaml.Application.Current.Exit(); return; }
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        var paths = AppSettings.Instance.ResolveDatabasePaths().ToList();
        if (paths.Count == 0)
            paths.Add(AppPaths.Resolve("Winapp2.ini"));

        var parser    = new Winapp2Parser();
        var detection = new DetectionService();
        var cleaner   = new CleaningService(new CleanerHost());

        var allEntries = new List<CleanerEntry>();
        foreach (var p in paths)
            allEntries.AddRange(await parser.ParseFileAsync(p));

        // Custom/ folder entries;same as the GUI does via CustomEntryService
        allEntries.AddRange(await new CustomEntryService().LoadEnabledEntriesAsync());

        allEntries = allEntries
            .DistinctBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var settings = AppSettings.Instance;
        var saved    = settings.SelectedEntries;
        var selected = allEntries
            .Where(detection.IsInstalled)
            .Where(e => !e.Name.Contains("Web Browsing History", StringComparison.OrdinalIgnoreCase))
            .Where(e => settings.HasSavedCleanerSelection ? saved.Contains(e.Name) : e.Default)
            .ToList();

        var log          = new StringBuilder();
        int  totalItems  = 0;
        long totalBytes  = 0;
        int completedRules = 0;
        var backupFolders = new List<string>();

        log.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm}]  MCleaner /AUTO{(shutdown ? " /SHUTDOWN" : "")}");
        log.AppendLine(new string('─', 60));

        foreach (var entry in selected)
        {
            var result = await cleaner.AnalyzeAsync(entry);

            if (result.FilesToDelete.Count == 0 && result.RegistryToDelete.Count == 0)
                continue;

            int count; long bytes;
            try { (count, bytes) = await cleaner.CleanAsync(result); }
            catch (Exception) { log.AppendLine("Rule skipped: backup or cleanup failed."); continue; }
            totalItems += count;
            totalBytes += bytes;

            if (count > 0 || bytes > 0) completedRules++;
            if (!string.IsNullOrEmpty(result.BackupFolder)) backupFolders.Add(result.BackupFolder);
            // Scan candidates include protected, changed and locked files. Do not
            // list them as deleted or store user file paths in scheduled logs.
            log.AppendLine($"  → {count} items · {ScanResult.FormatBytes(bytes)}");
        }

        log.AppendLine();
        log.AppendLine(new string('─', 60));
        log.AppendLine($"Total: {totalItems} items · {ScanResult.FormatBytes(totalBytes)}");
        log.AppendLine();

        CleaningHistoryService.Append(new CleaningHistoryRecord
        {
            Categories = "Scheduled", FilesRemoved = totalItems, BytesReclaimed = totalBytes,
            ItemsCleaned = completedRules, DurationSeconds = elapsed.Elapsed.TotalSeconds,
            BackupPath = string.Join("; ", backupFolders)
        });
        if (settings.CleanHistoryEnabled) await WriteLogAsync(log.ToString());
        await PostCleanService.RunTasksAsync(TimeSpan.FromSeconds(10));   // capped, nobody's watching

        if (shutdown)
            System.Diagnostics.Process.Start("shutdown.exe", "/s /t 0");

        Microsoft.UI.Xaml.Application.Current.Exit();
    }

    // Writes the log to a file
    private static async Task WriteLogAsync(string content)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogFile)!);
            await File.AppendAllTextAsync(LogFile, content);
        }
        catch { }
    }
}
