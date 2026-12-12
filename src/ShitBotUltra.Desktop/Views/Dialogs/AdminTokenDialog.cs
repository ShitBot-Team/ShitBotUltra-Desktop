using System.Security.Cryptography;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;

namespace shitbotteam.ultra.desktop.Views.Dialogs;

internal static class AdminTokenDialog
{
    public static async Task<string?> ShowAsync(Window owner, MainViewModel mainViewModel)
    {
        var i18n = LocalizationService.Current;
        var tokenBox = new TextBox
        {
            Watermark = i18n.Text("At least 8 characters, cannot be admin123")
        };
        var generateButton = new Button
        {
            Content = i18n.Text("Generate random token"),
            VerticalAlignment = VerticalAlignment.Bottom
        };
        generateButton.Classes.Add("ultra-secondary");

        var generated = false;
        generateButton.Click += (_, _) =>
        {
            var bytes = RandomNumberGenerator.GetBytes(24);
            tokenBox.Text = Convert.ToHexString(bytes).ToLowerInvariant();
            generated = true;
        };
        tokenBox.TextChanged += (_, _) => generated = false;

        var inputRow = new Grid
        {
            ColumnSpacing = 10,
            ColumnDefinitions = new ColumnDefinitions("*,Auto")
        };
        var labeled = ModalDialog.LabeledControl(i18n.Text("New admin token"), tokenBox);
        Grid.SetColumn(labeled, 0);
        Grid.SetColumn(generateButton, 1);
        inputRow.Children.Add(labeled);
        inputRow.Children.Add(generateButton);

        var panel = new StackPanel { Spacing = 12, MinWidth = 440 };
        panel.Children.Add(new TextBlock
        {
            Text = i18n.Text("Updating the admin token writes the new credential to secrets/admin.token and activates it immediately for WebUI and Desktop."),
            TextWrapping = TextWrapping.Wrap
        });
        panel.Children.Add(inputRow);

        string? resultToken = null;
        await ModalDialog.ShowCustomAsync(
            owner,
            i18n.Text("Change Core admin token"),
            panel,
            i18n.Text("Save new token"),
            null,
            i18n.Text("Cancel"),
            async _ =>
            {
                var next = (tokenBox.Text ?? "").Trim();
                if (!generated && (next.Length < 8 || next.Length > 4096 || next.IndexOfAny(['\r', '\n', '\0']) >= 0))
                    return i18n.Text("The admin token must contain 8-4096 UTF-8 bytes and no control separators.");
                if (string.Equals(next, "admin123", StringComparison.Ordinal))
                    return i18n.Text("The new admin token cannot be the default admin123.");
                resultToken = await mainViewModel.ChangeAdminTokenAsync(next, generated);
                return null;
            });

        return resultToken;
    }
}
