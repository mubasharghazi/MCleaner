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
