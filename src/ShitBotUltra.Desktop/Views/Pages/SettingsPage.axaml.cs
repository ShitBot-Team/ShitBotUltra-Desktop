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
    private bool _syncingNetworkMode;
    private bool _syncingWebUi;

    public SettingsPage(SettingsViewModel viewModel)
    {
        ViewModel = viewModel;
        DataContext = ViewModel;

        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private async void OnLoaded(object? sender, RoutedEventArgs e)
    {
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        ViewModel.Main.PropertyChanged += OnMainViewModelPropertyChanged;
        I18n.LanguageChanged += SyncStatusText;
        SyncPasswordBox();
        SyncLanguagePicker();
        SyncNetworkModePicker();
        SyncWebUiToggle();
        SyncStatusText();
        if (ViewModel.CanManageNetworkAccess && !ViewModel.HasNetworkAccessLoaded)
            await ViewModel.RefreshNetworkAccessAsync();
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        ViewModel.Main.PropertyChanged -= OnMainViewModelPropertyChanged;
        I18n.LanguageChanged -= SyncStatusText;
    }

    private void OnMainViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.WebUiEnabled):
                SyncWebUiToggle();
                break;
            case nameof(MainViewModel.ConnectionModeText):
            case nameof(MainViewModel.WebUiMessage):
                SyncStatusText();
                break;
            case null or "":
                SyncWebUiToggle();
                SyncStatusText();
                break;
        }
    }

    private void SyncWebUiToggle()
    {
        _syncingWebUi = true;
        try
        {
            if (WebUiToggle.IsChecked != ViewModel.Main.WebUiEnabled)
                WebUiToggle.IsChecked = ViewModel.Main.WebUiEnabled;
        }
        finally
        {
            _syncingWebUi = false;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName is nameof(SettingsViewModel.StatusMessage)
                or nameof(SettingsViewModel.NetworkAccessStatus)
                or nameof(SettingsViewModel.NetworkAccessWarning))
        {
            SyncStatusText();
        }
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(SettingsViewModel.Language))
            SyncLanguagePicker();
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(SettingsViewModel.TokenInput))
            SyncPasswordBox();
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(SettingsViewModel.NetworkMode))
            SyncNetworkModePicker();
    }

    private void SyncStatusText()
    {
        StatusBannerText.Text = I18n.Text(ViewModel.StatusMessage);
        NetworkAccessStatusText.Text = I18n.Text(ViewModel.NetworkAccessStatus);
        NetworkAccessWarningText.Text = I18n.Text(ViewModel.NetworkAccessWarning);
        ConnectionModeBannerText.Text = I18n.Text(ViewModel.Main.ConnectionModeText);
        WebUiStatusBannerText.Text = I18n.Text(ViewModel.Main.WebUiMessage);
    }

    private void SyncNetworkModePicker()
    {
        _syncingNetworkMode = true;
        try
        {
            foreach (var obj in NetworkModePicker.Items)
            {
                if (obj is ComboBoxItem item && string.Equals(item.Tag as string, ViewModel.NetworkMode, StringComparison.Ordinal))
                {
                    NetworkModePicker.SelectedItem = item;
                    return;
                }
            }
            if (NetworkModePicker.Items.Count > 0) NetworkModePicker.SelectedIndex = 0;
        }
        finally
        {
            _syncingNetworkMode = false;
        }
    }

    private async Task<bool> EnsureCustomAdminTokenForRemoteAsync()
    {
        if (await ViewModel.CheckHasCustomAdminTokenAsync())
            return true;

        var updated = await AdminTokenDialog.ShowAsync(
            ModalDialog.RequireOwner(),
            ViewModel.Main,
            I18n.Text("Opening LAN or Public network access requires setting a custom non-default Admin Token first. Please enter or generate a secure token before continuing."));
        if (string.IsNullOrWhiteSpace(updated) || !await ViewModel.CheckHasCustomAdminTokenAsync())
        {
            ViewModel.RevertNetworkModeToLoopback(
                I18n.Text("Cannot enable LAN or Public access without a custom non-default admin token. Reverted to Localhost (127.0.0.1)."));
            SyncNetworkModePicker();
            return false;
        }
        ViewModel.MarkCustomTokenConfigured();
        return true;
    }

    private async void OnNetworkModeChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingNetworkMode || NetworkModePicker.SelectedItem is not ComboBoxItem { Tag: string mode })
            return;

        if (mode is "lan" or "public" && ViewModel.CanManageNetworkAccess && !await EnsureCustomAdminTokenForRemoteAsync())
            return;

        ViewModel.ApplyNetworkModeSelection(mode);
    }

    private async void OnApplyNetworkAccessClicked(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.NetworkMode is "lan" or "public" && !await EnsureCustomAdminTokenForRemoteAsync())
            return;

        try
        {
            await ViewModel.ApplyNetworkAccessAsync();
        }
        catch (Exception)
        {
            // ViewModel already populated NetworkAccessWarning & StatusMessage.
        }
    }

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

    private async void OnWebUiCheckedChanged(object? sender, RoutedEventArgs e)
    {
        if (_syncingWebUi || sender is not ToggleSwitch toggle) return;
        var next = toggle.IsChecked == true;
        if (next == ViewModel.Main.WebUiEnabled) return;
        await ViewModel.Main.ToggleWebUiCommand.ExecuteAsync(null);
        SyncWebUiToggle();
    }

    private async void OnForceStopClicked(object? sender, RoutedEventArgs e)
    {
        if (await ModalDialog.ShowConfirmAsync(
            ModalDialog.RequireOwner(),
            I18n.Text("Force stop Core?"),
            I18n.Text("This terminates the Core process tree without waiting for normal shutdown. Use this only when graceful stop fails."),
            I18n.Text("Force Stop"),
            I18n.Text("Cancel")))
        {
            try
            {
                await ViewModel.Main.ForceStopCoreAsync();
            }
            catch (Exception exception)
            {
                ViewModel.Main.ErrorMessage = exception.Message;
            }
        }
    }

    private async void OnChangeAdminTokenClicked(object? sender, RoutedEventArgs e)
    {
        var updated = await AdminTokenDialog.ShowAsync(ModalDialog.RequireOwner(), ViewModel.Main);
        if (!string.IsNullOrEmpty(updated))
        {
            ViewModel.MarkCustomTokenConfigured();
            ViewModel.StatusMessage = I18n.IsChinese
                ? $"管理 Token 已更新（请妥善保存）：{updated}"
                : $"Admin token updated (save a copy): {updated}";
        }
    }

    private async void OnOpenAdvancedJsonClicked(object? sender, RoutedEventArgs e)
    {
        await AdvancedJsonDialog.ShowAsync(ModalDialog.RequireOwner(), App.GetService<SectionsViewModel>());
    }
}
