using Avalonia;
using Avalonia.Markup.Xaml;

namespace shitbotteam.ultra.desktop.Services.Localization;

public sealed class TrExtension : MarkupExtension
{
    public TrExtension()
    {
    }

    public TrExtension(string key)
    {
        Key = key;
    }

    public string Key { get; set; } = "";

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        LocalizationService.Current.Observe(Key).ToBinding();
}
