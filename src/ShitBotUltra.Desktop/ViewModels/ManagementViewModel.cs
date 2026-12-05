using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;

namespace shitbotteam.ultra.desktop.ViewModels;

public abstract partial class ManagementViewModel : ObservableObject
{
    protected readonly CoreApiClient Api;
    protected long Session = -1;
    protected static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true };
    [ObservableProperty] private string statusMessage = "Connect to Core to load this page.";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanEdit))] private bool isBusy;
    public bool CanEdit => !IsBusy;
    public bool IsConnected => Api.IsAuthenticated;
    protected ManagementViewModel(CoreApiClient api) => Api = api;
    protected async Task RunAsync(Func<Task> action)
    {
        if (IsBusy) return;
        IsBusy = true;
        try { await action(); }
        catch (Exception ex) { StatusMessage = ex.Message + " Refresh the Core state before retrying a change."; }
        finally { IsBusy = false; }
    }
    protected void RequireCurrent()
    {
        if (Session != Api.ConnectionVersion || !Api.IsAuthenticated)
            throw new InvalidOperationException("Load this page for the current Core connection first.");
    }
    protected async Task<ManagementNetwork[]> ReadNetworksAsync(long session)
    {
        var result = await Api.ManagementRequestAsync(HttpMethod.Get, "api/v1/networks", session)
            ?? throw new InvalidDataException("Core returned no networks.");
        return result.GetProperty("items").EnumerateArray().Select(item => new ManagementNetwork(
            StringValue(item, "id"), StringValue(item, "identity_mode"),
            item.GetProperty("nodes").EnumerateArray().Select(node => new ManagementNode(StringValue(node, "id"), StringValue(node, "server_id"))).ToArray(),
            item.GetProperty("routes").EnumerateArray().Select(value => value.GetString() ?? "").ToArray())).ToArray();
    }
    protected static string StringValue(JsonElement value, string key) => value.TryGetProperty(key, out var field) && field.ValueKind == JsonValueKind.String ? field.GetString() ?? "" : "";
    protected static string Query(string value) => Uri.EscapeDataString(value);
    protected static string Json(JsonElement value) => JsonSerializer.Serialize(value, Pretty);
    protected static object ParseObject(string text)
    {
        using var document = JsonDocument.Parse(text);
        if (document.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Parameters must be a JSON object.");
        return document.RootElement.Clone();
    }
}
