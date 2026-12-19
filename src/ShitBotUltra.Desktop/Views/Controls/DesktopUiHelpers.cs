using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace shitbotteam.ultra.desktop.Views.Controls;

internal static class DesktopUiHelpers
{
    public static Border CreateBadgePill(string text, string backgroundKey, string foregroundKey, bool bold = false, Thickness? margin = null)
    {
        var block = new TextBlock
        {
            Text = text,
            FontSize = 11,
            FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal
        };
        block.Bind(TextBlock.ForegroundProperty, block.GetResourceObservable(foregroundKey));
        var pill = new Border
        {
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(10, 4),
            Margin = margin ?? new Thickness(0, 0, 8, 4),
            VerticalAlignment = VerticalAlignment.Center,
            Child = block
        };
        pill.Bind(Border.BackgroundProperty, pill.GetResourceObservable(backgroundKey));
        return pill;
    }

    public static bool IsInteractiveDescendant(Visual source, Visual root)
    {
        Visual? current = source;
        while (current is not null && !ReferenceEquals(current, root))
        {
            if (current is Button or ToggleSwitch or TextBox or SelectableTextBlock or CheckBox or ComboBox)
                return true;
            current = current.GetVisualParent();
        }
        return false;
    }

    public static bool IsListBoxItemDoubleTap(TappedEventArgs e) =>
        e.Source is Visual visual && visual.FindAncestorOfType<ListBoxItem>(includeSelf: true) is not null;
}
