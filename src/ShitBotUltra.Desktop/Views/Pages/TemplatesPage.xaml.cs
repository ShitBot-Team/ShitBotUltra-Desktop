using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Streams;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class TemplatesPage : Page, IDraftPage
{
    public shitbotteam.ultra.desktop.Services.LocalizationService I18n => shitbotteam.ultra.desktop.Services.LocalizationService.Current;
    public TemplatesViewModel ViewModel { get; }
    private string _selectedFile = "";
    private byte[]? _previewBytes;
    public bool HasUnsavedChanges => ViewModel.IsDirty || ViewModel.IsSaving;
    public TemplatesPage(TemplatesViewModel viewModel)
    {
        ViewModel = viewModel; InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += (_, _) => { ViewModel.PreviewInvalidated -= ClearPreview; ClearPreview(); };
    }
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel.PreviewInvalidated += ClearPreview;
        if (!ViewModel.IsDirty) ViewModel.RefreshCommand.Execute(null);
    }
    private void ClearPreview() { _previewBytes = null; PreviewImage.Source = null; ViewModel.HasPreview = false; }
    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    { if (((ListView)sender).SelectedItem is TemplateRow row) ViewModel.SelectedId = row.Id; }
    private void OnFileSelected(object sender, SelectionChangedEventArgs e)
    { _selectedFile = ((ListView)sender).SelectedItem as string ?? ""; }
    private async Task<bool> Confirm(string title, string content, string action)
    {
        var dialog = new ContentDialog { Title = I18n.Text(title), Content = I18n.Text(content), PrimaryButtonText = I18n.Text(action),
            CloseButtonText = I18n.Text("Cancel"), DefaultButton = ContentDialogButton.Close, XamlRoot = XamlRoot };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }
    private async void OnOpen(object sender, RoutedEventArgs e)
    {
        if (ViewModel.IsDirty && !await Confirm("Discard template draft?", "Loading another template replaces the current unsaved file and style edits.", "Discard and load")) return;
        await ViewModel.OpenAsync();
    }
    private async void OnImport(object sender, RoutedEventArgs e)
    {
        try
        {
            if (ViewModel.IsDirty && !await Confirm("Discard template draft?", "Loading another template replaces the current unsaved file and style edits.", "Discard and load")) return;
            var path = await DesktopFilePicker.PickAsync(".zip"); if (path is not null) await ViewModel.ImportAsync(path);
        }
        catch (Exception ex) { ViewModel.StatusMessage = ex.Message; }
    }
    private async void OnLoadFiles(object sender, RoutedEventArgs e)
    {
        if (ViewModel.FileDirty && !await Confirm("Discard file draft?", "Loading another version replaces the current file draft.", "Discard and load")) return;
        await ViewModel.LoadFilesAsync();
    }
    private async void OnOpenFile(object sender, RoutedEventArgs e)
    {
        if (ViewModel.FileDirty && !await Confirm("Discard file draft?", "Reading a file replaces the current file draft.", "Discard and read")) return;
        var path = string.IsNullOrEmpty(_selectedFile) ? ViewModel.FilePath : _selectedFile;
        await ViewModel.OpenFileAsync(path);
    }
    private async void OnSaveFile(object sender, RoutedEventArgs e) => await ViewModel.SaveFileAsync(false);
    private async void OnDeleteFile(object sender, RoutedEventArgs e)
    { if (await Confirm("Delete this file from a new draft?", "The published version is unchanged until a version is published.", "Delete")) await ViewModel.SaveFileAsync(true); }
    private async void OnDefaults(object sender, RoutedEventArgs e) => await ViewModel.SaveDefaultsAsync();
    private async void OnPublish(object sender, RoutedEventArgs e)
    { if (await Confirm("Publish selected version?", "The selected saved version becomes the published template.", "Publish")) await ViewModel.PublishAsync(false); }
    private async void OnRestore(object sender, RoutedEventArgs e)
    { if (await Confirm("Restore built-in template?", "Core will restore the built-in published version; saved drafts remain available.", "Restore")) await ViewModel.PublishAsync(true); }
    private async void OnProvider(object sender, RoutedEventArgs e) => await ViewModel.ProviderAsync();
    private async void OnRender(object sender, RoutedEventArgs e)
    {
        var bytes = await ViewModel.RenderAsync();
        if (bytes is null) return;
        try
        {
            using var stream = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(stream.GetOutputStreamAt(0)))
            { writer.WriteBytes(bytes); await writer.StoreAsync(); await writer.FlushAsync(); }
            stream.Seek(0);
            var bitmap = new BitmapImage();
            await bitmap.SetSourceAsync(stream);
            PreviewImage.Source = bitmap;
            _previewBytes = bytes;
        }
        catch (Exception ex) { ClearPreview(); ViewModel.StatusMessage = $"Could not display the preview: {ex.Message}"; }
    }
    private async void OnSavePreview(object sender, RoutedEventArgs e)
    {
        if (_previewBytes is null) return;
        try { await ManagementPageFiles.SaveImageAsync(_previewBytes); }
        catch (Exception ex) { ViewModel.StatusMessage = ex.Message; }
    }
    private async void OnRefreshBrowser(object sender, RoutedEventArgs e) => await ViewModel.RefreshBrowserStateAsync();
    private async void OnLoadBrowserVersions(object sender, RoutedEventArgs e) => await ViewModel.LoadBrowserVersionsAsync();
    private async void OnDownloadBrowser(object sender, RoutedEventArgs e) => await ViewModel.DownloadBrowserAsync();
    private async void OnCancelBrowserDownload(object sender, RoutedEventArgs e) => await ViewModel.CancelBrowserDownloadAsync();
    private async void OnProbeApplyBrowser(object sender, RoutedEventArgs e) => await ViewModel.ProbeAndApplyBrowserAsync();
    private async void OnUninstallBrowser(object sender, RoutedEventArgs e)
    {
        if (await Confirm("Uninstall managed ChromeHeadlessShell?", "Core will remove the managed ChromeHeadlessShell directory and clear its configured browser path.", "Uninstall"))
            await ViewModel.UninstallBrowserAsync();
    }
}
