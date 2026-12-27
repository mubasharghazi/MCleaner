using MCleaner.Models;
using MCleaner.ViewModels;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace MCleaner.Views;

public sealed partial class HomePage : Page
{
    public DashboardViewModel ViewModel { get; } = new();

    public HomePage()
    {
        InitializeComponent();
    }

    internal void CheckLayout()
    {
        if (ActualWidth <= 0 || Math.Abs(ActualWidth - DashboardBody.ActualWidth - 40) > 26)
            throw new InvalidOperationException("Dashboard did not fill its window");
    }

    private void OpenTool_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Application.Current is App app)
            app.MainWindow?.OpenTool(tag);
    }

    // Accessible names for icon-only and repeated row controls (used by x:Bind).
    public static string SelectLabel(string title, string size) => $"Select {title}, {size}";
    public static string CleanLabel(string title) => $"Review and clean {title}";
    public static string ExcludeLabel(string title) => $"Exclude {title}";
    public static string OpenLocationLabel(string title) => $"Open location of {title}";

    private async void RowClean_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.IsBusy || ExtractItem(sender) is not { } item) return;
        if (await ConfirmCleanupAsync([item])) await ViewModel.CleanSingleItemAsync(item);
    }

    private void RowExclude_Click(object sender, RoutedEventArgs e)
    {
        if (ExtractItem(sender) is { } item)
            ViewModel.ExcludeItem(item);
    }

    private void RowOpenLocation_Click(object sender, RoutedEventArgs e)
    {
        if (ExtractItem(sender) is { } item)
            ViewModel.OpenItemLocation(item);
    }

    private async void DryRunPreview_Click(object sender, RoutedEventArgs e) => await ReviewSelectedAsync();

    private async void CleanSelected_Click(object sender, RoutedEventArgs e) => await ReviewSelectedAsync();

    private async Task ReviewSelectedAsync()
    {
        if (ViewModel.IsBusy) return;
        var selected = ViewModel.Groups.SelectMany(g => g.Items).Where(i => i.IsSelected).ToList();
        if (selected.Count > 0 && await ConfirmCleanupAsync(selected))
            await ViewModel.CleanReviewedAsync(selected);
    }

    // Shows exactly what will happen to each item; only an explicit primary click returns true.
    private async Task<bool> ConfirmCleanupAsync(IReadOnlyList<DashboardItemViewModel> items)
    {
        // Large files are recycled; everything else is a rule that deletes without the Recycle Bin.
        var recycled = items.Where(i => i.IsLargeFile).ToList();
        var permanent = items.Where(i => !i.IsLargeFile).ToList();

        var warnings = new List<string>();
        if (permanent.Count > 0)
            warnings.Add($"{permanent.Count} cleanup rule(s) delete permanently. They do not use the Recycle Bin and cannot be undone from it.");
        if (recycled.Count > 0)
            warnings.Add($"{recycled.Count} large file(s) move to the Recycle Bin. Their space is not reclaimed until the Recycle Bin is emptied.");
        if (permanent.Count > 0 && recycled.Count > 0)
            warnings.Add("Cleaning rules can include emptying the Recycle Bin. Check the list before continuing.");
        var registryCount = permanent.Sum(i => i.ScanResult?.RegistryToDelete.Count ?? 0);
        if (registryCount > 0)
            warnings.Add($"{registryCount} registry key(s)/value(s) will be backed up to %LocalAppData%\\MCleaner\\Backups before removal.");

        var review = new StackPanel { Spacing = 10, Padding = new Thickness(0, 0, 12, 0) };
        review.Children.Add(new InfoBar
        {
            IsOpen = true,
            IsClosable = false,
            Severity = permanent.Count > 0 ? InfoBarSeverity.Warning : InfoBarSeverity.Informational,
            Title = permanent.Count > 0 ? "Permanent deletion" : "Recycle Bin",
            Message = string.Join(Environment.NewLine, warnings)
        });
        review.Children.Add(ReviewText($"{items.Count} item(s) selected · {ScanResult.FormatBytes(items.Sum(i => i.SizeBytes))} estimated"));
        AddReviewSection(review, "Permanently deleted", permanent);
        AddReviewSection(review, "Moved to Recycle Bin", recycled);

        var scroller = new ScrollViewer
        {
            // Leave room for the title and buttons in short windows.
            MaxHeight = Math.Clamp(XamlRoot.Size.Height - 260, 120, 420),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            IsTabStop = true,
            UseSystemFocusVisuals = true,
            Content = review
        };
        AutomationProperties.SetName(scroller, "Cleanup review details");

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Title = permanent.Count == 0 ? "Move to Recycle Bin?"
                : recycled.Count == 0 ? "Delete permanently?" : "Delete and recycle selected items?",
            Content = scroller,
            PrimaryButtonText = permanent.Count == 0 ? "Move to Recycle Bin"
                : recycled.Count == 0 ? "Delete permanently" : "Delete and recycle",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close
        };

        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    private void AddReviewSection(StackPanel review, string heading, IReadOnlyList<DashboardItemViewModel> items)
    {
        if (items.Count == 0) return;
        var header = ReviewText($"{heading} ({items.Count})");
        header.FontWeight = FontWeights.SemiBold;
        AutomationProperties.SetHeadingLevel(header, AutomationHeadingLevel.Level2);
        review.Children.Add(header);

        foreach (var item in items)
        {
            var category = ViewModel.Groups.FirstOrDefault(g => g.Key == item.GroupKey)?.Title;
            var text = $"{item.Title} — {item.SizeText}{Environment.NewLine}{category} · {item.Subtitle}";
            if (item.IsLargeFile) text += Environment.NewLine + item.LargeFilePath;
            review.Children.Add(ReviewText(text));
            if (item.GroupKey.StartsWith("Basic") && item.ScanResult is { } scan)
            {
                var files = new ListView { ItemsSource = scan.FilesToDelete, MaxHeight = 160, SelectionMode = ListViewSelectionMode.None };
                AutomationProperties.SetName(files, "Files to remove: " + item.Title);
                review.Children.Add(files);
            }
        }
    }

    private static TextBlock ReviewText(string text) =>
        new() { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 13 };

    private static DashboardItemViewModel? ExtractItem(object sender) =>
        sender is FrameworkElement { Tag: DashboardItemViewModel vm } ? vm : null;
}
