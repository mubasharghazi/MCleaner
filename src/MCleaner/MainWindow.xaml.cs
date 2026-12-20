using MCleaner.Services;
using MCleaner.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using PageKind = MCleaner.Services.PluginCatalog.PageKind;

namespace MCleaner;

public sealed partial class MainWindow : Window
{
    private readonly Dictionary<Type, Frame> _pageFrames = new();
    private readonly Dictionary<Type, (Button Button, Rectangle Indicator)> _railButtons = new();
    private Frame? _activeFrame;
    private Frame? _ruleLabFrame;
    private Type _activePageType = typeof(CleanerPage);

    public MainWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleDragRegion);

        AppMenuVersion.Text = $"{AppInfo.AppName} {AppInfo.VersionString} · {AppInfo.MakerLine}";
        FooterVersionText.Text = $"v{AppInfo.VersionString}";

        BuildNavigationRail();
        LoadSystemInfoAsync();

        DispatcherQueue.TryEnqueue(() => SelectPage(PluginCatalog.Cleaner));

        SizeChanged += (_, _) => UpdateCaptionInset();
        UpdateCaptionInset();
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

    // --- Classic CCleaner Left Navigation Rail --------------------------------

    public void RefreshNavigationRail()
    {
        BuildNavigationRail();
        UpdateRailSelection();
    }

    private void BuildNavigationRail()
    {
        NavRailItems.Children.Clear();
        SettingsRailHost.Children.Clear();
        _railButtons.Clear();

        foreach (var kind in PluginCatalog.Visible)
        {
            var (btn, indicator) = CreateRailButton(kind.Glyph, PluginCatalog.Label(kind), () => SelectPage(kind));
            _railButtons[kind.PageType] = (btn, indicator);
            NavRailItems.Children.Add(btn);
        }

        var (settingsBtn, settingsInd) = CreateRailButton(
            PluginCatalog.Settings.Glyph,
            PluginCatalog.Label(PluginCatalog.Settings),
            () => SelectPage(PluginCatalog.Settings));
        _railButtons[PluginCatalog.Settings.PageType] = (settingsBtn, settingsInd);
        SettingsRailHost.Children.Add(settingsBtn);

        var (aboutBtn, aboutInd) = CreateRailButton(
            PluginCatalog.About.Glyph,
            "About",
            () => SelectPage(PluginCatalog.About));
        _railButtons[PluginCatalog.About.PageType] = (aboutBtn, aboutInd);
        SettingsRailHost.Children.Add(aboutBtn);
    }

    private (Button Button, Rectangle Indicator) CreateRailButton(string glyph, string label, Action onClick)
    {
        var indicator = new Rectangle
        {
            Width = 3,
            Height = 26,
            RadiusX = 1.5,
            RadiusY = 1.5,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed
        };

        var contentStack = new StackPanel
        {
            Spacing = 4,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new FontIcon { Glyph = glyph, FontSize = 19, HorizontalAlignment = HorizontalAlignment.Center },
                new TextBlock
                {
                    Text = label,
                    FontSize = 11,
                    FontWeight = Microsoft.UI.Text.FontWeights.Medium,
                    TextAlignment = TextAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxWidth = 76
                }
            }
        };

        var root = new Grid();
        root.Children.Add(indicator);
        root.Children.Add(contentStack);

        var button = new Button
        {
            Content = root,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Height = 56,
            Padding = new Thickness(2, 5, 2, 5),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(0),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent)
        };
        ToolTipService.SetToolTip(button, label);
        button.Click += (_, _) => onClick();

        return (button, indicator);
    }

    private void SelectPage(PageKind kind)
    {
        ClearCurrentPageSearch();

        if (!_pageFrames.TryGetValue(kind.PageType, out var frame))
        {
            frame = new Frame { Tag = kind };
            frame.Navigate(kind.PageType, null, new SuppressNavigationTransitionInfo());
            _pageFrames[kind.PageType] = frame;
        }

        _activeFrame = frame;
        _activePageType = kind.PageType;
        RuleLabBanner.Visibility = Visibility.Collapsed;
        PageHost.Child = frame;

        UpdateRailSelection();
        SyncSearchState();
    }

    private void RootGrid_ActualThemeChanged(FrameworkElement sender, object args) => UpdateRailSelection();

    private void UpdateRailSelection()
    {
        var activeBg = ResolveThemeBrush("ShellRailActiveBrush");
        var accentBrush = ResolveThemeBrush("BrandAccentBrush");
        var transparent = new SolidColorBrush(Microsoft.UI.Colors.Transparent);

        foreach (var (pageType, entry) in _railButtons)
        {
            bool isSelected = pageType == _activePageType && _activeFrame != _ruleLabFrame;
            if (accentBrush is not null) entry.Indicator.Fill = accentBrush;
            entry.Indicator.Visibility = isSelected ? Visibility.Visible : Visibility.Collapsed;
            entry.Button.Background = isSelected && activeBg is not null ? activeBg : transparent;
        }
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

    // --- Dynamic Rule Lab Support (called by RuleLabPage.Open) ----------------

    public T OpenTab<T>(string header) where T : Page
    {
        ClearCurrentPageSearch();

        var frame = new Frame { Tag = new PageKind(typeof(T), "\uE9F5", "", header) };
        frame.Navigate(typeof(T), null, new SuppressNavigationTransitionInfo());

        _ruleLabFrame = frame;
        _activeFrame = frame;
        RuleLabBannerTitle.Text = $"Rule Lab — {header}";
        RuleLabBanner.Visibility = Visibility.Visible;
        PageHost.Child = frame;

        UpdateRailSelection();
        SyncSearchState();

        return (T)frame.Content;
    }

    private void CloseRuleLab_Click(object sender, RoutedEventArgs e)
    {
        _ruleLabFrame = null;
        RuleLabBanner.Visibility = Visibility.Collapsed;
        SelectPage(PluginCatalog.Cleaner);
    }

    // --- Active page helpers --------------------------------------------------

    private object? ActivePage => _activeFrame?.Content;

    private void ClearCurrentPageSearch()
    {
        if (ActivePage is ISearchablePage searchable && !string.IsNullOrEmpty(SearchBox.Text))
            searchable.OnSearch("");
        SearchBox.Text = "";
    }

    private void Settings_Click(object sender, RoutedEventArgs e) => SelectPage(PluginCatalog.Settings);
    private void About_Click(object sender, RoutedEventArgs e) => SelectPage(PluginCatalog.About);

    // --- App Menu & Shortcuts -------------------------------------------------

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

    // --- Search ---------------------------------------------------------------

    private void SyncSearchState()
    {
        bool searchable = ActivePage is ISearchablePage;
        SearchBox.IsEnabled = searchable;
        SearchBox.Opacity = searchable ? 1.0 : 0.45;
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
