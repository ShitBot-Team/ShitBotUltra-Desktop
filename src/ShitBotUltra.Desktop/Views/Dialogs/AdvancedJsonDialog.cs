using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;

namespace shitbotteam.ultra.desktop.Views.Dialogs;

internal static class AdvancedJsonDialog
{
    private static readonly FontFamily MonoFont = new("Cascadia Mono, Consolas, Courier New, monospace");

    public static async Task<bool> ShowAsync(Window owner, SectionsViewModel sections)
    {
        var i18n = LocalizationService.Current;
        await sections.EnsureLoadedAsync();

        var editor = new TextBox
        {
            Text = sections.SectionsText,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = MonoFont,
            FontSize = 12,
            Height = 360
        };

        var hint = new TextBlock
        {
            Text = i18n.Text("Advanced edits preserve protocol-specific fields. Apply or discard the JSON draft before returning to forms; Save also accepts a valid advanced draft."),
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12
        };
        hint.Classes.Add("ultra-muted");

        var content = new StackPanel { Spacing = 10 };
        content.Children.Add(hint);
        content.Children.Add(editor);

        var applied = false;
        await ModalDialog.ShowCustomAsync(
            owner,
            i18n.Text("Advanced section JSON"),
            content,
            i18n.Text("Apply JSON to forms"),
            i18n.Text("Discard JSON edits"),
            i18n.Text("Cancel"),
            isPrimary =>
            {
                if (!isPrimary)
                {
                    sections.DiscardAdvancedDraft();
                    applied = true;
                    return Task.FromResult<string?>(null);
                }

                sections.SectionsText = editor.Text ?? "";
                sections.ApplyAdvancedDraft();
                if (sections.HasAdvancedDraft)
                    return Task.FromResult<string?>(i18n.Text(sections.StatusMessage));

                applied = true;
                return Task.FromResult<string?>(null);
            },
            minWidth: 680,
            maxWidth: 860);

        return applied;
    }
}
