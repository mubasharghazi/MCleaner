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
