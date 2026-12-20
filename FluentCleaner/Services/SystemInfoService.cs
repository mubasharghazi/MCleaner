using System.Security.Principal;
using Microsoft.Win32;

namespace FluentCleaner.Services;

/// <summary>
/// Lightweight, NativeAOT-safe hardware and OS summary for the classic CCleaner-style header bar.
/// Reads directly from the Windows registry and CLR memory info with zero WMI overhead.
/// </summary>
public static class SystemInfoService
{
    public sealed record Snapshot(string OsName, string CpuName, string RamText, bool IsAdmin)
    {
        public string SummaryLine => $"{OsName}  ·  {CpuName}  ·  {RamText}";
    }

    public static Snapshot GetSnapshot()
    {
        return new Snapshot(
            OsName: ReadOsName(),
            CpuName: ReadCpuName(),
            RamText: ReadRamText(),
            IsAdmin: CheckIsAdmin());
    }

    private static string ReadOsName()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            var product = key?.GetValue("ProductName") as string ?? "Windows";
            var displayVersion = key?.GetValue("DisplayVersion") as string ?? "";
            var buildStr = key?.GetValue("CurrentBuildNumber") as string;

            if (int.TryParse(buildStr, out var build) && build >= 22000 && product.Contains("Windows 10", StringComparison.OrdinalIgnoreCase))
                product = product.Replace("Windows 10", "Windows 11", StringComparison.OrdinalIgnoreCase);

            var arch = Environment.Is64BitOperatingSystem ? "64-bit" : "32-bit";
            return string.IsNullOrWhiteSpace(displayVersion)
                ? $"{product} ({arch})"
                : $"{product} {displayVersion} ({arch})";
        }
        catch
        {
            return $"Windows {(Environment.Is64BitOperatingSystem ? "64-bit" : "32-bit")}";
        }
    }

    private static string ReadCpuName()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            var raw = (key?.GetValue("ProcessorNameString") as string)?.Trim();
            if (!string.IsNullOrWhiteSpace(raw))
            {
                // Collapse repeated spaces common in Intel/AMD registry strings
                var parts = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                return string.Join(' ', parts);
            }
        }
        catch { }

        return $"{Environment.ProcessorCount}-Core Processor";
    }

    private static string ReadRamText()
    {
        try
        {
            var bytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
            if (bytes > 0)
            {
                var gb = Math.Round(bytes / (1024.0 * 1024.0 * 1024.0), 1);
                return $"{gb:0.#} GB RAM";
            }
        }
        catch { }

        return "";
    }

    private static bool CheckIsAdmin()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }
}
