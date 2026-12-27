using MCleaner.Models;
using MCleaner.Services;

var folder = Directory.CreateTempSubdirectory("MCleaner-test-");
try
{
    var sample = Path.Combine(folder.FullName, "fixture.tmp");
    var rules = Path.Combine(folder.FullName, "fixture.ini");
    File.WriteAllBytes(sample, new byte[1234]);
    File.WriteAllText(rules, $"[Test]\nLangSecRef=3025\nDetectFile={folder.FullName}\nFileKey1={folder.FullName}|fixture.tmp\n");
    var entry = (await new Winapp2Parser().ParseFileAsync(rules)).Single();
    var host = new TestHost();
    var service = new CleaningService(host);
    var result = await service.AnalyzeAsync(entry);
    if (result.TotalBytes != 1234 || !File.Exists(sample)) throw new Exception("Invalid dry run");
    host.Rules.Add("RULE|Test");
    if ((await service.AnalyzeAsync(entry)).TotalBytes != 0 || (await service.CleanAsync(result)).count != 0) throw new Exception("Exclusion ignored");
    host.Rules.Clear();
    result.RegistryToDelete.Add(new() { KeyPath = "INVALID\\Fixture" });
    try { await service.CleanAsync(result); throw new Exception("Missing backup gate"); }
    catch (IOException) when (host.Attempted && File.Exists(sample)) { }
    Console.WriteLine("PASS: dry run, exclusion and backup gate");

    // changed-since-scan guard, with REMOVESELF so pruning is covered too
    foreach (var change in new[] { "none", "size", "time" })
    {
        var target = folder.CreateSubdirectory("target-" + change);
        var empty = target.CreateSubdirectory("empty");
        var file = Path.Combine(target.FullName, "fixture.tmp");
        var iniPath = Path.Combine(folder.FullName, change + ".ini");
        var written = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.WriteAllBytes(file, new byte[100]);
        File.SetLastWriteTimeUtc(file, written);
        File.WriteAllText(iniPath, $"[{change}]\nLangSecRef=3025\nDetectFile={target.FullName}\nFileKey1={target.FullName}|*|REMOVESELF\n");

        var scan = await service.AnalyzeAsync((await new Winapp2Parser().ParseFileAsync(iniPath)).Single());
        if (scan.FilesToDelete.Count != 1) throw new Exception($"{change}: file not scanned");

        if (change == "size")
        {
            File.WriteAllBytes(file, new byte[101]);
            File.SetLastWriteTimeUtc(file, written);      // only the size differs
        }
        if (change == "time") File.SetLastWriteTimeUtc(file, written.AddMinutes(1));

        var cleaned = await service.CleanAsync(scan);
        if (change == "none")
        {
            if (cleaned != (1, 100L) || Directory.Exists(target.FullName)) throw new Exception("Unchanged file not cleaned and pruned");
        }
        else if (cleaned != (0, 0L) || !File.Exists(file) || !Directory.Exists(empty.FullName))
            throw new Exception($"{change}: changed file not preserved or folders pruned");
    }
    Console.WriteLine("PASS: unchanged cleaned, changed size/time skipped without pruning");
    var fixture = folder.CreateSubdirectory("limits");
    for (var pair = 0; pair < 45; pair++)
        foreach (var suffix in new[] { "a", "b" })
            File.WriteAllBytes(Path.Combine(fixture.FullName, pair + suffix), [(byte)pair]);
    var duplicates = DiskToolsService.FindDuplicates(fixture.FullName, 1);
    if (duplicates.Count != 80 || duplicates.Count(f => f.IsPrimaryCopy) != 40) throw new Exception("Group cap");
    File.WriteAllBytes(Path.Combine(fixture.FullName, "largest"), new byte[512]);
    var largest = DiskToolsService.FindLargeFiles([fixture.FullName], 1, 5);
    if (largest.Count != 5 || largest.First().SizeBytes != 512) throw new Exception("Top files");
    var cancelled = new CancellationToken(true);
    static void ExpectCancelled(Action run)
    {
        try { run(); throw new Exception("Cancellation swallowed"); }
        catch (OperationCanceledException) { }
    }
    ExpectCancelled(() => DiskToolsService.FindLargeFiles([fixture.FullName], ct: cancelled));
    ExpectCancelled(() => DiskToolsService.FindDuplicates(fixture.FullName, ct: cancelled));
    ExpectCancelled(() => DiskToolsService.AnalyzeDiskSpace(fixture.FullName, ct: cancelled));
    Console.WriteLine("PASS: 40-group limit, bounded largest files, all three cancellation paths");
    var now = DateTime.UtcNow;
    var temp = folder.CreateSubdirectory("Temp");
    var dumps = folder.CreateSubdirectory("CrashDumps");
    foreach (var (dir, pattern, days) in new[] { (temp, ".tmp", 7), (temp, ".log", 14), (dumps, ".dmp", 30) })
    {
        foreach (var age in new[] { days - 1, days + 1 })
        {
            var file = Path.Combine(dir.FullName, age + pattern);
            File.WriteAllBytes(file, new byte[57]);
            File.SetLastWriteTimeUtc(file, now.AddDays(-age));
        }
    }
    var entries = BasicScan.Entries(folder.FullName);
    if (entries.Count != 3) throw new Exception("Basic scope");
    foreach (var rule in entries)
    {
        var scan = await service.AnalyzeAsync(rule);
        BasicScan.Filter(scan, now, default);
        if (scan.TotalBytes != 57 || scan.FilesToDelete.Count != 1 || scan.RegistryToDelete.Count != 0 ||
            !File.Exists(scan.FilesToDelete.Single())) throw new Exception("Basic age filter");
    }
    if (temp.GetFiles().Length != 4 || dumps.GetFiles().Length != 2) throw new Exception("Preview modified fixture");
    Console.WriteLine("PASS: Basic preview, seven, fourteen and thirty day filters, no registry or deletions");
}
finally { folder.Delete(true); }

sealed class TestHost : ICleanerHost
{
    public List<string> Rules { get; } = [];
    public bool Attempted { get; private set; }
    public IEnumerable<string> GlobalExclusions => Rules;
    public IEnumerable<string> CookieDomainsToKeep => [];
    public string BackupRegistry(IEnumerable<RegistryItemToDelete> items, CancellationToken token)
    {
        Attempted = true;
        throw new IOException("Simulated backup failure");
    }
    public string DeletedFile(string path) => path;
    public string DeletedRegistry(string item) => item;
    public string CleanedCookies(int count, string path) => path;
}
