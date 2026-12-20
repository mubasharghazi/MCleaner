using MCleaner.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace MCleaner.Views;

public sealed partial class HomePage : Page
{
    public DashboardViewModel ViewModel { get; } = new();

    public HomePage()
    {
        InitializeComponent();
    }

    private async void RowClean_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.IsBusy || ExtractItem(sender) is not { } item) return;
        var dialog = new ContentDialog { XamlRoot = XamlRoot, RequestedTheme = ActualTheme,
            Title = item.IsLargeFile ? "Move to Recycle Bin?" : "Clean this rule permanently?",
            Content = $"{item.Title} • {item.SizeText}\n{item.Subtitle}\n{item.LargeFilePath}",
            PrimaryButtonText = "Continue", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Close };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary) await ViewModel.CleanSingleItemAsync(item);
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

    private async void DryRunPreview_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Title = "Dry-Run Cleanup Preview",
            Content = new ScrollViewer
            {
                MaxHeight = 360,
                Content = new TextBlock
                {
                    Text = ViewModel.BuildDryRunReportText(),
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 13
                }
            },
            PrimaryButtonText = "Proceed & Clean",
            CloseButtonText = "Close",
            DefaultButton = ContentDialogButton.Close
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            await ViewModel.CleanSelectedAsync();
    }

    private async void CleanSelected_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Title = "Confirm Cleanup",
            Content = new TextBlock
            {
                Text = ViewModel.BuildDryRunReportText(),
                TextWrapping = TextWrapping.Wrap,
                FontSize = 13
            },
            PrimaryButtonText = "Clean Selected",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            await ViewModel.CleanSelectedAsync();
    }

    private static DashboardItemViewModel? ExtractItem(object sender) =>
        sender is FrameworkElement { Tag: DashboardItemViewModel vm } ? vm : null;
}
