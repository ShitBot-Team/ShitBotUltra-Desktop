using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;
using shitbotteam.ultra.desktop.Services;

namespace shitbotteam.ultra.desktop.Models;

public enum ConfigurationFieldKind { Text, Integer, Boolean, Choice, StringList, Choices, Flags }

public sealed record ConfigurationChoice(string Value, string Label);

// These descriptors only present Core's configuration fields. Core remains the
// authority for complete validation, cross-section references and persistence.
public sealed record ConfigurationField(
    string Path, string Label, ConfigurationFieldKind Kind = ConfigurationFieldKind.Text,
    string Hint = "", string DefaultValue = "", bool ReadOnly = false,
    IReadOnlyList<ConfigurationChoice>? Choices = null, string Placeholder = "");

public sealed class ConfigurationRecordRow(JsonObject data, bool persisted, string key, string section = "") : ObservableObject
{
    public JsonObject Data { get; } = data;
    public bool Persisted { get; } = persisted;
    public string Title
    {
        get
        {
            var id = Data[key]?.ToString();
            if (section == "tasks")
            {
                var name = Data["name"]?.ToString();
                if (!string.IsNullOrWhiteSpace(name)) return name;
            }
            if (section == "commands" && !string.IsNullOrWhiteSpace(id)) return "/" + id;
            return !string.IsNullOrWhiteSpace(id) ? id : LocalizationService.Current.Text("New record");
        }
    }
    public string Subtitle
    {
        get
        {
            switch (section)
            {
                case "server_groups":
                    var grpName = Data["name"]?.ToString() ?? "";
                    var grpMode = DisplayFormatters.IdentityModeLabel(Data["identity_mode"]?.ToString());
                    return string.Join(" · ", new[] { grpName, grpMode }.Where(s => !string.IsNullOrEmpty(s)));
                case "nodes":
                    var network = Data["network_id"]?.ToString() ?? "";
                    var server = Data["server_id"]?.ToString() ?? "";
                    var mode = DisplayFormatters.IdentityModeLabel(Data["identity_mode"]?.ToString());
                    return string.Join(" · ", new[] { string.IsNullOrEmpty(network) ? "" : $"{network}/{server}", mode }.Where(s => !string.IsNullOrEmpty(s)));
                case "connections":
                    var proto = DisplayFormatters.ProtocolLabel(Data["type"]?.ToString());
                    var account = Data["account_id"]?.ToString() ?? "";
                    return string.IsNullOrEmpty(account) ? proto : $"{proto} · {account}";
                case "routes":
                    var conn = Data["connection_id"]?.ToString() ?? "";
                    var kind = DisplayFormatters.ConversationKindLabel(Data["conversation"]?["kind"]?.ToString());
                    var convId = Data["conversation"]?["id"]?.ToString() ?? "";
                    var pfx = Data["command_prefix"]?.ToString() ?? "";
                    return string.Join(" · ", new[] { conn, kind, convId, string.IsNullOrEmpty(pfx) ? "" : $"[{pfx}]" }.Where(s => !string.IsNullOrEmpty(s)));
                case "commands":
                    return string.Join(" · ", new[] { Data["node_id"]?.ToString() ?? "", Data["template"]?.ToString() ?? "" }.Where(s => !string.IsNullOrEmpty(s)));
                case "tasks":
                    var action = DisplayFormatters.ActionLabel(Data["action"]?["kind"]?.ToString());
                    var schedule = Data["schedule"]?["kind"]?.ToString() == "daily"
                        ? $"{Data["schedule"]?["at"]}"
                        : (Data["schedule"]?["every_seconds"] is { } sec ? DisplayFormatters.FormatDuration(long.TryParse(sec.ToString(), out var s) ? s : 0) : "");
                    return string.Join(" · ", new[] { action, schedule }.Where(s => !string.IsNullOrEmpty(s)));
                default:
                    return "";
            }
        }
    }
    public string StateBadge
    {
        get
        {
            if (section is "connections" or "tasks")
            {
                var enabled = bool.TryParse(Data["enabled"]?.ToString(), out var flag) && flag;
                return LocalizationService.Current.Text(enabled ? "Enabled" : "Disabled");
            }
            if (section == "nodes" && bool.TryParse(Data["session_authority"]?.ToString(), out var auth) && auth)
                return LocalizationService.Current.Text("Session authority");
            if (section == "server_groups" && Data["whitelist_enabled"] is not null)
            {
                var wl = bool.TryParse(Data["whitelist_enabled"]?.ToString(), out var flag) && flag;
                return LocalizationService.Current.Text(wl ? "Whitelist ON" : "Whitelist OFF");
            }
            return string.Empty;
        }
    }
    public bool HasStateBadge => !string.IsNullOrEmpty(StateBadge);
    public string EditLabel => LocalizationService.Current.Text("Edit");
    public string Label => string.IsNullOrEmpty(Subtitle) ? Title : $"{Title} · {Subtitle}";
    public void RefreshLabel()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(StateBadge));
        OnPropertyChanged(nameof(HasStateBadge));
        OnPropertyChanged(nameof(EditLabel));
        OnPropertyChanged(nameof(Label));
    }
}

public sealed record ObservedConversationChoice(string Label, string ConnectionId, JsonObject Conversation);
