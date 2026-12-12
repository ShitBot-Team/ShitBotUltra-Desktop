using System.Text;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace shitbotteam.ultra.desktop.Services;

public static class DesktopFilePicker
{
    public static async Task<string?> PickAsync(params string[] extensions)
    {
        var topLevel = TopLevel.GetTopLevel(App.MainWindowInstance);
        if (topLevel?.StorageProvider is null) return null;
        var patterns = extensions.Select(ext => ext.StartsWith('*') ? ext : "*" + (ext.StartsWith('.') ? ext : "." + ext)).ToArray();
        var options = new FilePickerOpenOptions
        {
            AllowMultiple = false,
            FileTypeFilter = patterns.Length == 0
                ? null
                : [new FilePickerFileType(string.Join(" / ", extensions)) { Patterns = patterns }]
        };
        var files = await topLevel.StorageProvider.OpenFilePickerAsync(options);
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public static async Task SaveImageAsync(byte[] bytes)
    {
        var topLevel = TopLevel.GetTopLevel(App.MainWindowInstance);
        if (topLevel?.StorageProvider is null) return;
        var extension = bytes.Length > 2 && bytes[0] == 0xff && bytes[1] == 0xd8 ? ".jpg" : ".png";
        var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = "template-preview",
            DefaultExtension = extension.TrimStart('.'),
            FileTypeChoices = [new FilePickerFileType("Image") { Patterns = ["*" + extension] }]
        });
        if (file?.TryGetLocalPath() is { } path)
            await File.WriteAllBytesAsync(path, bytes);
    }

    public static async Task SaveTextAsync(string name, string text)
    {
        var topLevel = TopLevel.GetTopLevel(App.MainWindowInstance);
        if (topLevel?.StorageProvider is null) return;
        var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = name,
            DefaultExtension = "json",
            FileTypeChoices = [new FilePickerFileType("JSON") { Patterns = ["*.json"] }]
        });
        if (file?.TryGetLocalPath() is { } path)
            await File.WriteAllTextAsync(path, text, new UTF8Encoding(false));
    }
}
