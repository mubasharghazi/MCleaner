using System.Diagnostics;
using MCleaner.Models;

namespace MCleaner.Services;

/// <summary>
/// Creates automatic .reg backups of affected registry keys before registry cleaning,
/// and optionally triggers a Windows System Restore point when running elevated.
/// </summary>
public static class RegistryBackupService
{
    public sealed record BackupOutcome(bool Created, string? BackupFolder, int KeysExported, bool RestorePointAttempted, string Summary);

    public static string BackupsRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MCleaner", "Backups");

    public static async Task<BackupOutcome> BackupBeforeRegistryCleanAsync(
        IEnumerable<ScanResult> results,
        CancellationToken ct = default)
    {
        var keys = results
            .SelectMany(r => r.RegistryToDelete)
            .Select(r => r.KeyPath)
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (keys.Count == 0)
            return new BackupOutcome(false, null, 0, false, "No registry keys targeted.");

        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var folder = Path.Combine(BackupsRoot, $"reg-backup-{stamp}");
        Directory.CreateDirectory(folder);

        int exported = 0;
        await Task.Run(() =>
        {
            for (int i = 0; i < keys.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var keyPath = keys[i];
                var outFile = Path.Combine(folder, $"key-{i + 1:D3}.reg");
                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = "reg.exe",
                        Arguments = $"export \"{keyPath}\" \"{outFile}\" /y",
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    };
                    using var p = Process.Start(psi);
                    p?.WaitForExit(5000);
                    if (File.Exists(outFile)) exported++;
                }
                catch { /* skip inaccessible keys */ }
            }
        }, ct);

        bool restoreAttempted = false;
        if (SystemInfoService.GetSnapshot().IsAdmin)
        {
            restoreAttempted = true;
            _ = Task.Run(() =>
            {
                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = "powershell.exe",
                        Arguments = "-NoProfile -ExecutionPolicy Bypass -Command \"Checkpoint-Computer -Description 'MCleaner Registry Backup' -RestorePointType 'MODIFY_SETTINGS'\"",
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };
                    using var p = Process.Start(psi);
                    p?.WaitForExit(15000);
                }
                catch { }
            }, CancellationToken.None);
        }

        var summary = exported > 0
            ? $"Backed up {exported} registry key(s) to {folder}"
            : "Registry backup folder prepared";

        return new BackupOutcome(exported > 0, folder, exported, restoreAttempted, summary);
    }
}
