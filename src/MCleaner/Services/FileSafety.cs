using Microsoft.VisualBasic.FileIO;
using System.Security.Cryptography;

namespace MCleaner.Services;

internal static class FileSafety
{
    public static bool Protected(string path) => new CleaningService(new CleanerHost()).IsFileProtected(path);

    public static void Recycle(string path, long expected, DateTime modified, string? keep = null)
    {
        var file = new FileInfo(path);
        if (!file.Exists || file.Length != expected || file.LastWriteTime != modified || Protected(path) ||
            (file.Attributes & (FileAttributes.System | FileAttributes.ReparsePoint | FileAttributes.ReadOnly)) != 0 ||
            new DriveInfo(Path.GetPathRoot(file.FullName)!).DriveType != DriveType.Fixed)
            throw new IOException("File changed, protected or not on a local fixed drive. Scan again.");
        if (keep != null)
        {
            using var original = File.OpenRead(keep);
            using var copy = File.OpenRead(path);
            if (string.Equals(keep, path, StringComparison.OrdinalIgnoreCase) || !SHA256.HashData(original).SequenceEqual(SHA256.HashData(copy)))
                throw new IOException("Copies no longer match. Scan again.");
        }
        FileSystem.DeleteFile(path, UIOption.AllDialogs, RecycleOption.SendToRecycleBin, UICancelOption.ThrowException);
    }
}
