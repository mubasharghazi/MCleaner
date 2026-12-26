using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace MCleaner.Views;

/// <summary>
/// Cloud Drive Cleaner: lists the largest files of an already configured rclone Google Drive remote
/// and moves single, confirmed files to Drive trash. Never reads the rclone config, never syncs,
/// never deletes permanently. Nothing runs until the user presses a button.
/// </summary>
internal sealed partial class CloudCare : UserControl
{
    private const int MaxDepth = 5;
    private const int MaxEntries = 20_000;
    private const int MaxShown = 100;
    private const int MaxOutputChars = 8 * 1024 * 1024;
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromMinutes(2);

    private readonly TextBox _exe = Input("Full path to rclone.exe (under Program Files)", @"C:\Program Files\rclone\rclone.exe");
    private readonly TextBox _remote = Input("Configured Google Drive remote name", "gdrive");
    private readonly TextBox _folder = Input("Folder to scan (empty = whole drive)", "Videos/Old");
    private readonly Button _scan = new() { Content = "Scan largest files" };
    private readonly Button _cancel = new() { Content = "Cancel scan", IsEnabled = false };
    private readonly TextBlock _status = Text("Not scanned.");
    private readonly ListView _list = new() { MaxHeight = 360, SelectionMode = ListViewSelectionMode.None };

    private CancellationTokenSource? _scanCts;
    private Target? _target;
    private bool _busy;

    private sealed record Target(string Exe, string Remote, string Folder);
    private sealed record Entry(string Path, string Name, bool IsDir, long Size, string ModTime, string Id);

    public CloudCare()
    {
        AutomationProperties.SetName(_list, "Largest Google Drive files");
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(_scan);
        buttons.Children.Add(_cancel);

        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(Text("Cloud Drive Cleaner", "SubtitleTextBlockStyle"));
        panel.Children.Add(Text(
            "Optional: uses your own rclone.exe and a Google Drive remote you already configured. MCleaner does not " +
            $"ask for credentials or read the rclone config. It lists up to {MaxShown} of the largest files " +
            $"(at most {MaxDepth} folder levels) and moves only the file you confirm to Google Drive trash. " +
            "Trashed files still use storage until Google empties the trash or you do."));
        panel.Children.Add(new HyperlinkButton
        {
            Content = "No rclone? Manage storage on Google",
            NavigateUri = new Uri("https://one.google.com/storage/management"),
            Padding = new Thickness(0)
        });
        panel.Children.Add(_exe);
        panel.Children.Add(_remote);
        panel.Children.Add(_folder);
        panel.Children.Add(buttons);
        panel.Children.Add(_status);
        panel.Children.Add(_list);
        Content = panel;

        _exe.TextChanged += (_, _) => Invalidate();
        _remote.TextChanged += (_, _) => Invalidate();
        _folder.TextChanged += (_, _) => Invalidate();
        _scan.Click += async (_, _) => await ScanAsync();
        _cancel.Click += (_, _) => _scanCts?.Cancel();
        Unloaded += (_, _) => _scanCts?.Cancel();
    }

    private async Task ScanAsync()
    {
        if (_busy) return;
        Invalidate();
        SetBusy(true);
        using var cts = new CancellationTokenSource();
        _scanCts = cts;
        _cancel.IsEnabled = true;
        try
        {
            var target = new Target(ValidateExe(_exe.Text), ValidateRemote(_remote.Text), ValidateFolder(_folder.Text));
            SetStatus("Checking remote type…");
            await VerifyDriveRemoteAsync(target, cts.Token);
            if (target.Folder.Length > 0)
            {
                SetStatus("Checking the folder path…");
                await ResolveAsync(target, target.Folder, isDir: true, cts.Token);
            }

            SetStatus("Listing files…");
            var files = await ListAsync(target, target.Folder, cts.Token,
                "--recursive", "--files-only", "--max-depth", MaxDepth.ToString(CultureInfo.InvariantCulture));

            // Drive permits identical names; a path shared by several files cannot be trashed safely.
            var ambiguous = files.GroupBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

            _target = target;
            foreach (var file in files.Where(f => f.Size >= 0).OrderByDescending(f => f.Size).Take(MaxShown))
                _list.Items.Add(Row(file, ambiguous.Contains(file.Path)));

            SetStatus($"Found {files.Count:N0} files; showing {_list.Items.Count:N0} largest. " +
                      $"Folders deeper than {MaxDepth} levels are not included.");
        }
        catch (OperationCanceledException) { SetStatus("Scan cancelled."); }
        catch (Exception ex) when (IsExpected(ex)) { SetStatus("Scan failed: " + ex.Message); }
        finally
        {
            _scanCts = null;
            _cancel.IsEnabled = false;
            SetBusy(false);
        }
    }

