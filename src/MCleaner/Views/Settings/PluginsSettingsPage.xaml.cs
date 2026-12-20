using MCleaner.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace MCleaner.Views.Settings;

public sealed partial class PluginsSettingsPage : Page
{
    public List<PluginRow> Rows { get; } =
        PluginCatalog.All.Where(k => k.Optional).Select(k => new PluginRow(k)).ToList();

    public PluginsSettingsPage() => InitializeComponent();
}

public sealed class PluginRow(PluginCatalog.PageKind kind)
{
    public string Label { get; } = PluginCatalog.Label(kind);
    public string Description { get; } = PluginCatalog.Description(kind);
    public string Glyph => kind.Glyph;

    public bool IsOn
    {
        get => PluginCatalog.IsOn(kind);
        set
        {
            PluginCatalog.Set(kind, value);
            (Application.Current as App)?.MainWindow?.RefreshNavigationRail();
        }
    }
}
