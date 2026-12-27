using MCleaner.Services;
using MCleaner.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using PageKind = MCleaner.Services.PluginCatalog.PageKind;

namespace MCleaner;

public sealed partial class MainWindow : Window
{
    private readonly Dictionary<Type, Frame> _pageFrames = new();
    private Frame? _activeFrame;
    private Frame? _ruleLabFrame;
    private Type _activePageType = typeof(HomePage);

    public MainWindow()
    {
        InitializeComponent();
        RootGrid.SizeChanged += (_, args) =>
        {
            double width = args.NewSize.Width;
            bool compact = width < 1140;
            foreach (var btn in new[] { NavHome, NavTools, NavRules, NavMore, NavSettings, NavAbout })
            {
                if (btn.Content is not StackPanel content) continue;
                var label = content.Children.OfType<TextBlock>().First();
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(btn, label.Text);
                ToolTipService.SetToolTip(btn, label.Text);
                label.Visibility = compact && (width < 940 || btn == NavMore || btn == NavSettings || btn == NavAbout)
                    ? Visibility.Collapsed : Visibility.Visible;
                btn.Padding = new Thickness(compact ? 8 : 13, 0, compact ? 8 : 13, 0);
            }
            SearchBox.Width = width < 1000 ? 115 : 184;
            BrandName.Visibility = width < 820 ? Visibility.Collapsed : Visibility.Visible;
        };
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleDragRegion);

        AppMenuVersion.Text = $"{AppInfo.AppName} {AppInfo.VersionString} · {AppInfo.MakerLine}";
        FooterVersionText.Text = $"v{AppInfo.VersionString}";

        LoadSystemInfoAsync();

        // Land directly on the modern Home Dashboard
        DispatcherQueue.TryEnqueue(() => SelectPage(PluginCatalog.Home));

