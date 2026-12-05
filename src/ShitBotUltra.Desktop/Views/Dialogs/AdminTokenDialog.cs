using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;

namespace shitbotteam.ultra.desktop.Views.Dialogs;

internal static class AdminTokenDialog
{
    public static async Task<string?> ShowAsync(XamlRoot xamlRoot, MainViewModel mainViewModel)
    {
        var i18n = LocalizationService.Current;
        var tokenBox = new TextBox
        {
            Header = i18n.Text("New admin token"),
            PlaceholderText = i18n.Text("At least 8 characters, cannot be admin123")
        };
        var generateButton = new Button
        {
            Content = i18n.Text("Generate random token"),
            VerticalAlignment = VerticalAlignment.Bottom
        };
        var generated = false;
        generateButton.Click += (_, _) =>
        {
            var bytes = System.Security.Cryptography.RandomNumberGenerator.GetBytes(24);
            tokenBox.Text = Convert.ToHexStringLower(bytes);
            generated = true;
        };
        tokenBox.TextChanged += (_, _) => generated = false;

        var inputRow = new Grid
        {
            ColumnSpacing = 10,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto }
            }
        };
        Grid.SetColumn(tokenBox, 0);
        Grid.SetColumn(generateButton, 1);
        inputRow.Children.Add(tokenBox);
        inputRow.Children.Add(generateButton);

        var errorText = new TextBlock
        {
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["UltraDangerBrush"],
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed
        };

        var panel = new StackPanel { Spacing = 12, MinWidth = 440 };
        panel.Children.Add(new TextBlock
        {
            Text = i18n.Text("Updating the admin token writes the new credential to secrets/admin.token and activates it immediately for WebUI and Desktop."),
            TextWrapping = TextWrapping.Wrap
        });
        panel.Children.Add(inputRow);
        panel.Children.Add(errorText);

        var dialog = new ContentDialog
        {
            Title = i18n.Text("Change Core admin token"),
            Content = panel,
            PrimaryButtonText = i18n.Text("Save new token"),
            CloseButtonText = i18n.Text("Cancel"),
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = xamlRoot
        };

        string? resultToken = null;
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try
            {
                var next = tokenBox.Text.Trim();
                if (!generated && (next.Length < 8 || next.Length > 4096 || next.IndexOfAny(['\r', '\n', '\0']) >= 0))
                {
                    errorText.Text = i18n.Text("The admin token must contain 8-4096 UTF-8 bytes and no control separators.");
                    errorText.Visibility = Visibility.Visible;
                    args.Cancel = true;
                    return;
                }
                if (string.Equals(next, "admin123", StringComparison.Ordinal))
                {
                    errorText.Text = i18n.Text("The new admin token cannot be the default admin123.");
                    errorText.Visibility = Visibility.Visible;
                    args.Cancel = true;
                    return;
                }
                resultToken = await mainViewModel.ChangeAdminTokenAsync(next, generated);
            }
            catch (Exception ex)
            {
                errorText.Text = ex.Message;
                errorText.Visibility = Visibility.Visible;
                args.Cancel = true;
            }
            finally
            {
                deferral.Complete();
            }
        };

        return await dialog.ShowAsync() == ContentDialogResult.Primary ? resultToken : null;
    }
}
