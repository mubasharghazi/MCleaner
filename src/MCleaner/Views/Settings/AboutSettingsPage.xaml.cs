using MCleaner.Services;
using MCleaner.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.Windows.Storage.Pickers;

namespace MCleaner.Views.Settings;

public sealed partial class AboutSettingsPage : Page
{
    public SettingsPageViewModel ViewModel { get; private set; } = null!;
    public string AppVersion => $"v{AppInfo.DisplayVersion}";
    public string MakerLine => AppInfo.MakerLine;
    public string ProductDescription => AppInfo.ShortDescription;
    public string ContactLine => $"Website: {AppInfo.WebsitePlaceholder}  ·  Support: {AppInfo.ContactEmailPlaceholder}";

    public string FluentCleanerMitLicense =>
        "MIT License\n\n" +
        "Copyright (c) 2026 A Belim app creation\n\n" +
        "Permission is hereby granted, free of charge, to any person obtaining a copy\n" +
        "of this software and associated documentation files (the \"Software\"), to deal\n" +
        "in the Software without restriction, including without limitation the rights\n" +
        "to use, copy, modify, merge, publish, distribute, sublicense, and/or sell\n" +
        "copies of the Software, and to permit persons to whom the Software is\n" +
        "furnished to do so, subject to the following conditions:\n\n" +
        "The above copyright notice and this permission notice shall be included in all\n" +
        "copies or substantial portions of the Software.\n\n" +
        "THE SOFTWARE IS PROVIDED \"AS IS\", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR\n" +
        "IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,\n" +
        "FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE\n" +
        "AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER\n" +
        "LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,\n" +
        "OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE\n" +
        "SOFTWARE.";

    public AboutSettingsPage()
    {
        InitializeComponent();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e) => ViewModel = (SettingsPageViewModel)e.Parameter;

    private async void Link_GitHub(object sender, RoutedEventArgs e) => await AppLinks.OpenAsync(AppLinks.Site);
    private async void Link_Issues(object sender, RoutedEventArgs e) => await AppLinks.OpenAsync(AppLinks.Issues);
    private async void Link_Faq(object sender, RoutedEventArgs e)    => await AppLinks.OpenAsync(AppLinks.Faq);

    private async void ExportSettings_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileSavePicker(App.MainWindowId) { SuggestedStartLocation = PickerLocationId.Desktop, SuggestedFileName = "mcleaner-settings" };
        picker.FileTypeChoices.Add("JSON", [".json"]);

        var file = await picker.PickSaveFileAsync();
        if (file is null) return;

        try
        {
            AppSettings.ExportTo(file.Path);
            ViewModel.StatusText = ResourceService.Fmt("St_ExportSuccess", Path.GetFileName(file.Path));
        }
        catch (Exception ex) { ViewModel.StatusText = ResourceService.Fmt("St_ExportFailed", ex.Message); }
    }

    private async void ImportSettings_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker(App.MainWindowId) { SuggestedStartLocation = PickerLocationId.Desktop };
        picker.FileTypeFilter.Add(".json");

        var file = await picker.PickSingleFileAsync();
        if (file is null) return;

        try
        {
            AppSettings.ImportFrom(file.Path);
            ViewModel.Refresh();
            ViewModel.StatusText = ResourceService.Fmt("St_ImportSuccess", Path.GetFileName(file.Path));
        }
        catch (Exception ex) { ViewModel.StatusText = ResourceService.Fmt("St_ImportFailed", ex.Message); }
    }
}
