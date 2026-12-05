using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using shitbotteam.ultra.desktop.ViewModels;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class SettingsPage : Page, IDraftPage
{
    public SettingsViewModel ViewModel { get; }
    public bool HasUnsavedChanges => ViewModel.IsDirty || ViewModel.IsSaving || !string.IsNullOrEmpty(ViewModel.TokenInput);
    public bool IsAvailable(bool busy) => !busy;

    public shitbotteam.ultra.desktop.Services.LocalizationService I18n => shitbotteam.ultra.desktop.Services.LocalizationService.Current;

    public SettingsPage(SettingsViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        AdminTokenBox.Password = ViewModel.TokenInput;
    }

    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        ViewModel.TokenInput = AdminTokenBox.Password;
    }

    private async void OnConnectClicked(object sender, RoutedEventArgs e)
    {
        await ViewModel.ConnectCommand.ExecuteAsync(null);
        AdminTokenBox.Password = ViewModel.TokenInput;
    }

    private async void OnReloadDiscardClicked(object sender, RoutedEventArgs e)
    {
        if (!ViewModel.IsDirty)
        {
            await ViewModel.ReloadDiscardAsync();
            return;
        }

        var dialog = new ContentDialog
        {
            Title = I18n.Text("Discard Desktop preferences?"),
            Content = I18n.Text("The current endpoint, Core host path or language has not been saved. Reloading restores the saved preferences."),
            PrimaryButtonText = I18n.Text("Discard and reload"),
            CloseButtonText = I18n.Text("Keep changes"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            await ViewModel.ReloadDiscardAsync();
        }
    }

    private async void OnChangeAdminTokenClicked(object sender, RoutedEventArgs e)
    {
        var updated = await Views.Dialogs.AdminTokenDialog.ShowAsync(XamlRoot, ViewModel.Main);
        if (!string.IsNullOrEmpty(updated))
        {
            ViewModel.StatusMessage = I18n.IsChinese
                ? $"管理 Token 已更新（请妥善保存）：{updated}"
                : $"Admin token updated (save a copy): {updated}";
        }
    }
}
