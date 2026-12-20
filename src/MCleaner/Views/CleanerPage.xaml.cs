using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MCleaner.Services;
using MCleaner.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace MCleaner.Views;

/// <summary>Cleaner page: entry tree on the left, results on the right, one footer.</summary>
public sealed partial class CleanerPage : Page, ISearchablePage, IPageActions, IRefreshablePage
{
    public CleanerPageViewModel ViewModel { get; } = new();

    public CleanerPage()
    {
        InitializeComponent();
        ViewModel.PropertyChanged += (_, _) => UpdateStatusBar();
        ViewModel.Categories.CollectionChanged += (_, _) => UpdateStatusBar();
        Loaded += async (_, _) => { if (!ViewModel.IsBusy) await ViewModel.LoadWinapp2Async(CleanerPageViewModel.DatabasePaths()); };
    }

    public void OnSearch(string text) => ViewModel.SearchText = text;

    // Applying a seed runs Analyze, which only scans visible entries, so the filter goes.
    private async void ShareSelection_Click(object sender, RoutedEventArgs e)
    {
        (Application.Current as App)?.MainWindow?.ClearSearch();
        await SelectionPresetDialog.OpenAsync(ViewModel, XamlRoot, ActualTheme);
    }

    // --- IPageActions --------------------------------------------------------
    public void BuildActions(MenuFlyout flyout)
    {
        flyout.AddItem(ResourceService.Get("St_MenuSelectAll"), () => ViewModel.SelectAllCommand.Execute(null));
        flyout.AddItem(ResourceService.Get("St_MenuSelectNone"), () => ViewModel.SelectNoneCommand.Execute(null));
        flyout.AddItem(ResourceService.Get("St_MenuSelectDefaults"), () => ViewModel.SelectDefaultsCommand.Execute(null));
        flyout.Items.Add(new MenuFlyoutSeparator());
        flyout.AddItem(ResourceService.Get("St_MenuRefresh"), Refresh);
    }

    // CanExecute keeps F5 from starting a second load while one is running.
    public void Refresh()
    {
        if (ViewModel.RefreshCommand.CanExecute(null))
            ViewModel.RefreshCommand.Execute(null);
    }

    private void EntryCheck_Changed(object sender, RoutedEventArgs e) => UpdateStatusBar();

    // Counts span the whole tree, so they are computed here rather than bound.
    // Scan status and results live in the run header above the results.
    private void UpdateStatusBar()
    {
        var entries = ViewModel.Categories.SelectMany(c => c.Entries).ToList();
        // "140 of 179 selected", the 4116 in the whole database never helped anyone
        StatusCounts.Text = ResourceService.Fmt("St_StatusSelected", entries.Count(entry => entry.IsSelected), entries.Count);    }

    private async void EntryExplain_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem { Tag: CleanerEntryViewModel vm }) return;

        var textBlock = new TextBlock
        {
            Text = ResourceService.Get("DlgExplainThinking"),
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 400
        };

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Title = vm.Name,
            CloseButtonText = ResourceService.Get("DlgExplainClose"),
            Content = textBlock
        };

        var showTask = dialog.ShowAsync().AsTask();
        textBlock.Text = await AiExplainer.ExplainAsync(vm.Entry);
        await showTask;
    }

    private void EntrySource_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem { Tag: CleanerEntryViewModel vm }) return;
        RuleLabPage.Open(vm.ShortName, vm.Entry.RawText);
    }

}
