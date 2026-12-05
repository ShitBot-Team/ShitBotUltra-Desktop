using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;

namespace shitbotteam.ultra.desktop.Models;

public enum ConfigurationFieldKind { Text, Integer, Boolean, Choice, StringList, Choices, Flags }

public sealed record ConfigurationChoice(string Value, string Label);

// These descriptors only present Core's configuration fields. Core remains the
// authority for complete validation, cross-section references and persistence.
public sealed record ConfigurationField(
    string Path, string Label, ConfigurationFieldKind Kind = ConfigurationFieldKind.Text,
    string Hint = "", string DefaultValue = "", bool ReadOnly = false,
    IReadOnlyList<ConfigurationChoice>? Choices = null);

public sealed class ConfigurationRecordRow(JsonObject data, bool persisted, string key) : ObservableObject
{
    public JsonObject Data { get; } = data;
    public bool Persisted { get; } = persisted;
    public string Label => Data[key]?.ToString() is { Length: > 0 } id
        ? (Data["name"]?.ToString() is { Length: > 0 } name && name != id ? id + " · " + name : id)
        : LocalizationLabel;
    private static string LocalizationLabel => Services.LocalizationService.Current.Text("New record");
    public void RefreshLabel() => OnPropertyChanged(nameof(Label));
}

public sealed record ObservedConversationChoice(string Label, string ConnectionId, JsonObject Conversation);
