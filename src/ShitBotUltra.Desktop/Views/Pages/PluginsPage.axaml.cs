using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;
using shitbotteam.ultra.desktop.Views.Dialogs;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class PluginsPage : UserControl, IDraftPage
{
    public LocalizationService I18n => LocalizationService.Current;
    public PluginsViewModel ViewModel { get; }
    public bool HasUnsavedChanges => ViewModel.IsDirty || ViewModel.IsSaving;

    public PluginsPage(PluginsViewModel viewModel)
    {
        ViewModel = viewModel;
        DataContext = ViewModel;

        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        I18n.LanguageChanged += SyncStatusText;
        SyncStatusText();
        if (!ViewModel.IsDirty) ViewModel.RefreshCommand.Execute(null);
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        I18n.LanguageChanged -= SyncStatusText;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(PluginsViewModel.StatusMessage))
            SyncStatusText();
    }

    private void SyncStatusText() => StatusBannerText.Text = I18n.Text(ViewModel.StatusMessage);

    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is ListBox { SelectedItem: PluginRow row })
            ViewModel.SelectedId = row.Id;
    }

    private Task<bool> ConfirmAsync(string title, string content, string action) =>
        ModalDialog.ShowConfirmAsync(
            ModalDialog.RequireOwner(),
            I18n.Text(title),
            I18n.Text(content),
            I18n.Text(action),
            I18n.Text("Cancel"));

    private async void OnOpen(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.IsDirty && !await ConfirmAsync("Discard plugin draft?", "Loading another plugin replaces the current grant and configuration draft.", "Discard and load"))
            return;
        await ViewModel.OpenAsync();
    }

    private async void OnImport(object? sender, RoutedEventArgs e)
    {
        try
        {
            var path = await DesktopFilePicker.PickAsync(".zip");
            if (path is not null) await ViewModel.ImportAsync(path);
        }
        catch (Exception ex)
        {
            ViewModel.StatusMessage = ex.Message;
        }
    }

    private async void OnEnable(object? sender, RoutedEventArgs e)
    {
        if (await ConfirmAsync("Enable this plugin?", "The selected code will run with the capabilities and scopes shown above.", "Enable"))
            await ViewModel.EnableAsync();
    }

    private async void OnDisable(object? sender, RoutedEventArgs e) => await ViewModel.DisableAsync();

    private async void OnRemove(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.IsDirty && !await ConfirmAsync("Discard plugin draft?", "Removing the package discards the current local draft.", "Discard draft"))
            return;
        if (await ConfirmAsync("Remove package?", "Core removes the package and retains its plugin data according to its policy.", "Remove"))
            await ViewModel.RemoveAsync();
    }

    private async void OnProvider(object? sender, RoutedEventArgs e) => await ViewModel.ProviderAsync();
}
