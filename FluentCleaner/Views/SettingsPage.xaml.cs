using FluentCleaner.ViewModels;
using FluentCleaner.Views.Settings;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;

namespace FluentCleaner.Views;

public sealed partial class SettingsPage : Page
{
    private static readonly Dictionary<string, Type> Sections = new()
    {
        ["General"]    = typeof(GeneralSettingsPage),
        ["Exclusions"] = typeof(ExclusionsSettingsPage),
        ["Tasks"]      = typeof(TasksSettingsPage),
        ["History"]    = typeof(HistorySettingsPage),
        ["AI"]         = typeof(AiSettingsPage),
        ["Scheduler"]  = typeof(SchedulerSettingsPage),
        ["Plugins"]    = typeof(PluginsSettingsPage),
        ["About"]      = typeof(AboutSettingsPage),
    };

    private static readonly Dictionary<string, string> Glyphs = new()
    {
        ["General"] = "\uE713", ["Exclusions"] = "\uEA18", ["Tasks"] = "\uE9D5", ["History"] = "\uE81C",
        ["AI"] = "\uE82F", ["Scheduler"] = "\uE787", ["Plugins"] = "\uEA86", ["About"] = "\uE946",
    };

    public SettingsPageViewModel ViewModel { get; } = new();

    public SettingsPage()
    {
        InitializeComponent();

        foreach (var item in SettingsNav.Items.OfType<ListViewItem>())
            if (item is { Tag: string tag, Content: string name } && Glyphs.TryGetValue(tag, out var glyph))
                item.Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 12,
                    Children = { new FontIcon { Glyph = glyph, FontSize = 16 }, new TextBlock { Text = name } }
                };

        SettingsNav.SelectedIndex = 0;

        Loaded += (_, _) => ViewModel.Refresh();
    }

    private void SettingsNav_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SettingsNav.SelectedItem is not ListViewItem { Tag: string tag } || !Sections.TryGetValue(tag, out var page)) return;
        SectionFrame.Navigate(page, ViewModel, new SuppressNavigationTransitionInfo());
    }
}
