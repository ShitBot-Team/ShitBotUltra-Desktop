using System.Text;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace shitbotteam.ultra.desktop.Views.Pages;

internal static class ManagementPageFiles
{
    public static async Task SaveImageAsync(byte[] bytes)
    {
        var extension = bytes.Length > 2 && bytes[0] == 0xff && bytes[1] == 0xd8 ? ".jpg" : ".png";
        var picker = new FileSavePicker { SuggestedFileName = "template-preview", DefaultFileExtension = extension };
        picker.FileTypeChoices.Add("Image", new List<string> { extension });
        InitializeWithWindow.Initialize(picker, App.MainWindowHandle);
        var file = await picker.PickSaveFileAsync();
        if (file is not null) await File.WriteAllBytesAsync(file.Path, bytes);
    }
    public static async Task SaveTextAsync(string name, string text)
    {
        var picker = new FileSavePicker { SuggestedFileName = name, DefaultFileExtension = ".json" };
        picker.FileTypeChoices.Add("JSON", new List<string> { ".json" });
        InitializeWithWindow.Initialize(picker, App.MainWindowHandle);
        var file = await picker.PickSaveFileAsync();
        if (file is not null) await File.WriteAllTextAsync(file.Path, text, new UTF8Encoding(false));
    }
}
