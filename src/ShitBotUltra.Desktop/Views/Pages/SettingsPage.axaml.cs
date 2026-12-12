using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;
using shitbotteam.ultra.desktop.Views.Dialogs;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class SettingsPage : UserControl, IDraftPage
{
    public SettingsViewModel ViewModel { get; }
    public bool HasUnsavedChanges => ViewModel.IsDirty || ViewModel.IsSaving || !string.IsNullOrEmpty(ViewModel.TokenInput);
    public LocalizationService I18n => LocalizationService.Current;

    private bool _syncingLanguage;
    private bool _syncingPassword;

    public SettingsPage(SettingsViewModel viewModel)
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
        SyncPasswordBox();
        SyncLanguagePicker();
        SyncStatusText();
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        I18n.LanguageChanged -= SyncStatusText;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(SettingsViewModel.StatusMessage))
            SyncStatusText();
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(SettingsViewModel.Language))
            SyncLanguagePicker();
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(SettingsViewModel.TokenInput))
            SyncPasswordBox();
    }

    private void SyncStatusText() => StatusBannerText.Text = I18n.Text(ViewModel.StatusMessage);

    private void SyncPasswordBox()
    {
        if ((AdminTokenBox.Text ?? "") == ViewModel.TokenInput) return;
        _syncingPassword = true;
        try { AdminTokenBox.Text = ViewModel.TokenInput; }
        finally { _syncingPassword = false; }
    }

    private void SyncLanguagePicker()
    {
        _syncingLanguage = true;
        try
        {
            foreach (var obj in LanguagePicker.Items)
            {
                if (obj is ComboBoxItem item && string.Equals(item.Tag as string, ViewModel.Language, StringComparison.Ordinal))
                {
                    LanguagePicker.SelectedItem = item;
                    return;
                }
            }
            if (LanguagePicker.Items.Count > 0) LanguagePicker.SelectedIndex = 0;
        }
        finally
        {
            _syncingLanguage = false;
        }
    }

    private void OnLanguageChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingLanguage || LanguagePicker.SelectedItem is not ComboBoxItem { Tag: string lang }) return;
        ViewModel.Language = lang;
    }

    private void OnPasswordChanged(object? sender, TextChangedEventArgs e)
    {
        if (_syncingPassword) return;
        ViewModel.TokenInput = AdminTokenBox.Text ?? "";
    }

    private async void OnConnectClicked(object? sender, RoutedEventArgs e)
    {
        await ViewModel.ConnectCommand.ExecuteAsync(null);
        SyncPasswordBox();
    }

    private async void OnReloadDiscardClicked(object? sender, RoutedEventArgs e)
    {
        if (!ViewModel.IsDirty)
        {
            await ViewModel.ReloadDiscardAsync();
            return;
        }

        if (await ModalDialog.ShowConfirmAsync(
            ModalDialog.RequireOwner(),
            I18n.Text("Discard Desktop preferences?"),
            I18n.Text("The current endpoint, Core host path or language has not been saved. Reloading restores the saved preferences."),
            I18n.Text("Discard and reload"),
            I18n.Text("Keep changes")))
        {
            await ViewModel.ReloadDiscardAsync();
        }
    }

    private async void OnChangeAdminTokenClicked(object? sender, RoutedEventArgs e)
    {
        var updated = await AdminTokenDialog.ShowAsync(ModalDialog.RequireOwner(), ViewModel.Main);
        if (!string.IsNullOrEmpty(updated))
        {
            ViewModel.StatusMessage = I18n.IsChinese
                ? $"管理 Token 已更新（请妥善保存）：{updated}"
                : $"Admin token updated (save a copy): {updated}";
        }
    }
}
