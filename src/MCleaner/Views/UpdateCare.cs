using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace MCleaner.Views;

/// <summary>
/// Driver updates (Windows Update Agent, scan only) and software updates (WinGet).
/// Nothing runs until the user presses a button, and every change is confirmed first.
/// </summary>
internal sealed partial class UpdateCare : UserControl
{
    private const string OptionalUpdatesUri = "ms-settings:windowsupdate-optionalupdates";
    private const int NoApplicationsFound = unchecked((int)0x8A150014);
    private const int UpdateNotApplicable = unchecked((int)0x8A15002B);

    private sealed record Driver(string Title, string Details);
    private sealed record Package(string Name, string Id, string Version, string Available);

    private readonly Button _driverScan;
    private readonly ProgressRing _driverRing = NewRing();
    private readonly TextBlock _driverStatus = NewStatus("Not scanned yet.");
    private readonly StackPanel _driverList = new() { Spacing = 8 };

    private readonly Button _softwareScan;
    private readonly ProgressRing _softwareRing = NewRing();
    private readonly TextBlock _softwareStatus = NewStatus("Not checked yet.");
    private readonly StackPanel _softwareList = new() { Spacing = 8 };

    private bool _driverBusy;
    private bool _softwareBusy;
    private bool _dialogOpen;

    public UpdateCare()
    {
        _driverScan = NewButton("Scan for driver updates", "Scan Windows Update for driver updates");
        _driverScan.Click += async (_, _) => await ScanDriversAsync();

        var openOptional = NewButton("Open Optional updates", "Open Windows Optional updates settings");
        openOptional.Click += (_, _) => OpenOptionalUpdates();

        _softwareScan = NewButton("Check for software updates", "Check WinGet for software updates");
        _softwareScan.Click += async (_, _) => await ScanSoftwareAsync();

        var root = new StackPanel { Spacing = 24 };
        root.Children.Add(Section("Driver Updater",
            "Scans with Windows Update. MCleaner never installs drivers itself: you select and install each one in Windows Optional updates.",
            [_driverScan, openOptional, _driverRing], _driverStatus, _driverList, "Available driver updates"));
        root.Children.Add(Section("Software Updater",
            "Checks the WinGet community source through Microsoft WinGet. Packages are upgraded one at a time, only after you confirm.",
            [_softwareScan, _softwareRing], _softwareStatus, _softwareList, "Available software updates"));
        Content = root;
    }

    // --- drivers -------------------------------------------------------------

    private async Task ScanDriversAsync()
    {
        if (_driverBusy) return;
        SetDriverBusy(true);
        _driverList.Children.Clear();
        Report(_driverStatus, "Scanning Windows Update. This can take several minutes...");
        try
        {
            var (drivers, partial) = await Task.Run(SearchDrivers);
            foreach (var driver in drivers)
            {
                var install = NewButton("Install in Windows", $"Install driver {driver.Title} using Windows Optional updates");
                install.Click += async (_, _) => await InstallDriverAsync(driver);
                _driverList.Children.Add(Row(driver.Title, driver.Details, install));
            }

            var summary = drivers.Count == 0
                ? "Windows Update returned no pending driver updates."
                : $"{drivers.Count} driver update(s) found.";
            if (partial) summary += " The scan completed with errors, so results may be incomplete.";
            Report(_driverStatus, summary);
        }
        catch (Exception ex)
        {
            Report(_driverStatus, $"Driver scan failed (0x{ex.HResult:X8}): {ex.Message}");
        }
        finally { SetDriverBusy(false); }
    }

    private void SetDriverBusy(bool busy)
    {
        _driverBusy = busy;
        _driverScan.IsEnabled = !busy;
        _driverRing.IsActive = busy;
    }

    private async Task InstallDriverAsync(Driver driver)
    {
        var approved = await ConfirmAsync("Install this driver in Windows?",
            $"{driver.Title}\n{driver.Details}\n\nWindows Optional updates will open. Under Driver updates, select only this driver, then choose Download & install.",
            "Open Windows");
        if (approved) OpenOptionalUpdates();
    }

