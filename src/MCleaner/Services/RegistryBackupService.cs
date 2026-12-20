using System.Diagnostics;
using MCleaner.Models;

namespace MCleaner.Services;

public static class RegistryBackupService
{
    public static string BackupsRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MCleaner", "Backups");

    // Called on the engine worker. Failure stops the entire rule before any deletion.
    public static string Export(IEnumerable<RegistryItemToDelete> items, CancellationToken token)
    {
        var folder = Path.Combine(BackupsRoot, $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        int index = 0;
        foreach (var key in items.Select(i => i.KeyPath).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            var file = Path.Combine(folder, $"key-{++index:D4}.reg");
            var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "reg.exe"))
            {
                ArgumentList = { "export", key, file }, UseShellExecute = false, CreateNoWindow = true
            };
            using var process = Process.Start(info) ?? throw new IOException("Cannot start registry backup.");
            if (!process.WaitForExit(30000))
            {
                process.Kill();
                throw new IOException("Registry backup timed out. Rule skipped.");
            }
            if (process.ExitCode != 0 || !File.Exists(file) || new FileInfo(file).Length == 0 ||
                !File.ReadLines(file).Any(line => line.StartsWith("[HKEY_", StringComparison.OrdinalIgnoreCase)))
                throw new IOException("Registry export failed. Rule skipped.");
        }
        return folder;
    }
}
