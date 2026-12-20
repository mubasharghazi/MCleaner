using Microsoft.Win32;

namespace MCleaner.Services;

public sealed class StartupItem
{
    public string Name { get; set; } = "";
    public string Command { get; set; } = "";
    public string Location { get; set; } = "";
    public string Scope { get; set; } = "";   // HKCU, HKLM, Folder
    public bool IsEnabled { get; set; } = true;
    public string RegistrySubKey { get; set; } = "";
    public string ApprovedSubKey { get; set; } = "";
    public string FilePath { get; set; } = "";

    public string StateLabel => IsEnabled ? "Enabled" : "Disabled";
}

public static class StartupManagerService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedRunPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    public static List<StartupItem> LoadAll()
    {
        var items = new List<StartupItem>();
        ReadRegistryScope(Registry.CurrentUser, "HKCU", "Current User (Registry)", items);
        ReadRegistryScope(Registry.LocalMachine, "HKLM", "All Users (Registry)", items);
        ReadStartupFolder(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Current User (Startup Folder)", items);
        return items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static void ReadRegistryScope(RegistryKey hive, string scope, string location, List<StartupItem> output)
    {
        try
        {
            using var runKey = hive.OpenSubKey(RunKeyPath);
            if (runKey is null) return;

            using var approvedKey = hive.OpenSubKey(ApprovedRunPath);

            foreach (var name in runKey.GetValueNames())
            {
                if (string.IsNullOrWhiteSpace(name)) continue;
                var cmd = runKey.GetValue(name)?.ToString() ?? "";
                bool enabled = true;
                if (approvedKey?.GetValue(name) is byte[] bytes && bytes.Length > 0)
                    enabled = bytes[0] == 2 || bytes[0] == 6;

                output.Add(new StartupItem
                {
                    Name = name,
                    Command = cmd,
                    Location = location,
                    Scope = scope,
                    IsEnabled = enabled,
                    RegistrySubKey = RunKeyPath,
                    ApprovedSubKey = ApprovedRunPath,
                    FilePath = ExtractExecutablePath(cmd)
                });
            }
        }
        catch { }
    }

    private static void ReadStartupFolder(string folder, string location, List<StartupItem> output)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return;
            foreach (var file in Directory.EnumerateFiles(folder))
            {
                var name = Path.GetFileName(file);
                if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                bool disabled = name.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase);
                output.Add(new StartupItem
                {
                    Name = disabled ? name[..^9] : name,
                    Command = file,
                    Location = location,
                    Scope = "Folder",
                    IsEnabled = !disabled,
                    FilePath = file
                });
            }
        }
        catch { }
    }

    public static bool Toggle(StartupItem item)
    {
        try
        {
            var nextEnabled = !item.IsEnabled;
            if (item.Scope == "Folder")
            {
                var target = nextEnabled && item.FilePath.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase)
                    ? item.FilePath[..^9]
                    : item.FilePath + ".disabled";
                File.Move(item.FilePath, target, overwrite: false);
                item.FilePath = target;
                item.Command = target;
                item.IsEnabled = nextEnabled;
                return true;
            }

            var hive = item.Scope == "HKLM" ? Registry.LocalMachine : Registry.CurrentUser;
            using var approved = hive.CreateSubKey(item.ApprovedSubKey);
            if (approved is null) return false;

            // Standard Windows StartupApproved 12-byte binary state (02 = enabled, 03 = disabled)
            var state = new byte[12];
            state[0] = (byte)(nextEnabled ? 0x02 : 0x03);
            approved.SetValue(item.Name, state, RegistryValueKind.Binary);
            item.IsEnabled = nextEnabled;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string ExtractExecutablePath(string command)
    {
        var trimmed = command.Trim();
        if (trimmed.StartsWith('"'))
        {
            var end = trimmed.IndexOf('"', 1);
            return end > 1 ? trimmed[1..end] : trimmed.Trim('"');
        }
        var space = trimmed.IndexOf(' ');
        return space > 0 ? trimmed[..space] : trimmed;
    }
}
