using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;

namespace MCleaner.Views;

// File Recovery: restore from the Windows Recycle Bin, plus an optional hand-off to a user-installed
// QPhotoRec. Nothing is read until a button is pressed; nothing is deleted, overwritten or downloaded.
// Shell COM is source-generated so it also works under NativeAOT.
internal sealed partial class RestoreCare : UserControl
{
    private const int MaxShown = 500;

    // RecyclePath is the $R file or folder; Original is where it was deleted from.
    private sealed record BinItem(string RecyclePath, string Original, long Size, DateTime Deleted);

    private readonly Button _load = new() { Content = "Load Recycle Bin" };
    private readonly Button _restore = new() { Content = "Restore selected…", IsEnabled = false };
    private readonly Button _deep = new() { Content = "Choose and start QPhotoRec…" };
    private readonly TextBox _search = new() { Header = "Search by name or original folder", MaxWidth = 480, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ListView _list = new() { Height = 300, SelectionMode = ListViewSelectionMode.Single };
    private readonly TextBlock _status = Text("The Recycle Bin has not been read yet. Select Load Recycle Bin to list it.");

    private List<BinItem> _items = [];
    private List<BinItem> _shown = [];
    private int _unreadable;
    private bool _busy;

    public RestoreCare()
    {
        AutomationProperties.SetName(_list, "Recycle Bin items");
        AutomationProperties.SetName(_search, "Search Recycle Bin items");
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        _status.RegisterPropertyChangedCallback(TextBlock.TextProperty, (_, _) =>
            FrameworkElementAutomationPeer.FromElement(_status)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged));

        _load.Click += async (_, _) => await RunAsync(LoadAsync);
        _restore.Click += async (_, _) => await RunAsync(RestoreAsync);
        _deep.Click += async (_, _) => await RunAsync(DeepRecoveryAsync);
        _search.TextChanged += (_, _) => Filter();
        _list.SelectionChanged += (_, _) => UpdateButtons();

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(_load);
        buttons.Children.Add(_restore);

        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(Heading("File Recovery"));
        panel.Children.Add(Text("Restore items from your Windows Recycle Bin to their original folders. Existing files are never replaced."));
        panel.Children.Add(buttons);
        panel.Children.Add(_search);
        panel.Children.Add(_list);
        panel.Children.Add(_status);
        panel.Children.Add(Heading("Deep recovery (optional)"));
        panel.Children.Add(Text("For items no longer in the Recycle Bin, you can use QPhotoRec, a separate free tool that you install yourself. " +
            "Recovery is not guaranteed, original names are often lost, and recovered files must be saved to a different drive. " +
            "Choose qphotorec_win.exe from your installation."));
        panel.Children.Add(_deep);
        panel.Children.Add(new HyperlinkButton { Content = "Official PhotoRec website (cgsecurity.org)", NavigateUri = new Uri("https://www.cgsecurity.org/wiki/PhotoRec") });
        Content = panel;
    }

    private static TextBlock Text(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };

    private static TextBlock Heading(string text)
    {
        var block = new TextBlock { Text = text, FontSize = 16, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
        AutomationProperties.SetHeadingLevel(block, AutomationHeadingLevel.Level2);
        return block;
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (_busy) return;
        _busy = true;
        UpdateButtons();
        try { await action(); }
        catch (Exception ex) { _status.Text = "The action failed: " + ex.Message; }
        finally
        {
            _busy = false;
            UpdateButtons();
        }
    }

    private void UpdateButtons()
    {
        _load.IsEnabled = _deep.IsEnabled = !_busy;
        _restore.IsEnabled = !_busy && _list.SelectedIndex >= 0;
    }

    private async Task LoadAsync()
    {
        _status.Text = "Reading the Recycle Bin…";
        await ReloadAsync();
        _status.Text = Summary();
    }

    private async Task ReloadAsync()
    {
        // Drop the old list first, so a failed read never leaves stale rows to act on.
        _items = [];
        Filter();
        (_items, _unreadable) = await OnStaAsync(ReadBin);
        Filter();
    }

    private string Summary()
    {
        var text = _items.Count == 0 ? "No restorable items were found in the Recycle Bin."
            : $"{_shown.Count:N0} of {_items.Count:N0} items shown.";
        if (_shown.Count == MaxShown) text += $" The list is limited to {MaxShown}; search to narrow it.";
        if (_unreadable > 0) text += $" {_unreadable:N0} items could not be read; use the Windows Recycle Bin for those.";
        return text;
    }

    private void Filter()
    {
        var term = _search.Text.Trim();
        _shown = _items.Where(i => i.Original.Contains(term, StringComparison.CurrentCultureIgnoreCase)).Take(MaxShown).ToList();
        _list.Items.Clear();
        foreach (var i in _shown)
            _list.Items.Add($"{Path.GetFileName(i.Original)}\n{Path.GetDirectoryName(i.Original)} · deleted {i.Deleted:g} · {SizeText(i.Size)}");
        if (!_busy && _items.Count > 0) _status.Text = Summary();
        UpdateButtons();
    }

    private static string SizeText(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:N1} KB",
        < 1024 * 1024 * 1024 => $"{bytes / (1024.0 * 1024):N1} MB",
        _ => $"{bytes / (1024.0 * 1024 * 1024):N2} GB",
    };

