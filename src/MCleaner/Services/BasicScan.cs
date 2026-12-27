using MCleaner.Models;

namespace MCleaner.Services;

// Basic mode never consumes custom rules, registry targets, or user document folders.
internal static class BasicScan
{
    internal const string Temp = "Old temporary files (.tmp, 7+ days)";
    internal const string Logs = "Temporary logs (14+ days)";
    internal const string Dumps = "App crash reports (30+ days)";

    internal static List<CleanerEntry> Entries(string local)
    {
        if (!Path.IsPathFullyQualified(local) || !Directory.Exists(local)) throw new IOException();
        var entries = new List<CleanerEntry>();
        void Add(string name, string directory, string pattern, FileKeyFlag flag, string? warning = null)
        {
            var root = Path.Combine(local, directory);
            if (!Directory.Exists(root) || File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint)) return;
            entries.Add(new CleanerEntry { Name = name, Warning = warning,
                FileKeys = [new FileKeyEntry { Path = root, Pattern = pattern, Flag = flag }] });
        }
        Add(Temp, "Temp", "*.tmp", FileKeyFlag.Recurse);
        Add(Logs, "Temp", "*.log", FileKeyFlag.Recurse, "Keep if troubleshooting an installation.");
        Add(Dumps, "CrashDumps", "*.dmp", FileKeyFlag.None, "Keep if diagnosing a crash.");
        return entries;
    }

    internal static void Filter(ScanResult result, DateTime now, CancellationToken token)
    {
        var (extension, days) = result.Entry.Name switch
        {
            Temp => (".tmp", 7), Logs => (".log", 14), Dumps => (".dmp", 30),
            _ => throw new InvalidOperationException("Unknown basic category")
        };
        var cutoff = now.AddDays(-days);
        result.FilesToDelete.RemoveAll(path =>
        {
            token.ThrowIfCancellationRequested();
            bool keep = !path.EndsWith(extension, StringComparison.OrdinalIgnoreCase) ||
                !result.FileWriteTimesUtc.TryGetValue(path, out var stamp) || stamp >= cutoff;
            if (!keep)
            {
                try { keep = (File.GetAttributes(path) & (FileAttributes.ReadOnly | FileAttributes.System | FileAttributes.ReparsePoint)) != 0; }
                catch (IOException) { keep = true; }
                catch (UnauthorizedAccessException) { keep = true; }
            }
            if (keep) { result.FileSizes.Remove(path); result.FileWriteTimesUtc.Remove(path); }
            return keep;
        });
        result.TotalBytes = result.FilesToDelete.Sum(path => result.FileSizes[path]);
    }
}
