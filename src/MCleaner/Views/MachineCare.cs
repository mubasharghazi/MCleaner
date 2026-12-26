using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using MCleaner.Services;
using MCleaner.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;

namespace MCleaner.Views;

internal sealed partial class MachineCare : UserControl
{
    private readonly StackPanel panel = new() { Spacing = 14, Padding = new Thickness(4, 4, 16, 16) };
    private readonly TextBlock report = new() { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
    private readonly ComboBox plans = new() { Header = "Available Windows power plans", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Dictionary<string, Guid> ids = new();
    private Guid? previous;
    private bool running;

    public MachineCare(bool hardware, Action startup)
    {
        Content = panel;
        panel.Children.Add(new TextBlock { Text = hardware ? "System Information Tool" : "Performance Optimizer", FontSize = 20 });
        panel.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Text = hardware
            ? "Read hardware details locally. This report does not request serial numbers, device IDs or network addresses."
            : "Reduce startup load or change the active Windows power plan. Higher performance may increase heat and battery use. Only plans supported by this PC are shown." });
        AutomationProperties.SetLiveSetting(report, AutomationLiveSetting.Polite);
        if (hardware)
        {
            Add("Read system information", ReadHardware);
            Add("Open full Windows System Information", () => Open("msinfo32.exe"));
        }
        else
        {
            Add("Review startup apps", () => { startup(); return Task.CompletedTask; });
            Add("Refresh power plans and startup count", RefreshPlans);
            panel.Children.Add(plans);
            Add("Apply selected plan", () => Apply(false));
            Add("Restore previous plan", () => Apply(true));
            Add("Open Task Manager", () => Open("Taskmgr.exe"));
        }
        panel.Children.Add(report);
    }

    private void Add(string name, Func<Task> action)
    {
        var button = new Button { Content = name };
        button.Click += async (_, _) =>
        {
            if (running) return;
            running = true;
            button.IsEnabled = false;
            try { await action(); }
            catch { report.Text = "Windows could not complete this action. Check local permissions and try again."; }
            finally { running = false; button.IsEnabled = true; }
        };
        panel.Children.Add(button);
    }

    private static Task Open(string name)
    {
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, name)) { UseShellExecute = true })?.Dispose();
        return Task.CompletedTask;
    }

    private static async Task<string> Read(string exe, params string[] args)
    {
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, exe))
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        if (exe.EndsWith("powershell.exe")) info.StandardOutputEncoding = Encoding.UTF8;
        foreach (var value in args) info.ArgumentList.Add(value);
        using var process = Process.Start(info) ?? throw new IOException();
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        using var timer = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        try { await process.WaitForExitAsync(timer.Token); }
        catch (OperationCanceledException) { if (!process.HasExited) process.Kill(true); throw; }
        await errors;
        if (process.ExitCode != 0) throw new IOException();
        return (await output).Trim();
    }

    private const string IdPattern = @"\b[\da-fA-F]{8}-(?:[\da-fA-F]{4}-){3}[\da-fA-F]{12}\b";
    private static async Task<Guid> Active() => Guid.Parse(Regex.Match(await Read("powercfg.exe", "/getactivescheme"), IdPattern).Value);

    private async Task RefreshPlans()
    {
        plans.Items.Clear();
        ids.Clear();
        var active = await Active();
        foreach (var line in (await Read("powercfg.exe", "/list")).Split('\n'))
        {
            var match = Regex.Match(line, IdPattern);
            if (!match.Success) continue;
            var id = Guid.Parse(match.Value);
            var label = line[(match.Index + match.Length)..].Trim(' ', '\r', '*', '(', ')') + " · " + match.Value[..8];
            ids[label] = id;
            plans.Items.Add(label);
            if (id == active) plans.SelectedItem = label;
        }
        var count = (await Task.Run(StartupManagerService.LoadAll)).Count(x => x.IsEnabled);
        report.Text = $"Active plan: {plans.SelectedItem ?? active.ToString()}\nEnabled startup entries detected: {count}. Disable only apps you recognize.\nRestore is available in this session only.";
    }

    private async Task Apply(bool undo)
    {
        Guid? target = undo ? previous : plans.SelectedItem is string key && ids.TryGetValue(key, out var chosen) ? chosen : null;
        if (!target.HasValue) { report.Text = undo ? "No previous plan in this session." : "Refresh plans and select one first."; return; }
        var before = await Active();
        if (before == target) { report.Text = "This plan is already active."; return; }
        var dialog = new ContentDialog { XamlRoot = XamlRoot, Title = "Change Windows power plan?", Content = $"{ids.FirstOrDefault(x => x.Value == target).Key ?? target.ToString()}\nThe change stays active after MCleaner closes.", PrimaryButtonText = "Apply", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Close };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        if (await Active() != before) { report.Text = "Windows changed the active plan. Refresh and retry."; return; }
        await Read("powercfg.exe", "/setactive", target.Value.ToString());
        previous = before;
        if (await Active() != target) { report.Text = "Windows did not activate the requested plan."; return; }
        await RefreshPlans();
    }

    private async Task ReadHardware()
    {
        var summary = await Task.Run(SystemInfoService.GetSnapshot);
        report.Text = $"{summary.OsName} · build {Environment.OSVersion.Version.Build}\n{summary.CpuName} · {Environment.ProcessorCount} logical processors · {RuntimeInformation.OSArchitecture}\nReading devices…";
        const string query = """
            [Console]::OutputEncoding = [System.Text.Encoding]::UTF8
            $ErrorActionPreference='Stop'
            function Show($name,$class,$fields) {
                try {
                    $rows = Get-CimInstance -ClassName $class -Property $fields | Select-Object -Property $fields
                    if ($rows) { $name; ($rows | Format-List | Out-String -Width 140).Trim(); '' } else { "$name unavailable" }
                } catch { "$name unavailable" }
            }
            Show 'Computer' Win32_ComputerSystem @('Manufacturer','Model','TotalPhysicalMemory')
            Show 'Mainboard' Win32_BaseBoard @('Manufacturer','Product')
            Show 'Firmware' Win32_BIOS @('Manufacturer','SMBIOSBIOSVersion')
            Show 'CPU' Win32_Processor @('Name','NumberOfCores','NumberOfLogicalProcessors','MaxClockSpeed')
            Show 'Memory modules (bytes)' Win32_PhysicalMemory @('Manufacturer','Capacity','ConfiguredClockSpeed')
            Show 'Graphics' Win32_VideoController @('Name','DriverVersion','CurrentHorizontalResolution','CurrentVerticalResolution')
            Show 'Storage (bytes)' Win32_DiskDrive @('Model','Size','InterfaceType')
            Show 'Battery' Win32_Battery @('Name','EstimatedChargeRemaining')
            """;
        try
        {
            var devices = await Read(@"WindowsPowerShell\v1.0\powershell.exe", "-NoProfile", "-NonInteractive", "-Command", query);
            report.Text = report.Text.Replace("Reading devices…", "\n" + devices);
        }
        catch { report.Text = report.Text.Replace("Reading devices…", "CIM unavailable. Open Windows System Information for details."); }
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
            report.Text += $"\n{drive.Name}  {ScanResult.FormatBytes(drive.AvailableFreeSpace)} free of {ScanResult.FormatBytes(drive.TotalSize)}";
    }
}
