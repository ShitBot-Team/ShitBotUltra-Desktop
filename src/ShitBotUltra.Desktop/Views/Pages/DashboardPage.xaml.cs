using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using shitbotteam.ultra.desktop.ViewModels;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class DashboardPage : Page
{
    public shitbotteam.ultra.desktop.Services.LocalizationService I18n => shitbotteam.ultra.desktop.Services.LocalizationService.Current;
    public MainViewModel ViewModel { get; }
    public event Action<string>? NavigationRequested;
    public bool HasText(string? value) => !string.IsNullOrWhiteSpace(value);

    private void OnNavigateClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string id }) NavigationRequested?.Invoke(id);
    }

    public DashboardPage(MainViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
    }

    private async void OnWebUiToggled(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleSwitch toggle && toggle.IsOn != ViewModel.WebUiEnabled)
        {
            toggle.IsOn = ViewModel.WebUiEnabled;
            await ViewModel.ToggleWebUiCommand.ExecuteAsync(null);
            toggle.IsOn = ViewModel.WebUiEnabled;
        }
    }

    private async void OnForceStopClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new ContentDialog
        {
            Title = I18n.Text("Force stop Core?"),
            Content = I18n.Text("This terminates the Core process tree without waiting for normal shutdown. Use this only when graceful stop fails."),
            PrimaryButtonText = I18n.Text("Force Stop"),
            CloseButtonText = I18n.Text("Cancel"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            try
            {
                await ViewModel.ForceStopCoreAsync();
            }
            catch (Exception exception)
            {
                ViewModel.ErrorMessage = exception.Message;
            }
        }
    }
}
