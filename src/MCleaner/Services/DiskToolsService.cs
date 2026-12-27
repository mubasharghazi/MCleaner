using System.Security.Cryptography;
using MCleaner.Models;

namespace MCleaner.Services;

public sealed class LargeFileEntry
{
    public string Name { get; init; } = "";
    public string FullPath { get; init; } = "";
    public string Folder { get; init; } = "";
    public long SizeBytes { get; init; }
    public DateTime LastModified { get; init; }

    public string SizeText => ScanResult.FormatBytes(SizeBytes);
    public string ModifiedText => LastModified.ToString("yyyy-MM-dd");
}

public sealed class DuplicateFileEntry
{
    public string Name { get; init; } = "";
    public string FullPath { get; init; } = "";
    public string Folder { get; init; } = "";
    public string HashPrefix { get; init; } = "";
    public long SizeBytes { get; init; }
    public DateTime Modified { get; init; }
    public string KeepPath { get; init; } = "";
    public bool CanRemove => !IsPrimaryCopy;
    public bool IsPrimaryCopy { get; init; }

    public string SizeText => ScanResult.FormatBytes(SizeBytes);
    public string BadgeText => IsPrimaryCopy ? "Original" : "Duplicate";
}

public sealed class DiskFolderEntry
{
    public string Name { get; init; } = "";
    public string FullPath { get; init; } = "";
    public long SizeBytes { get; init; }
    public int FileCount { get; init; }
    public double SharePercent { get; init; }

    public string SizeText => ScanResult.FormatBytes(SizeBytes);
    public string ShareText => $"{SharePercent:0.0}%";
    public string FilesText => $"{FileCount:N0} files";
}

public static class DiskToolsService
{
    public static List<LargeFileEntry> FindLargeFiles(
        IEnumerable<string> roots,
        long minBytes = 50L * 1024 * 1024,
        int maxResults = 60,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (maxResults <= 0) return [];
        var found = new PriorityQueue<LargeFileEntry, long>();
        var opts = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System
        };

        foreach (var root in roots.Where(r => !string.IsNullOrWhiteSpace(r) && Directory.Exists(r)))
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(root, "*", opts))
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        var info = new FileInfo(file);
                        if (info.Length >= minBytes && (found.Count < maxResults || info.Length > found.Peek().SizeBytes))
                        {
                            found.Enqueue(new LargeFileEntry
                            {
                                Name = info.Name,
                                FullPath = info.FullName,
                                Folder = info.DirectoryName ?? "",
                                SizeBytes = info.Length,
                                LastModified = info.LastWriteTime
                            }, info.Length);
                            if (found.Count > maxResults) found.Dequeue();
                        }
                    }
                    catch (OperationCanceledException) { throw; }
                    catch { }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { }
        }

        ct.ThrowIfCancellationRequested();
        return found.UnorderedItems.Select(x => x.Element)
            .OrderByDescending(f => f.SizeBytes)
            .Take(maxResults)
            .ToList();
    }

    public static List<DuplicateFileEntry> FindDuplicates(
        string rootFolder,
        long minBytes = 1024 * 1024,
        int maxGroups = 40,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(rootFolder) || !Directory.Exists(rootFolder))
            return [];

        var bySize = new Dictionary<long, List<FileInfo>>();
        var opts = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System
        };

        try
        {
            foreach (var path in Directory.EnumerateFiles(rootFolder, "*", opts))
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    var fi = new FileInfo(path);
                    if (fi.Length < minBytes) continue;
                    if (!bySize.TryGetValue(fi.Length, out var bucket))
                        bySize[fi.Length] = bucket = [];
                    bucket.Add(fi);
                }
                catch (OperationCanceledException) { throw; }
                catch { }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch { }

        var results = new List<DuplicateFileEntry>();
        int groups = 0;

        foreach (var sizeBucket in bySize.Where(kv => kv.Value.Count > 1).OrderByDescending(kv => kv.Key))
        {
            ct.ThrowIfCancellationRequested();
            if (groups >= maxGroups) break;

            var byHash = new Dictionary<string, List<FileInfo>>(StringComparer.Ordinal);
            foreach (var fi in sizeBucket.Value)
            {
                ct.ThrowIfCancellationRequested();
                var hash = ComputeSha256(fi.FullName, ct);
                if (hash is null) continue;
                if (!byHash.TryGetValue(hash, out var list))
                    byHash[hash] = list = [];
                list.Add(fi);
            }

            foreach (var kv in byHash.Where(h => h.Value.Count > 1))
            {
                ct.ThrowIfCancellationRequested();
                if (groups >= maxGroups) return results;
                groups++;
                var ordered = kv.Value.OrderBy(f => f.CreationTimeUtc).ToList();
                for (int i = 0; i < ordered.Count; i++)
                {
                    var f = ordered[i];
                    results.Add(new DuplicateFileEntry
                    {
                        Name = f.Name,
                        FullPath = f.FullName,
                        Folder = f.DirectoryName ?? "",
                        HashPrefix = kv.Key[..8],
                        SizeBytes = f.Length,
                        IsPrimaryCopy = i == 0, Modified = f.LastWriteTime, KeepPath = ordered[0].FullName
                    });
                }
            }
        }

        ct.ThrowIfCancellationRequested();
        return results;
    }

    public static List<DiskFolderEntry> AnalyzeDiskSpace(string rootFolder, int maxEntries = 30, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(rootFolder) || !Directory.Exists(rootFolder))
            return [];

        var raw = new List<(string Name, string Path, long Bytes, int Count)>();
        var opts = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System
        };

        // Top-level files directly in rootFolder
        long rootFilesBytes = 0;
        int rootFilesCount = 0;
        try
        {
            foreach (var f in Directory.EnumerateFiles(rootFolder))
            {
                ct.ThrowIfCancellationRequested();
                try { rootFilesBytes += new FileInfo(f).Length; rootFilesCount++; } catch { }
            }
            if (rootFilesCount > 0)
                raw.Add(("(Root Files)", rootFolder, rootFilesBytes, rootFilesCount));
        }
        catch (OperationCanceledException) { throw; }
        catch { }

        // Each immediate subdirectory
        try
        {
            foreach (var dir in Directory.EnumerateDirectories(rootFolder))
            {
                ct.ThrowIfCancellationRequested();
                long bytes = 0;
                int count = 0;
                try
                {
                    foreach (var f in Directory.EnumerateFiles(dir, "*", opts))
                    {
                        ct.ThrowIfCancellationRequested();
                        try { bytes += new FileInfo(f).Length; count++; } catch { }
                    }
                }
                catch (OperationCanceledException) { throw; }
                catch { }

                if (bytes > 0 || count > 0)
                    raw.Add((Path.GetFileName(dir), dir, bytes, count));
            }
        }
        catch (OperationCanceledException) { throw; }
        catch { }

        ct.ThrowIfCancellationRequested();
        long total = Math.Max(1, raw.Sum(r => r.Bytes));
        return raw
            .OrderByDescending(r => r.Bytes)
            .Take(maxEntries)
            .Select(r => new DiskFolderEntry
            {
                Name = r.Name,
                FullPath = r.Path,
                SizeBytes = r.Bytes,
                FileCount = r.Count,
                SharePercent = Math.Round(r.Bytes * 100.0 / total, 1)
            })
            .ToList();
    }

    private static string? ComputeSha256(string path, CancellationToken ct)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var hash = SHA256.HashDataAsync(stream, ct).AsTask().GetAwaiter().GetResult();
            return Convert.ToHexString(hash);
        }
        catch (OperationCanceledException) { throw; }
        catch
        {
            return null;
        }
    }
}