    private void OpenOptionalUpdates()
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo(OptionalUpdatesUri) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            Report(_driverStatus, $"Could not open Settings: {ex.Message} Go to Settings > Windows Update > Advanced options > Optional updates.");
        }
    }

    private static (List<Driver> Drivers, bool Partial) SearchDrivers()
    {
        using var session = Dispatch.Create("Microsoft.Update.Session");
        using var searcher = session.Object("CreateUpdateSearcher");
        using var result = searcher.Object("Search", "IsInstalled=0 and Type='Driver' and IsHidden=0");

        // OperationResultCode: 2 = succeeded, 3 = succeeded with errors
        var code = result.Number("ResultCode");
        if (code is not (2 or 3))
            throw new InvalidOperationException($"Windows Update search did not succeed (result code {code}).");

        using var updates = result.Object("Updates");
        var drivers = new List<Driver>();
        var count = updates.Number("Count");
        for (var i = 0; i < count; i++)
        {
            using var update = updates.Object("Item", i);
            var details = string.Join(" · ", new[]
            {
                update.Text("DriverProvider"), update.Text("DriverClass"), update.Text("DriverModel")
            }.Where(s => !string.IsNullOrWhiteSpace(s)));
            drivers.Add(new Driver(update.Text("Title"), details));
        }
        return (drivers, code == 3);
    }

    // --- software ------------------------------------------------------------

    private async Task ScanSoftwareAsync()
    {
        if (_softwareBusy) return;
        SetSoftwareBusy(true);
        _softwareList.Children.Clear();
        Report(_softwareStatus, "Checking for software updates...");
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            var (exit, output) = await RunWinGetAsync(
                ["upgrade", "--source", "winget", "--disable-interactivity"], timeout.Token);
            if (exit is not (0 or NoApplicationsFound or UpdateNotApplicable))
            {
                Report(_softwareStatus, $"WinGet failed (0x{exit:X8}). {Tail(output)}");
                return;
            }

            var (packages, skipped, tables) = ParseUpgrades(output);
            foreach (var package in packages)
            {
                var upgrade = NewButton("Upgrade", $"Upgrade {package.Name}, package {package.Id}");
                var row = Row(package.Name, $"{package.Id} · {package.Version} → {package.Available}", upgrade);
                upgrade.Click += async (_, _) => await UpgradeAsync(package, row);
                _softwareList.Children.Add(row);
            }

            var summary = packages.Count > 0
                ? $"{packages.Count} software update(s) listed."
                : tables == 0 && exit == 0
                    ? $"No upgrade table was returned. WinGet said: {Tail(output)}"
                    : "No software updates can be listed.";
            if (skipped > 0)
                summary += $" {skipped} entry(ies) skipped because WinGet shortened or did not give an exact package ID.";
            Report(_softwareStatus, summary);
        }
        catch (OperationCanceledException)
        {
            Report(_softwareStatus, "WinGet did not answer within 3 minutes. Run 'winget upgrade' in Terminal to check for prompts.");
        }
        catch (Exception ex)
        {
            Report(_softwareStatus, $"Software check failed: {ex.Message}");
        }
        finally { SetSoftwareBusy(false); }
    }

    private async Task UpgradeAsync(Package package, FrameworkElement row)
    {
        if (_softwareBusy) return;
        var approved = await ConfirmAsync("Upgrade this package?",
            $"{package.Name}\nPackage ID: {package.Id}\n{package.Version} → {package.Available}\n\n" +
            "Close the application first. By continuing you accept the package's license agreements. " +
            "The installer may show its own windows, ask for administrator permission, or require a restart.",
            "Accept and upgrade");
        if (!approved || _softwareBusy) return;

        SetSoftwareBusy(true);
        Report(_softwareStatus, $"Upgrading {package.Id}. Follow any installer prompts...");
        try
        {
            // no timeout: killing an installer half way can break the application
            var (exit, output) = await RunWinGetAsync(
                ["upgrade", "--id", package.Id, "--exact", "--source", "winget",
                 "--accept-package-agreements", "--disable-interactivity"], CancellationToken.None);
            if (exit == 0)
            {
                _softwareList.Children.Remove(row);
                Report(_softwareStatus, $"WinGet reported a successful upgrade of {package.Id}. Restart if the installer asked you to.");
            }
            else
                Report(_softwareStatus, $"Upgrade of {package.Id} did not complete (0x{exit:X8}). {Tail(output)}");
        }
        catch (Exception ex)
        {
            Report(_softwareStatus, $"Upgrade of {package.Id} failed: {ex.Message}");
        }
        finally { SetSoftwareBusy(false); }
    }

    private void SetSoftwareBusy(bool busy)
    {
        _softwareBusy = busy;
        _softwareScan.IsEnabled = !busy;
        _softwareRing.IsActive = busy;
        foreach (var row in _softwareList.Children.OfType<Grid>())
            foreach (var button in row.Children.OfType<Button>())
                button.IsEnabled = !busy;
    }

    private static async Task<(int Exit, string Output)> RunWinGetAsync(string[] arguments, CancellationToken token)
    {
        // full path to the app execution alias, never a PATH lookup or a shell
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            @"Microsoft\WindowsApps\winget.exe");
        if (!File.Exists(path))
            throw new FileNotFoundException("WinGet was not found. Install or repair 'App Installer' from Microsoft Store.");

        var info = new ProcessStartInfo(path)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);

        using var process = Process.Start(info) ?? throw new InvalidOperationException("WinGet could not be started.");
        var output = process.StandardOutput.ReadToEndAsync(token);
        var error = process.StandardError.ReadToEndAsync(token);
        try
        {
            await process.WaitForExitAsync(token);
            return (process.ExitCode, await output + Environment.NewLine + await error);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { }
            throw;
        }
    }

    // WinGet has no machine readable output here. Headers are localized, so columns come from the
    // header word positions above each dashed line: Name, Id, Version, Available.
    private static (List<Package> Packages, int Skipped, int Tables) ParseUpgrades(string output)
    {
        var lines = output.Split('\n').Select(l => l.TrimEnd('\r'))
            .Select(l => l[(l.LastIndexOf('\r') + 1)..].TrimEnd()).ToArray();
        var packages = new List<Package>();
        var skipped = 0;
        var tables = 0;
        for (var i = 1; i < lines.Length; i++)
        {
            if (lines[i].Length < 10 || lines[i].Any(c => c != '-')) continue;
            var columns = Regex.Matches(lines[i - 1], @"\S+").Select(m => ColumnWidth(lines[i - 1][..m.Index])).ToArray();
            if (columns.Length < 4) continue;
            tables++;

            for (var j = i + 1; j < lines.Length; j++)
            {
                var line = lines[j];
                if (ColumnWidth(line) <= columns[3]) break;
                var id = Slice(line, columns[1], columns[2]);
                var version = Slice(line, columns[2], columns[3]);
                var available = Slice(line, columns[3], columns.Length > 4 ? columns[4] : int.MaxValue);
                if (version.Length == 0 || available.Length == 0) break;
                if (id.Length > 128 || !Regex.IsMatch(id, @"\A[\p{L}\p{N}][\p{L}\p{N}+_-]*(\.[\p{L}\p{N}+_-]+)+\z"))
                {
                    skipped++;
                    continue;
                }
                packages.Add(new Package(Slice(line, 0, columns[1]), id, version, available));
            }
        }
        return (packages, skipped, tables);
    }

    // WinGet pads by display width, East Asian characters take two cells.
    private static int Cells(char c) =>
        c is >= '\u1100' and <= '\u115F' or >= '\u2E80' and <= '\uA4CF' or >= '\uAC00' and <= '\uD7A3'
            or >= '\uF900' and <= '\uFAFF' or >= '\uFF00' and <= '\uFF60' ? 2 : 1;

    private static int ColumnWidth(string text) => text.Sum(Cells);

    private static string Slice(string line, int from, int to)
    {
        var result = new StringBuilder();
        var cell = 0;
        foreach (var c in line)
        {
            if (cell >= from && cell < to) result.Append(c);
            cell += Cells(c);
        }
        return result.ToString().Trim();
    }

    private static string Tail(string output) => string.Join(" ",
        output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(l => l.Any(char.IsLetter))
            .TakeLast(3));

    // --- UI helpers ----------------------------------------------------------

    private async Task<bool> ConfirmAsync(string title, string message, string primary)
    {
        if (_dialogOpen || XamlRoot is null) return false;
        _dialogOpen = true;
        try
        {
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                RequestedTheme = ActualTheme,
                Title = title,
                Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
                PrimaryButtonText = primary,
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close
            };
            return await dialog.ShowAsync() == ContentDialogResult.Primary;
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException)
        {
            return false; // another dialog is already open
        }
        finally { _dialogOpen = false; }
    }

    private static StackPanel Section(string title, string description, UIElement[] actions,
        TextBlock status, StackPanel list, string listName)
    {
        var heading = new TextBlock { Text = title, FontSize = 20, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);

        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var action in actions) bar.Children.Add(action);

        AutomationProperties.SetName(list, listName);
        var section = new StackPanel { Spacing = 8 };
        section.Children.Add(heading);
        section.Children.Add(new TextBlock { Text = description, TextWrapping = TextWrapping.Wrap });
        section.Children.Add(bar);
        section.Children.Add(status);
        section.Children.Add(new ScrollViewer
        {
            Content = list,
            MaxHeight = 280,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollMode = ScrollMode.Disabled
        });
        return section;
    }

    private static Grid Row(string title, string details, Button action)
    {
        var text = new StackPanel();
        text.Children.Add(new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap });
        text.Children.Add(new TextBlock { Text = details, FontSize = 12, Opacity = 0.75, TextWrapping = TextWrapping.Wrap });

        var row = new Grid { ColumnSpacing = 12, Padding = new Thickness(0, 0, 12, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        action.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(action, 1);
        row.Children.Add(text);
        row.Children.Add(action);
        return row;
    }

    private static Button NewButton(string text, string accessibleName)
    {
        var button = new Button { Content = text };
        AutomationProperties.SetName(button, accessibleName);
        return button;
    }

    private static ProgressRing NewRing()
    {
        var ring = new ProgressRing { IsActive = false, Width = 20, Height = 20 };
        AutomationProperties.SetName(ring, "Operation in progress");
        return ring;
    }

    private static TextBlock NewStatus(string text)
    {
        var status = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        return status;
    }

    private static void Report(TextBlock status, string text)
    {
        status.Text = text;
        FrameworkElementAutomationPeer.FromElement(status)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    // --- late bound COM ------------------------------------------------------

    // Release builds are NativeAOT, which has no 'dynamic' or built-in COM. The Windows Update
    // Agent objects are IDispatch, so call GetIDsOfNames and Invoke through the vtable.
    private sealed unsafe class Dispatch : IDisposable
    {
        private const int DispException = unchecked((int)0x80020009);
        private static readonly Guid IID_IDispatch = new("00020400-0000-0000-C000-000000000046");
        private nint _pointer;

        private Dispatch(nint pointer) => _pointer = pointer;

        [DllImport("ole32.dll")]
        private static extern int CLSIDFromProgID(char* progId, Guid* clsid);

        [DllImport("ole32.dll")]
        private static extern int CoCreateInstance(Guid* clsid, nint outer, uint context, Guid* iid, nint* instance);

        public static Dispatch Create(string progId)
        {
            Guid clsid;
            var iid = IID_IDispatch;
            nint pointer;
            fixed (char* name = progId) Marshal.ThrowExceptionForHR(CLSIDFromProgID(name, &clsid));
            // in-process or local server
            Marshal.ThrowExceptionForHR(CoCreateInstance(&clsid, 0, 0x1 | 0x4, &iid, &pointer));
            return new Dispatch(pointer);
        }

        public Dispatch Object(string name, object? argument = null)
        {
            var value = Invoke(name, argument);
            if (value.VarType == VarEnum.VT_DISPATCH && value.GetRawDataRef<nint>() != 0)
                return new Dispatch(value.GetRawDataRef<nint>()); // takes over the reference
            value.Dispose();
            throw new InvalidOperationException($"Windows Update returned no object for {name}.");
        }

        public int Number(string name)
        {
            using var value = Invoke(name, null);
            return value.VarType == VarEnum.VT_I4
                ? value.As<int>()
                : throw new InvalidOperationException($"Windows Update returned no number for {name}.");
        }

        public string Text(string name)
        {
            using var value = Invoke(name, null);
            return value.VarType == VarEnum.VT_BSTR ? value.As<string>() ?? "" : "";
        }

        private ComVariant Invoke(string name, object? argument)
        {
            var vtable = *(nint**)_pointer;
            var empty = Guid.Empty;
            var id = 0;
            fixed (char* chars = name)
            {
                var names = chars;
                var getIds = (delegate* unmanaged[Stdcall]<nint, Guid*, char**, uint, uint, int*, int>)vtable[5];
                Marshal.ThrowExceptionForHR(getIds(_pointer, &empty, &names, 1, 0x0409, &id));
            }

            var input = argument switch
            {
                string text => ComVariant.Create(text),
                int number => ComVariant.Create(number),
                null => default,
                _ => throw new ArgumentException(string.Format(CultureInfo.InvariantCulture, "Unsupported argument for {0}.", name))
            };
            try
            {
                var parameters = new Parameters { Arguments = &input, Count = argument is null ? 0u : 1u };
                var result = default(ComVariant);
                var info = default(ExceptionInfo);
                var invoke = (delegate* unmanaged[Stdcall]<nint, int, Guid*, uint, ushort, Parameters*, ComVariant*, ExceptionInfo*, uint*, int>)vtable[6];
                // DISPATCH_METHOD | DISPATCH_PROPERTYGET
                var hr = invoke(_pointer, id, &empty, 0x0409, 3, &parameters, &result, &info, null);
                var error = info.Code != 0 ? info.Code : hr;
                Marshal.FreeBSTR(info.Source);
                Marshal.FreeBSTR(info.Description);
                Marshal.FreeBSTR(info.HelpFile);
                if (hr == DispException) Marshal.ThrowExceptionForHR(error < 0 ? error : hr);
                Marshal.ThrowExceptionForHR(hr);
                return result;
            }
            finally { input.Dispose(); }
        }

        public void Dispose()
        {
            if (_pointer != 0) Marshal.Release(_pointer);
            _pointer = 0;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Parameters
        {
            public ComVariant* Arguments;
            public int* NamedIds;
            public uint Count;
            public uint NamedCount;
        }

        // EXCEPINFO
        [StructLayout(LayoutKind.Sequential)]
        private struct ExceptionInfo
        {
            public ushort WCode;
            public ushort Reserved;
            public nint Source;
            public nint Description;
            public nint HelpFile;
            public uint HelpContext;
            public nint Reserved2;
            public nint DeferredFillIn;
            public int Code;
        }
    }
}