    private async Task TrashAsync(Entry file, ListViewItem row)
    {
        if (_busy || _target is not { } target || XamlRoot is null) return;
        SetBusy(true);
        var deleteStarted = false;
        try
        {
            var path = Join(target.Folder, file.Path);
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                RequestedTheme = ActualTheme,
                Title = "Move this file to Google Drive trash?",
                Content = new ScrollViewer { Content = Text($"{target.Remote}:{path}\n{FormatSize(file.Size)}") },
                PrimaryButtonText = "Move to trash",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

            SetStatus("Revalidating the file…");
            var exe = ValidateExe(target.Exe);
            await VerifyDriveRemoteAsync(target, CancellationToken.None);
            var current = await ResolveAsync(target, path, isDir: false, CancellationToken.None);
            if (current.Id != file.Id || current.Size != file.Size || current.ModTime != file.ModTime)
                throw new InvalidOperationException("The file changed since the scan. Scan again.");

            SetStatus("Moving to trash…");
            deleteStarted = true;
            await RunAsync(exe, CancellationToken.None,
                "deletefile", $"{target.Remote}:{path}", "--drive-use-trash=true", "--retries=1", "--low-level-retries=1");

            _list.Items.Remove(row);
            SetStatus($"Moved to Google Drive trash: {path}");
        }
        catch (Exception ex) when (IsExpected(ex) || ex is OperationCanceledException)
        {
            // After a failed or timed-out delete the outcome is unknown, so the old results are dropped.
            if (deleteStarted) Invalidate();
            SetStatus((deleteStarted ? "Result unknown; check Google Drive trash and scan again. " : "Nothing was changed. ") + ex.Message);
        }
        finally { SetBusy(false); }
    }

    private ListViewItem Row(Entry file, bool ambiguous)
    {
        var grid = new Grid { ColumnSpacing = 12, Padding = new Thickness(0, 4, 0, 4) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var info = Text($"{file.Path}\n{FormatSize(file.Size)}" + (ambiguous ? " · duplicate name, manage in Google Drive" : ""));
        var trash = new Button { Content = "Trash…", IsEnabled = !ambiguous, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(trash, $"Move {file.Path} to Google Drive trash");
        Grid.SetColumn(trash, 1);
        grid.Children.Add(info);
        grid.Children.Add(trash);

        var row = new ListViewItem { Content = grid, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(row, $"{file.Path}, {FormatSize(file.Size)}");
        trash.Click += async (_, _) => await TrashAsync(file, row);
        return row;
    }

    private static async Task VerifyDriveRemoteAsync(Target target, CancellationToken token)
    {
        var output = await RunAsync(target.Exe, token, "listremotes", "--long");
        var prefix = target.Remote + ":";
        var line = output.Split('\n').FirstOrDefault(l => l.StartsWith(prefix, StringComparison.Ordinal))
            ?? throw new InvalidOperationException("That remote is not configured in rclone.");
        var type = line[prefix.Length..].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (type != "drive")
            throw new InvalidOperationException("Only Google Drive (type \"drive\") remotes are supported.");
    }

    /// <summary>Walks the path from the remote root and requires exactly one match at every level.</summary>
    private static async Task<Entry> ResolveAsync(Target target, string path, bool isDir, CancellationToken token)
    {
        var parts = path.Split('/');
        var parent = "";
        Entry? found = null;
        for (var i = 0; i < parts.Length; i++)
        {
            var matches = (await ListAsync(target, parent, token))
                .Where(e => string.Equals(e.Name, parts[i], StringComparison.OrdinalIgnoreCase)).ToList();
            var wantDir = isDir || i < parts.Length - 1;
            if (matches.Count != 1 || matches[0].Name != parts[i] || matches[0].IsDir != wantDir)
                throw new InvalidOperationException($"\"{Join(parent, parts[i])}\" is missing or ambiguous (duplicate names).");
            found = matches[0];
            parent = Join(parent, parts[i]);
        }
        return found!;
    }

    private static async Task<List<Entry>> ListAsync(Target target, string folder, CancellationToken token, params string[] options)
    {
        var json = await RunAsync(target.Exe, token,
            ["lsjson", $"{target.Remote}:{folder}", "--no-mimetype", .. options]);

        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array || document.RootElement.GetArrayLength() > MaxEntries)
            throw new InvalidOperationException($"More than {MaxEntries:N0} entries or unexpected output. Choose a smaller folder.");

        var entries = new List<Entry>();
        foreach (var item in document.RootElement.EnumerateArray())
        {
            var entry = new Entry(
                item.GetProperty("Path").GetString() ?? "",
                item.GetProperty("Name").GetString() ?? "",
                item.GetProperty("IsDir").GetBoolean(),
                item.GetProperty("Size").GetInt64(),
                item.GetProperty("ModTime").GetString() ?? "",
                item.TryGetProperty("ID", out var id) ? id.GetString() ?? "" : "");
            if (entry.Path.Length == 0 || entry.Id.Length == 0)
                throw new InvalidOperationException("rclone returned an entry without a path or Drive ID.");
            entries.Add(entry);
        }
        return entries;
    }

    private static async Task<string> RunAsync(string exe, CancellationToken token, params string[] arguments)
    {
        var start = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            WorkingDirectory = Path.GetDirectoryName(exe)!
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        foreach (var flag in new[]
        {
            "--ask-password=false", "--drive-skip-gdocs=true", "--drive-skip-shortcuts=true",
            "--drive-trashed-only=false", "--drive-shared-with-me=false"
        })
            start.ArgumentList.Add(flag);

        // RCLONE_* variables can change filters or trash behavior; keep only the config location.
        foreach (var key in start.Environment.Keys.ToList())
            if (key.StartsWith("RCLONE_", StringComparison.OrdinalIgnoreCase) &&
                !key.Equals("RCLONE_CONFIG", StringComparison.OrdinalIgnoreCase))
                start.Environment.Remove(key);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(CommandTimeout);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("rclone could not be started.");
        try
        {
            process.StandardInput.Close();
            // stderr is drained but never shown: it can contain account or request details.
            var errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null, timeout.Token);
            var output = new StringBuilder();
            var buffer = new char[8192];
            int read;
            while ((read = await process.StandardOutput.ReadAsync(buffer.AsMemory(), timeout.Token)) > 0)
            {
                if (output.Length + read > MaxOutputChars)
                    throw new InvalidOperationException("The listing is too large. Choose a smaller folder.");
                output.Append(buffer, 0, read);
            }
            await errors;
            await process.WaitForExitAsync(timeout.Token);
            if (process.ExitCode != 0)
                throw new InvalidOperationException(
                    $"rclone exited with code {process.ExitCode}. Check the remote, folder and sign-in in rclone.");
            return output.ToString();
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException("rclone timed out. Choose a smaller folder or check the connection.");
        }
        finally
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { }
        }
    }