    private async Task<bool> ConfirmAsync(string title, string body, string action)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Title = title,
            Content = new ScrollViewer { Content = Text(body), MaxHeight = 320 },
            PrimaryButtonText = action,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    private async Task RestoreAsync()
    {
        int index = _list.SelectedIndex;
        if (index < 0 || index >= _shown.Count) return;
        var item = _shown[index];
        var target = FreeName(item.Original, Directory.Exists(item.RecyclePath));
        var folder = Path.GetDirectoryName(target)
            ?? throw new IOException("The original location has no parent folder.");

        var body = $"Item: {item.Original}\n\nIt will be moved out of the Recycle Bin to:\n{target}";
        if (!string.Equals(target, item.Original, StringComparison.OrdinalIgnoreCase))
            body += "\n\nSomething with the original name already exists. It will stay untouched, and the restored item gets the new name shown above.";
        if (!Directory.Exists(folder))
            body += "\n\nThe original folder no longer exists and will be created.";
        if (!await ConfirmAsync("Restore this item?", body, "Restore")) return;

        _status.Text = "Restoring…";
        await OnStaAsync(() => Restore(item, target));
        bool arrived = Exists(target), left = Exists(item.RecyclePath);
        var result = arrived && !left ? "Restored to " + target
            : !left ? "The item left the Recycle Bin, but was not found under the expected name. Check " + folder
            : "Restore did not complete (cancelled, access denied or file in use). Check " + folder + " for partial results.";
        try
        {
            await ReloadAsync();
            _status.Text = result;
        }
        catch (Exception ex) { _status.Text = $"{result} The list could not be refreshed: {ex.Message}"; }
    }

    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    private static string FreeName(string original, bool isFolder)
    {
        if (!Exists(original)) return original;
        var folder = Path.GetDirectoryName(original)!;
        var name = isFolder ? Path.GetFileName(original) : Path.GetFileNameWithoutExtension(original);
        var extension = isFolder ? "" : Path.GetExtension(original);
        for (int n = 1; ; n++)
        {
            var candidate = Path.Combine(folder, $"{name} (restored{(n == 1 ? "" : " " + n)}){extension}");
            if (!Exists(candidate)) return candidate;
        }
    }

    private async Task DeepRecoveryAsync()
    {
        var picker = new FileOpenPicker(App.MainWindowId) { SuggestedStartLocation = PickerLocationId.Downloads };
        picker.FileTypeFilter.Add(".exe");
        var file = await picker.PickSingleFileAsync();
        if (file is null) return;
        if (!Path.GetFileName(file.Path).Equals("qphotorec_win.exe", StringComparison.OrdinalIgnoreCase))
        {
            _status.Text = "Not started: select the file named qphotorec_win.exe.";
            return;
        }

        var body = $"Program: {file.Path}\n\nOnly continue if you installed it from a source you trust; MCleaner does not verify it. " +
            "It may ask for administrator permission and reads drives directly.\n\n" +
            "Save recovered files to a different drive than the one you are recovering from, or lost data can be overwritten.";
        if (!await ConfirmAsync("Start QPhotoRec?", body, "Start")) return;

        using var process = Process.Start(new ProcessStartInfo(file.Path)
        {
            UseShellExecute = true,
            WorkingDirectory = Path.GetDirectoryName(file.Path),
        });
        _status.Text = "QPhotoRec was started. Continue in its window.";
    }