        SizeChanged += (_, _) => UpdateCaptionInset();
        UpdateCaptionInset();
    }

    internal async Task VerifyNavigationAsync()
    {
        await Task.Delay(1200);
        if (_activeFrame?.Content is not HomePage home || !home.IsLoaded) throw new InvalidOperationException("Home did not load");
        foreach (int width in new[] { 880, 1560 })
        {
            AppWindow.Resize(new Windows.Graphics.SizeInt32(width, 760));
            await Task.Delay(450);
            home.CheckLayout();
        }
        await home.ViewModel.ScanAsync();
        if (!home.ViewModel.HasScanned || home.ViewModel.Groups.Count != 3) throw new InvalidOperationException("Basic preview failed");
        home.ViewModel.ModeIndex = 1;
        await Task.Delay(300);
        if (home.ViewModel.Groups.Count != 5) throw new InvalidOperationException("Advanced categories missing");
        home.ViewModel.ModeIndex = 0;
        SelectPage(PluginCatalog.Tools);
        await Task.Delay(600);
        if (_activeFrame?.Content is not ToolsPage tools || !tools.IsLoaded) throw new InvalidOperationException("Tools did not load");
        await tools.VerifyPanelsAsync();
        foreach (var tag in new[] { "Duplicates", "Disk", "History" }) { OpenTool(tag); await Task.Delay(200); }

        SelectPage(PluginCatalog.About);
        await Task.Delay(600);
        if (_activeFrame?.Content is not AboutPage about || !about.IsLoaded || !about.VersionBadge.StartsWith("v" + AppInfo.VersionString))
            throw new InvalidOperationException("About did not load");
        SelectPage(PluginCatalog.Home);
        await Task.Delay(400);
        if (_activeFrame?.Content != home || !home.IsLoaded) throw new InvalidOperationException("Home did not resume");
    }

    private void LoadSystemInfoAsync()
    {
        _ = Task.Run(() =>
        {
            var snap = SystemInfoService.GetSnapshot();
            DispatcherQueue.TryEnqueue(() =>
            {
                SystemSpecText.Text = snap.SummaryLine;
                AdminBadge.Visibility = snap.IsAdmin ? Visibility.Visible : Visibility.Collapsed;
            });
        });
    }

    // --- Top Pill Navigation --------------------------------------------------

    public void RefreshNavigationRail()
    {
        // Utilities flyout rebuilds dynamically on open; refresh pill styling here.
        UpdateNavPills();
    }

    internal void OpenTool(string tag)
    {
        SelectPage(PluginCatalog.Tools);
        if (_activeFrame?.Content is ToolsPage page) page.OpenTool(tag);
    }

    private void NavHome_Click(object sender, RoutedEventArgs e) => SelectPage(PluginCatalog.Home);
    private void NavTools_Click(object sender, RoutedEventArgs e) => SelectPage(PluginCatalog.Tools);
    private void NavRules_Click(object sender, RoutedEventArgs e) => SelectPage(PluginCatalog.Cleaner);
    private void Settings_Click(object sender, RoutedEventArgs e) => SelectPage(PluginCatalog.Settings);
    private void About_Click(object sender, RoutedEventArgs e) => SelectPage(PluginCatalog.About);

    private void UtilitiesFlyout_Opening(object sender, object e)
    {
        UtilitiesFlyout.Items.Clear();
        foreach (var kind in PluginCatalog.Visible.Where(k => k.PageType != typeof(CleanerPage)))
        {
            var item = new MenuFlyoutItem
            {
                Text = PluginCatalog.Label(kind),
                Icon = new FontIcon { Glyph = kind.Glyph }
            };
            var captured = kind;
            item.Click += (_, _) => SelectPage(captured);
            UtilitiesFlyout.Items.Add(item);
        }
    }

    private void SelectPage(PageKind kind)
    {
        ClearCurrentPageSearch();

        if (!_pageFrames.TryGetValue(kind.PageType, out var frame))
        {
            frame = new Frame { Tag = kind };
            frame.Navigate(kind.PageType, null, new EntranceNavigationTransitionInfo());
            _pageFrames[kind.PageType] = frame;
        }

        _activeFrame = frame;
        _activePageType = kind.PageType;
        RuleLabBanner.Visibility = Visibility.Collapsed;
        PageHost.Child = frame;

        UpdateNavPills();
        SyncSearchState();
    }

    private void RootGrid_ActualThemeChanged(FrameworkElement sender, object args) => UpdateNavPills();

    private void UpdateNavPills()
    {
        var activeBg = ResolveThemeBrush("NavPillActiveBrush");
        var activeFg = ResolveThemeBrush("NavPillActiveTextBrush");
        var transparent = new SolidColorBrush(Microsoft.UI.Colors.Transparent);

        bool isUtility = _activePageType != typeof(HomePage)
            && _activePageType != typeof(ToolsPage)
            && _activePageType != typeof(CleanerPage)
            && _activePageType != typeof(SettingsPage)
            && _activePageType != typeof(AboutPage)
            && _activeFrame != _ruleLabFrame;

        ApplyPillStyle(NavHome,     _activePageType == typeof(HomePage)     && _activeFrame != _ruleLabFrame, activeBg, activeFg, transparent);
        ApplyPillStyle(NavTools,    _activePageType == typeof(ToolsPage)    && _activeFrame != _ruleLabFrame, activeBg, activeFg, transparent);
        ApplyPillStyle(NavRules,    _activePageType == typeof(CleanerPage)  && _activeFrame != _ruleLabFrame, activeBg, activeFg, transparent);
        ApplyPillStyle(NavMore,     isUtility,                                                                activeBg, activeFg, transparent);
        ApplyPillStyle(NavSettings, _activePageType == typeof(SettingsPage) && _activeFrame != _ruleLabFrame, activeBg, activeFg, transparent);
        ApplyPillStyle(NavAbout,    _activePageType == typeof(AboutPage)    && _activeFrame != _ruleLabFrame, activeBg, activeFg, transparent);
    }

    private static void ApplyPillStyle(Button button, bool active, Brush? activeBg, Brush? activeFg, Brush transparent)
    {
        button.Background = active && activeBg is not null ? activeBg : transparent;
        if (active && activeFg is not null)
            button.Foreground = activeFg;
        else
            button.ClearValue(Control.ForegroundProperty);
    }

    private Brush? ResolveThemeBrush(string key)
    {
        var themeKey = RootGrid.ActualTheme switch
        {
            ElementTheme.Dark => "Dark",
            ElementTheme.Light => "Light",
            _ => "Default"
        };

        if (Application.Current.Resources.ThemeDictionaries.TryGetValue(themeKey, out var dictObj)
            && dictObj is ResourceDictionary themeDict
            && themeDict.TryGetValue(key, out var val)
            && val is Brush themedBrush)
        {
            return themedBrush;
        }

        if (Application.Current.Resources.TryGetValue(key, out var appRes) && appRes is Brush fallback)
            return fallback;

        return null;
    }

    private void ToggleTheme_Click(object sender, RoutedEventArgs e)
    {
        var next = RootGrid.ActualTheme == ElementTheme.Dark ? "Light" : "Dark";
        AppSettings.Instance.Theme = next;
        AppSettings.Instance.Save();
        (Application.Current as App)?.ApplyTheme(next);
    }

    // --- Dynamic Rule Lab Support (called by RuleLabPage.Open) ----------------

    public T OpenTab<T>(string header) where T : Page
    {
        ClearCurrentPageSearch();

        var frame = new Frame { Tag = new PageKind(typeof(T), "\uE9F5", "", header) };
        frame.Navigate(typeof(T), null, new EntranceNavigationTransitionInfo());

        _ruleLabFrame = frame;
        _activeFrame = frame;
        RuleLabBannerTitle.Text = $"Rule Lab — {header}";
        RuleLabBanner.Visibility = Visibility.Visible;
        PageHost.Child = frame;

        UpdateNavPills();
        SyncSearchState();

        return (T)frame.Content;
    }

    private void CloseRuleLab_Click(object sender, RoutedEventArgs e)
    {
        _ruleLabFrame = null;
        RuleLabBanner.Visibility = Visibility.Collapsed;
        SelectPage(PluginCatalog.Home);
    }

    // --- Active page helpers --------------------------------------------------

    private object? ActivePage => _activeFrame?.Content;

    private void ClearCurrentPageSearch()
    {
        if (ActivePage is ISearchablePage searchable && !string.IsNullOrEmpty(SearchBox.Text))
            searchable.OnSearch("");
        SearchBox.Text = "";
    }

    private async void Website_Click(object sender, RoutedEventArgs e) =>
        await AppLinks.OpenAsync(AppLinks.Site);

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e) =>
        await AppLinks.OpenAsync(AppLinks.LatestRelease);

    private int _pageActionCount;

    private void AppMenu_Opening(object sender, object e)
    {
        for (int i = 0; i < _pageActionCount; i++)
            AppMenu.Items.RemoveAt(0);
        _pageActionCount = 0;

        if (ActivePage is IPageActions provider)
        {
            var scratch = new MenuFlyout();
            provider.BuildActions(scratch);
            var items = scratch.Items.ToList();
            scratch.Items.Clear();
            foreach (var item in items)
                AppMenu.Items.Insert(_pageActionCount++, item);
        }

        AppMenuSeparator.Visibility = _pageActionCount > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Refresh_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ActivePage is not IRefreshablePage page) return;
        page.Refresh();
        args.Handled = true;
    }

    private void SearchShortcut_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ActivePage is not ISearchablePage) return;
        SearchBox.Focus(FocusState.Programmatic);
        args.Handled = true;
    }

    private void SyncSearchState()
    {
        bool searchable = ActivePage is ISearchablePage;
        SearchBox.Visibility = searchable ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs e)
    {
        if (e.Reason == AutoSuggestionBoxTextChangeReason.UserInput
            && ActivePage is ISearchablePage page)
            page.OnSearch(sender.Text);
    }

    public void ClearSearch()
    {
        SearchBox.Text = "";
        if (ActivePage is ISearchablePage page) page.OnSearch("");
    }

    private void UpdateCaptionInset()
    {
        double scale = Content?.XamlRoot?.RasterizationScale ?? 1.0;
        if (scale <= 0) scale = 1.0;

        CaptionSpacer.Width = AppWindow.TitleBar.RightInset / scale;
    }
}