    private static string ValidateExe(string text)
    {
        var input = text.Trim().Trim('"');
        if (!Path.IsPathFullyQualified(input))
            throw new InvalidOperationException("Enter the full path to rclone.exe.");
        var full = Path.GetFullPath(input);
        var trusted = new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 }
            .Select(Environment.GetFolderPath)
            .Any(root => root.Length > 0 && full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
        if (!trusted || !Path.GetFileName(full).Equals("rclone.exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(full))
            throw new InvalidOperationException("rclone.exe must exist in an installation folder under Program Files.");
        for (FileSystemInfo? item = new FileInfo(full); item is not null;
             item = item is FileInfo f ? f.Directory : ((DirectoryInfo)item).Parent)
        {
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Links and junctions are not allowed in the rclone path.");
        }
        return full;
    }

    private static string ValidateRemote(string text)
    {
        var name = text.Trim().TrimEnd(':');
        return Regex.IsMatch(name, @"^\w[\w.\-]*$") && name.Length > 1
            ? name
            : throw new InvalidOperationException("Enter a configured remote name (letters, digits, _ . -), without a path.");
    }

    private static string ValidateFolder(string text)
    {
        var folder = text.Trim().Trim('/');
        if (folder.Length == 0) return folder;
        if (folder.Contains('\\') || folder.Any(char.IsControl) || folder.Split('/').Any(p => p is "" or "." or ".."))
            throw new InvalidOperationException("Enter the folder as Name/Subfolder.");
        return folder;
    }

    private static bool IsExpected(Exception ex) =>
        ex is InvalidOperationException or IOException or UnauthorizedAccessException or Win32Exception
            or JsonException or KeyNotFoundException or FormatException or ArgumentException
            or NotSupportedException or TimeoutException or System.Runtime.InteropServices.COMException;

    private void Invalidate()
    {
        _target = null;
        _list.Items.Clear();
        _status.Text = "Not scanned.";
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        _exe.IsEnabled = _remote.IsEnabled = _folder.IsEnabled = _scan.IsEnabled = _list.IsEnabled = !busy;
    }

    private void SetStatus(string message)
    {
        _status.Text = message;
        FrameworkElementAutomationPeer.FromElement(_status)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private static string Join(string parent, string child) => parent.Length == 0 ? child : parent + "/" + child;

    private static string FormatSize(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1) { value /= 1024; unit++; }
        return $"{value:0.#} {units[unit]}";
    }

    private static TextBox Input(string header, string placeholder) =>
        new() { Header = header, PlaceholderText = placeholder, MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Stretch };

    private static TextBlock Text(string text, string? style = null)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        if (style is not null) block.Style = (Style)Application.Current.Resources[style];
        return block;
    }
}
