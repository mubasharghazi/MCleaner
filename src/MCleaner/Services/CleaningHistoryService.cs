using System.Text;
using System.Text.Json;
using MCleaner.Models;

namespace MCleaner.Services;

public sealed class CleaningHistoryRecord
{
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public int ItemsCleaned { get; set; }
    public int FilesRemoved { get; set; }
    public long BytesReclaimed { get; set; }
    public string Categories { get; set; } = "";
    public string BackupPath { get; set; } = "";
    public double DurationSeconds { get; set; }

    public string FormattedDate => Timestamp.ToString("yyyy-MM-dd HH:mm");
    public string FormattedSize => ScanResult.FormatBytes(BytesReclaimed);
    public string SummaryLine => $"{ItemsCleaned} rules · {FilesRemoved} items · {FormattedSize} reclaimed ({DurationSeconds:0.1}s)";
}

public static class CleaningHistoryService
{
    private static readonly string HistoryFile =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MCleaner", "cleaning-history.json");

    public static List<CleaningHistoryRecord> Load()
    {
        try
        {
            if (!File.Exists(HistoryFile)) return [];
            var json = File.ReadAllText(HistoryFile);
            return JsonSerializer.Deserialize<List<CleaningHistoryRecord>>(json) ?? [];
        }
        catch
        {
            return [];
        }
    }

    public static void Append(CleaningHistoryRecord record)
    {
        try
        {
            if (!AppSettings.Instance.CleanHistoryEnabled) return;
            var list = Load();
            list.Insert(0, record);
            if (list.Count > 200) list.RemoveRange(200, list.Count - 200);
            Directory.CreateDirectory(Path.GetDirectoryName(HistoryFile)!);
            File.WriteAllText(HistoryFile, JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    public static void Clear()
    {
        try
        {
            if (File.Exists(HistoryFile)) File.Delete(HistoryFile);
        }
        catch { }
    }

    public static string ExportMarkdownReport(IReadOnlyList<CleaningHistoryRecord> records)
    {
        var totalBytes = records.Sum(r => r.BytesReclaimed);
        var totalItems = records.Sum(r => r.FilesRemoved);
        var sb = new StringBuilder();
        sb.AppendLine("# MCleaner Cleaning History Report");
        sb.AppendLine($"Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss} — Made by MachXel Technologies");
        sb.AppendLine();
        sb.AppendLine($"- **Total Runs:** {records.Count}");
        sb.AppendLine($"- **Total Items Removed:** {totalItems:N0}");
        sb.AppendLine($"- **Total Space Reclaimed:** {ScanResult.FormatBytes(totalBytes)}");
        sb.AppendLine();
        sb.AppendLine("| Date | Space Reclaimed | Items | Categories | Registry Backup |");
        sb.AppendLine("|---|---:|---:|---|---|");
        foreach (var r in records)
        {
            var backup = string.IsNullOrWhiteSpace(r.BackupPath) ? "—" : string.Join(", ",
                r.BackupPath.Split("; ", StringSplitOptions.RemoveEmptyEntries).Select(path => Path.GetFileName(path)));
            sb.AppendLine($"| {r.FormattedDate} | {r.FormattedSize} | {r.FilesRemoved:N0} | {r.Categories} | {backup} |");
        }

        var reportsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MCleaner", "Reports");
        Directory.CreateDirectory(reportsDir);
        var path = Path.Combine(reportsDir, $"MCleaner-Report-{DateTime.Now:yyyyMMdd-HHmmss}.md");
        File.WriteAllText(path, sb.ToString());
        return path;
    }
}