    // ----- Shell access, always on its own STA thread -----

    private static Task<T> OnStaAsync<T>(Func<T> work)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { done.SetResult(work()); }
            catch (Exception ex) { done.SetException(ex); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    private static (List<BinItem>, int) ReadBin()
    {
        var items = new List<BinItem>();
        int unreadable = 0;
        ForEachBinItem((_, path) =>
        {
            if (path is not null && ReadInfo(path) is { } item) items.Add(item);
            else unreadable++;
            return true;
        });
        return (items.OrderByDescending(i => i.Deleted).ToList(), unreadable);
    }

    // Visits the current user's Recycle Bin. The pointer is only valid during the call; return false to stop.
    private static void ForEachBinItem(Func<IntPtr, string?, bool> visit)
    {
        Marshal.ThrowExceptionForHR(SHGetKnownFolderItem(new Guid("B7534046-3ECB-4C18-BE4E-64CD4CB7D6AC"), 0, IntPtr.Zero, typeof(IShellItem).GUID, out var bin));
        IntPtr enumerator = IntPtr.Zero;
        try
        {
            Marshal.ThrowExceptionForHR(Wrap<IShellItem>(bin).BindToHandler(IntPtr.Zero,
                new Guid("94f60519-2850-4924-aa5a-d15e84868039"), typeof(IEnumShellItems).GUID, out enumerator));
            var items = Wrap<IEnumShellItems>(enumerator);
            while (true)
            {
                int hr = items.Next(1, out var item, out var fetched);
                Marshal.ThrowExceptionForHR(hr);
                if (hr != 0 || fetched == 0) return;
                try
                {
                    string? path = null;
                    if (Wrap<IShellItem>(item).GetDisplayName(0x80058000 /* SIGDN_FILESYSPATH */, out var name) >= 0)
                    {
                        path = Marshal.PtrToStringUni(name);
                        Marshal.FreeCoTaskMem(name);
                    }
                    if (!visit(item, path)) return;
                }
                finally { Marshal.Release(item); }
            }
        }
        finally
        {
            if (enumerator != IntPtr.Zero) Marshal.Release(enumerator);
            Marshal.Release(bin);
        }
    }

    // Each $Rxxx item has a $Ixxx record: version, size, deletion time, original path.
    private static BinItem? ReadInfo(string recyclePath)
    {
        try
        {
            var name = Path.GetFileName(recyclePath);
            if (!name.StartsWith("$R", StringComparison.OrdinalIgnoreCase)) return null;
            var info = Path.Combine(Path.GetDirectoryName(recyclePath)!, "$I" + name[2..]);
            using var reader = new BinaryReader(new FileStream(info, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Encoding.Unicode);
            long version = reader.ReadInt64(), size = reader.ReadInt64(), time = reader.ReadInt64();
            int length = version switch { 1 => 260, 2 => reader.ReadInt32(), _ => 0 };
            if (length is <= 0 or > 32767) return null;
            var original = Encoding.Unicode.GetString(reader.ReadBytes(length * 2)).Split('\0')[0];
            if (!Path.IsPathFullyQualified(original) || Path.GetFileName(original).Length == 0 ||
                !Path.IsPathFullyQualified(recyclePath) || original.StartsWith(@"\\", StringComparison.Ordinal) ||
                !string.Equals(Path.GetPathRoot(original), Path.GetPathRoot(recyclePath), StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(Path.GetFullPath(original), original, StringComparison.OrdinalIgnoreCase)) return null;
            return new BinItem(recyclePath, original, size, DateTime.FromFileTime(time));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    private static bool Restore(BinItem wanted, string target)
    {
        bool found = false;
        ForEachBinItem((source, path) =>
        {
            if (path is null || !path.Equals(wanted.RecyclePath, StringComparison.OrdinalIgnoreCase) || ReadInfo(path) != wanted)
                return true;
            found = true;
            Move(source, target);
            return false;
        });
        return found ? true : throw new IOException("That item is no longer in the Recycle Bin. Load the list again.");
    }

    private static void Move(IntPtr source, string target)
    {
        if (Exists(target)) throw new IOException("The destination name is now taken. Try Restore again.");
        var folderPath = Path.GetDirectoryName(target)!;
        Directory.CreateDirectory(folderPath);

        IntPtr folder = IntPtr.Zero, operation = IntPtr.Zero;
        try
        {
            Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(folderPath, IntPtr.Zero, typeof(IShellItem).GUID, out folder));
            Marshal.ThrowExceptionForHR(CoCreateInstance(new Guid("3ad05575-8857-4850-9277-11b85bdb8e09"), IntPtr.Zero, 1 /* in-process */,
                typeof(IFileOperation).GUID, out operation));
            var files = Wrap<IFileOperation>(operation);
            // Rename on collision covers a name appearing after the check above. "Yes to all" is never set.
            // RENAMEONCOLLISION | NOCONFIRMMKDIR | NOERRORUI | NO_CONNECTED_ELEMENTS | EARLYFAILURE
            Marshal.ThrowExceptionForHR(files.SetOperationFlags(0x0008 | 0x0200 | 0x0400 | 0x2000 | 0x00100000));
            Marshal.ThrowExceptionForHR(files.MoveItem(source, folder, Path.GetFileName(target), IntPtr.Zero));
            Marshal.ThrowExceptionForHR(files.PerformOperations());
        }
        finally
        {
            if (operation != IntPtr.Zero) Marshal.Release(operation);
            if (folder != IntPtr.Zero) Marshal.Release(folder);
        }
    }

    private static readonly StrategyBasedComWrappers Wrappers = new();

    private static T Wrap<T>(IntPtr pointer) => (T)Wrappers.GetOrCreateObjectForComInstance(pointer, CreateObjectFlags.None);

    [LibraryImport("shell32.dll")]
    private static partial int SHGetKnownFolderItem(in Guid folderId, uint flags, IntPtr token, in Guid iid, out IntPtr item);

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHCreateItemFromParsingName(string path, IntPtr bindContext, in Guid iid, out IntPtr item);

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid clsid, IntPtr outer, uint context, in Guid iid, out IntPtr instance);
}

// Methods are in vtable order. The "Slot" entries are never called; they only hold their position.

[GeneratedComInterface]
[Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
internal partial interface IShellItem
{
    [PreserveSig] int BindToHandler(IntPtr bindContext, in Guid handler, in Guid iid, out IntPtr result);
    [PreserveSig] int GetParent(out IntPtr parent);
    [PreserveSig] int GetDisplayName(uint form, out IntPtr name);
}

[GeneratedComInterface]
[Guid("70629033-e363-4a28-a567-0db78006e6d7")]
internal partial interface IEnumShellItems
{
    [PreserveSig] int Next(uint count, out IntPtr item, out uint fetched);
}

[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
[Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8")]
internal partial interface IFileOperation
{
    [PreserveSig] int SlotAdvise();
    [PreserveSig] int SlotUnadvise();
    [PreserveSig] int SetOperationFlags(uint flags);
    [PreserveSig] int SlotSetProgressMessage();
    [PreserveSig] int SlotSetProgressDialog();
    [PreserveSig] int SlotSetProperties();
    [PreserveSig] int SlotSetOwnerWindow();
    [PreserveSig] int SlotApplyPropertiesToItem();
    [PreserveSig] int SlotApplyPropertiesToItems();
    [PreserveSig] int SlotRenameItem();
    [PreserveSig] int SlotRenameItems();
    [PreserveSig] int MoveItem(IntPtr item, IntPtr destinationFolder, string newName, IntPtr sink);
    [PreserveSig] int SlotMoveItems();
    [PreserveSig] int SlotCopyItem();
    [PreserveSig] int SlotCopyItems();
    [PreserveSig] int SlotDeleteItem();
    [PreserveSig] int SlotDeleteItems();
    [PreserveSig] int SlotNewItem();
    [PreserveSig] int PerformOperations();
}
