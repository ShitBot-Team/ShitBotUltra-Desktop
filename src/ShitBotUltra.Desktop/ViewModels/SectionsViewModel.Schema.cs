using System.Globalization;
using System.Text.Json.Nodes;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;

namespace shitbotteam.ultra.desktop.ViewModels;

public partial class SectionsViewModel
{
    private static readonly string[] GameActions =
        ["chat.send", "player.kick", "command.execute", "inventory.read", "tps.read", "permission.check", "placeholder.resolve", "password.reset", "password.change"];

    public static string ReadFieldValue(JsonObject? record, ConfigurationField field) => ReadPath(record, field.Path)?.ToString() ?? field.DefaultValue;
    public static bool ReadFieldChecked(JsonObject? record, ConfigurationField field) => bool.TryParse(ReadFieldValue(record, field), out var value) && value;
    public static string[] ReadFieldList(JsonObject? record, ConfigurationField field) => ReadPath(record, field.Path) is JsonArray array
        ? array.Select(item => item?.ToString() ?? "").ToArray() : [];

    public string FieldValue(ConfigurationField field) => ReadFieldValue(CurrentRecord, field);
    public bool FieldChecked(ConfigurationField field) => ReadFieldChecked(CurrentRecord, field);
    public string[] FieldList(ConfigurationField field) => ReadFieldList(CurrentRecord, field);

    public IReadOnlyList<ConfigurationField> GetFields() =>
        GetFields(SelectedSection, CurrentRecord, SelectedRecord?.Persisted == true);

    private static void ValidateShape(JsonObject value)
    {
        foreach (var prop in value)
        {
            if (!Names.Contains(prop.Key))
                throw new InvalidDataException("Keep the supported configuration section names; Core saves only the sections you change.");
        }
        foreach (var name in Names)
        {
            if (!value.ContainsKey(name))
            {
                if (name is "server_groups" or "database" or "password_reset") continue;
                throw new InvalidDataException($"Missing required section: {name}.");
            }
            if (name is "database" or "binding" or "rendering" or "password_reset")
            {
                if (value[name] is not JsonObject) throw new InvalidDataException(name + " must be a JSON object.");
            }
            else if (value[name] is not JsonArray array || array.Any(item => item is not JsonObject))
            {
                throw new InvalidDataException(name + " must be an array of objects.");
            }
        }
    }

    private static JsonNode? ReadPath(JsonObject? record, string path)
    {
        JsonNode? node = record;
        foreach (var part in path.Split('.'))
        {
            node = node switch
            {
                JsonObject obj => obj[part],
                JsonArray array when int.TryParse(part, out var index) && index >= 0 && index < array.Count => array[index],
                _ => null
            };
            if (node is null) break;
        }
        return node;
    }

    private static void WritePath(JsonObject record, string path, JsonNode? value)
    {
        // Editing either shard component preserves the protocol's two-value pair.
        if (path.StartsWith("options.shard.", StringComparison.Ordinal))
        {
            if (record["options"] is not JsonObject) record["options"] = new JsonObject();
            if (record["options"]!["shard"] is null) record["options"]!["shard"] = new JsonArray(0, 1);
        }
        var parts = path.Split('.');
        JsonNode node = record;
        for (var i = 0; i < parts.Length - 1; i++)
        {
            var part = parts[i];
            if (node is JsonObject obj)
            {
                obj[part] ??= int.TryParse(parts[i + 1], out _) ? new JsonArray() : new JsonObject();
                node = obj[part]!;
            }
            else if (node is JsonArray array && int.TryParse(part, out var index))
            {
                while (array.Count <= index) array.Add(null);
                array[index] ??= int.TryParse(parts[i + 1], out _) ? new JsonArray() : new JsonObject();
                node = array[index]!;
            }
            else throw new InvalidDataException("The selected field has an incompatible JSON shape. Repair it in the advanced editor.");
        }
        if (node is JsonObject final) final[parts[^1]] = value;
        else if (node is JsonArray array && int.TryParse(parts[^1], out var index))
        {
            while (array.Count <= index) array.Add(null);
            array[index] = value;
        }
        else throw new InvalidDataException("The selected field has an incompatible JSON shape.");
    }

    private string NextId(string section, string prefix)
    {
        var key = section == "commands" ? "name" : "id";
        var existing = Items(section).Select(item => item[key]?.ToString() ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (var index = 1; index < 10000; index++)
        {
            var candidate = $"{prefix}-{index}";
            if (!existing.Contains(candidate)) return candidate;
        }
        return prefix;
    }

    private JsonObject CreateRecord(string section)
    {
        var firstNode = Items("nodes").FirstOrDefault();
        var firstConnection = Items("connections").FirstOrDefault();
        return section switch
        {
            "server_groups" => new JsonObject
            {
                ["id"] = NextId("server_groups", "group"),
                ["name"] = "",
                ["identity_mode"] = "offline",
                ["whitelist_enabled"] = true,
                ["binding"] = new JsonObject
                {
                    ["enabled"] = true,
                    ["code_ttl_seconds"] = 300,
                    ["max_attempts"] = 5,
                    ["attempt_window_seconds"] = 600,
                    ["max_players_per_identity"] = 3,
                    ["kick_on_unbind"] = true
                },
                ["notes"] = ""
            },
            "nodes" => new JsonObject
            {
                ["id"] = NextId("nodes", "node"),
                ["network_id"] = firstNode?["network_id"]?.ToString() ?? "main",
                ["server_id"] = "survival",
                ["token"] = "",
                ["identity_mode"] = firstNode?["identity_mode"]?.ToString() ?? "online",
                ["session_authority"] = !Items("nodes").Any(item => item["network_id"]?.ToString() == (firstNode?["network_id"]?.ToString() ?? "main") && item["session_authority"]?.ToString() == "true"),
                ["login_gate"] = true,
                ["actions"] = new JsonArray("chat.send", "inventory.read", "tps.read")
            },
            "connections" => new JsonObject
            {
                ["id"] = NextId("connections", "bot"),
                ["type"] = "onebot.v11",
                ["enabled"] = false,
                ["endpoint"] = "ws://127.0.0.1:3001",
                ["account_id"] = "",
                ["token"] = "",
                ["allow_insecure_remote"] = false,
                ["options"] = new JsonObject()
            },
            "routes" => NewRoute(firstConnection, firstNode),
            "commands" => new JsonObject
            {
                ["name"] = NextId("commands", "cmd"),
                ["node_id"] = firstNode?["id"]?.ToString() ?? "",
                ["template"] = "",
                ["arguments"] = new JsonArray(),
                ["roles"] = new JsonArray("moderator"),
                ["require_binding"] = true,
                ["cooldown_seconds"] = 10
            },
            "tasks" => new JsonObject
            {
                ["id"] = NextId("tasks", "task"),
                ["name"] = LocalizationService.Current.Text("New task"),
                ["enabled"] = false,
                ["schedule"] = new JsonObject { ["kind"] = "interval", ["every_seconds"] = 300 },
                ["action"] = new JsonObject { ["kind"] = "bot.message", ["route_id"] = Items("routes").FirstOrDefault()?["id"]?.ToString() ?? "", ["text"] = "" }
            },
            _ => throw new InvalidOperationException("This section does not contain a record collection.")
        };
    }

    private static JsonObject NewConversation(JsonObject? connection)
    {
        var type = connection?["type"]?.ToString();
        return type switch
        {
            "qq.official" => new JsonObject { ["platform"] = "qq.official", ["scope"] = connection?["account_id"]?.ToString() ?? "", ["kind"] = "group", ["id"] = "" },
            "discord" => new JsonObject { ["platform"] = "discord", ["scope"] = connection?["account_id"]?.ToString() ?? "", ["kind"] = "channel", ["id"] = "" },
            _ => new JsonObject { ["platform"] = "qq.numeric", ["scope"] = "global", ["kind"] = "group", ["id"] = "" }
        };
    }

    private JsonObject NewRoute(JsonObject? connection, JsonObject? node)
    {
        var official = connection?["type"]?.ToString() == "qq.official";
        return new JsonObject
        {
            ["id"] = NextId("routes", "route"),
            ["connection_id"] = connection?["id"]?.ToString() ?? "",
            ["conversation"] = NewConversation(connection),
            ["node_ids"] = node is null ? new JsonArray() : new JsonArray(node["id"]?.ToString()),
            ["to_game"] = true,
            ["to_bot"] = !official,
            ["commands"] = true,
            ["notifications"] = !official,
            ["unbind_on_leave"] = false,
            ["bot_prefix"] = "",
            ["game_prefix"] = ""
        };
    }

    public bool WriteFieldValue(string section, JsonObject record, ConfigurationField field, object value)
    {
        if (field.ReadOnly) return false;
        switch (value)
        {
            case bool boolean when boolean == ReadFieldChecked(record, field):
                return false;
            case string[] list when list.SequenceEqual(ReadFieldList(record, field), StringComparer.Ordinal):
                return false;
            case string text when DisplayFormatters.NormalizeLineEndings(text) == DisplayFormatters.NormalizeLineEndings(ReadFieldValue(record, field)):
                return false;
        }
        if (field.Kind == ConfigurationFieldKind.Flags && value is string flags
            && (!uint.TryParse(flags, NumberStyles.None, CultureInfo.InvariantCulture, out var mask) || mask == 0))
            throw new InvalidDataException("Select at least one event type; an explicit bitmask must be an unsigned 32-bit integer.");
        if (field.Kind == ConfigurationFieldKind.Integer && value is string rawInt)
        {
            var trimmedInt = rawInt.Trim();
            if (!string.IsNullOrEmpty(trimmedInt)
                && !long.TryParse(trimmedInt, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
            {
                throw new InvalidDataException("Enter a valid whole number for integer fields.");
            }
        }
        JsonNode? node = value switch
        {
            bool boolean => JsonValue.Create(boolean),
            string[] list => new JsonArray(list.Select(item => (JsonNode?)JsonValue.Create(item)).ToArray()),
            string text when field.Kind == ConfigurationFieldKind.Integer =>
                string.IsNullOrWhiteSpace(text)
                    ? (long.TryParse(field.DefaultValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var defaultInt)
                        ? JsonValue.Create(defaultInt)
                        : null)
                    : JsonValue.Create(long.Parse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture)),
            string text when field.Kind == ConfigurationFieldKind.Flags && long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) => JsonValue.Create(number),
            string text => JsonValue.Create(text),
            _ => throw new InvalidOperationException("Unsupported form value.")
        };
        WritePath(record, field.Path, node);
        if (section == "connections" && field.Path == "type")
        {
            var connType = value as string;
            record["endpoint"] = connType is "qq.official" or "discord" ? "" : "ws://127.0.0.1:3001";
            record["options"] = connType == "qq.official"
                ? new JsonObject { ["sandbox"] = false, ["intents"] = 33554432, ["shard"] = new JsonArray(0, 1) }
                : connType == "discord"
                    ? new JsonObject { ["intents"] = 37377, ["shard"] = new JsonArray(0, 1) }
                    : new JsonObject();
            record["account_id"] = "";
        }
        if (section == "routes" && field.Path == "connection_id")
        {
            var connection = Items("connections").FirstOrDefault(item => item["id"]?.ToString() == value as string);
            record["conversation"] = NewConversation(connection);
            if (connection?["type"]?.ToString() == "qq.official")
            {
                record["unbind_on_leave"] = false;
                record["to_bot"] = false;
                record["notifications"] = false;
            }
            else if (connection?["type"]?.ToString() == "discord")
            {
                record["unbind_on_leave"] = false;
            }
        }
        if (section == "routes" && field.Path == "conversation.platform")
        {
            var conversation = record["conversation"]!.AsObject();
            conversation["kind"] = value as string == "qq.channel" ? "channel" : "group";
            conversation["id"] = "";
        }
        if (section == "routes" && field.Path == "conversation.kind")
            record["conversation"]!["id"] = "";
        if (section == "tasks" && field.Path == "schedule.kind")
        {
            var schedule = record["schedule"]!.AsObject();
            if (value as string == "daily")
            {
                schedule.Remove("every_seconds");
                schedule["at"] = "07:00";
                schedule["timezone"] = "Asia/Shanghai";
            }
            else
            {
                schedule.Remove("at");
                schedule.Remove("timezone");
                schedule["every_seconds"] = 300;
            }
        }
        if (section == "tasks" && field.Path == "action.kind")
        {
            var action = record["action"]!.AsObject();
            action.Remove("node_id");
            action.Remove("route_id");
            if (value as string == "bot.message")
                action["route_id"] = Items("routes").FirstOrDefault()?["id"]?.ToString() ?? "";
            else
                action["node_id"] = Items("nodes").FirstOrDefault(item => item["actions"] is JsonArray actions && actions.Any(a => a?.ToString() == value as string))?["id"]?.ToString() ?? "";
        }
        return field.Path is "type" or "connection_id" or "conversation.platform" or "conversation.kind" or "node_ids" or "schedule.kind" or "action.kind";
    }

    public IReadOnlyList<ConfigurationField> GetFields(string section, JsonObject? record, bool persisted)
    {
        if (record is null) return [];
        var id = new ConfigurationField(section == "commands" ? "name" : "id", "Record ID", ReadOnly: persisted,
            Hint: "Saved IDs stay stable. Use the advanced editor to rename related references together.");
        switch (section)
        {
            case "server_groups":
                return [id, T("name", "Display name", placeholder: "Survival Group"),
                    new("identity_mode", "Player identity mode", ConfigurationFieldKind.Choice, Choices: [
                        new("online", "Online verification"), new("forwarded", "Proxy forwarded"), new("offline", "Offline mode")]),
                    B("whitelist_enabled", "Enable whitelist for this group"),
                    B("binding.enabled", "Enable bindings"),
                    B("binding.kick_on_unbind", "Kick player on unbind"),
                    I("binding.code_ttl_seconds", "Code lifetime (seconds)", "300"),
                    I("binding.max_attempts", "Maximum attempts", "5"),
                    I("binding.attempt_window_seconds", "Attempt window (seconds)", "600"),
                    I("binding.max_players_per_identity", "Maximum players per identity", "3"),
                    T("notes", "Group notes")];
            case "nodes":
                return [id, T("network_id", "Game network ID", placeholder: "main"), T("server_id", "Server ID", placeholder: "survival"),
                    T("token", "Node credential reference", "Use file:NAME or env:NAME; create the credential below.", "file:node-survival.token"),
                    new("identity_mode", "Player identity mode", ConfigurationFieldKind.Choice, Choices: [
                        new("online", "Online verification"), new("forwarded", "Proxy forwarded"), new("offline", "Offline mode")]),
                    B("session_authority", "Own online player sessions", "Exactly one node in each identity network must own sessions."),
                    B("login_gate", "Check bindings at login"),
                    new("actions", "Allowed game actions", ConfigurationFieldKind.Choices, Choices: GameActions.Select(a => new ConfigurationChoice(a, DisplayFormatters.ActionLabel(a))).ToArray())];
            case "connections":
                var connType = record["type"]?.ToString() ?? "onebot.v11";
                var official = connType == "qq.official";
                var discord = connType == "discord";
                var remoteAPI = official || discord;
                var fields = new List<ConfigurationField>
                {
                    id, new("type", "Adapter protocol", ConfigurationFieldKind.Choice, ReadOnly: persisted, Choices: [
                        new("onebot.v11", "OneBot v11"), new("qq.official", "QQ Official Bot"), new("discord", "Discord Bot")]),
                    B("enabled", "Enable this connection"),
                    new("account_id", official ? "Official application AppID" : discord ? "Discord application / bot ID" : "Bot account ID",
                        ReadOnly: persisted && remoteAPI, Placeholder: official ? "AppID" : discord ? "Application ID" : "123456789"),
                    T("token", official ? "AppSecret credential reference" : discord ? "Bot Token credential reference" : "Access Token credential reference",
                        "Use file:NAME or env:NAME; never put a secret into options.", discord ? "file:discord.token" : "file:bot.token"),
                    T("endpoint", remoteAPI ? "API origin (optional)" : "Forward WebSocket URL",
                        official ? "Leave empty to select the official production or sandbox API."
                            : discord ? "Leave empty to use https://discord.com."
                            : "Use ws for loopback or wss for remote connections.",
                        official ? "https://api.bot.qq.com" : discord ? "https://discord.com" : "ws://127.0.0.1:3001")
                };
                if (official)
                    fields.AddRange([
                        B("options.sandbox", "Use official sandbox"),
                        new("options.intents", "Event subscriptions", ConfigurationFieldKind.Flags,
                            "Select only the event permissions granted to this application. Additional authorized bits can be entered in the advanced bitmask.", "33554432",
                            Choices: [new("33554432", "QQ groups and C2C messages"), new("1073741824", "Channel mentions"), new("4096", "Channel private messages")]),
                        I("options.shard.0", "Shard index", "0"), I("options.shard.1", "Shard count", "1")
                    ]);
                else if (discord)
                    fields.AddRange([
                        new("options.intents", "Gateway intents", ConfigurationFieldKind.Flags,
                            "Select the required Discord Gateway intents. Ensure Message Content Intent is enabled in the Discord Developer Portal.", "37377",
                            Choices: [new("1", "Guilds"), new("512", "Guild messages"), new("4096", "Direct messages"), new("32768", "Message content")]),
                        I("options.shard.0", "Shard index", "0"), I("options.shard.1", "Shard count", "1")
                    ]);
                else fields.Add(B("allow_insecure_remote", "Allow a remote unencrypted connection"));
                return fields;
            case "routes":
                var connection = Items("connections").FirstOrDefault(item => item["id"]?.ToString() == record["connection_id"]?.ToString());
                var officialRoute = connection?["type"]?.ToString() == "qq.official";
                var discordRoute = connection?["type"]?.ToString() == "discord";
                var onebotRoute = connection?["type"]?.ToString() == "onebot.v11";
                var platform = record["conversation"]?["platform"]?.ToString() ?? "";
                var selectedNodes = record["node_ids"] is JsonArray selected ? selected.Select(item => item?.ToString()).ToArray() : [];
                var routeNetwork = Items("nodes").FirstOrDefault(item => selectedNodes.Contains(item["id"]?.ToString()))?["network_id"]?.ToString();
                var routeNodes = Items("nodes").Where(item => routeNetwork is null || item["network_id"]?.ToString() == routeNetwork)
                    .Select(item => new ConfigurationChoice(item["id"]?.ToString() ?? "", $"{item["server_id"]} ({item["network_id"]}) · {item["id"]}")).ToArray();
                var connectionChoices = Items("connections").Select(item => new ConfigurationChoice(
                    item["id"]?.ToString() ?? "",
                    $"{item["id"]} · {DisplayFormatters.ProtocolLabel(item["type"]?.ToString())}")).ToArray();
                var kindKeys = platform == "qq.channel" ? new[] { "channel", "private" }
                    : officialRoute || onebotRoute ? new[] { "group", "private" }
                    : discordRoute ? new[] { "channel", "thread", "private" }
                    : new[] { "group", "private", "channel", "thread" };
                return [id, new("connection_id", "Bot connection", ConfigurationFieldKind.Choice, Choices: connectionChoices),
                    officialRoute ? C("conversation.platform", "Identity platform", ["qq.official", "qq.channel"])
                        : new("conversation.platform", "Identity platform", ReadOnly: onebotRoute || discordRoute),
                    new("conversation.scope", "Application / identity scope", ReadOnly: officialRoute || onebotRoute || discordRoute,
                        Hint: "Official scope is AppID. Discord uses Bot/App ID. OneBot uses global. These identities are not interchangeable."),
                    new("conversation.kind", "Conversation type", ConfigurationFieldKind.Choice, Choices: kindKeys.Select(k => new ConfigurationChoice(k, DisplayFormatters.ConversationKindLabel(k))).ToArray()),
                    T("conversation.id", "Conversation ID", "Use the complete discovered address. An official group OpenID is not a numeric QQ group number."),
                    new("node_ids", "Target nodes", ConfigurationFieldKind.Choices, "Choose nodes in one identity network. Clear the selection to switch networks.", Choices: routeNodes),
                    B("to_game", "Forward bot messages to game"), B("to_bot", "Forward game messages to bot"),
                    B("commands", "Allow conversation commands"), B("notifications", "Send game notifications"),
                    new("unbind_on_leave", "Unbind on member departure", ConfigurationFieldKind.Boolean,
                        discordRoute ? "Discord routes do not support channel-scoped member departure signals." : "Official QQ has no supported per-conversation member departure signal.",
                        ReadOnly: (officialRoute || discordRoute) && record["unbind_on_leave"]?.ToString() != "true"),
                    T("bot_prefix", "Bot to game prefix", placeholder: "[QQ] "), T("game_prefix", "Game to bot prefix", placeholder: "[MC] "),
                    T("command_prefix", "Command prefix (multi-group routing)", "Optional prefix so one chat can connect multiple server groups cleanly.", placeholder: "s1 ")];
            case "commands":
                return [id, T("group_id", "Server group ID (optional)", "Optional target group override; defaults to the node network_id."),
                    new("node_id", "Target node", ConfigurationFieldKind.Choice, Choices: Items("nodes")
                    .Where(item => item["actions"] is JsonArray actions && actions.Any(a => a?.ToString() == "command.execute"))
                    .Select(item => new ConfigurationChoice(item["id"]?.ToString() ?? "", $"{item["server_id"]} ({item["network_id"]}) · {item["id"]}")).ToArray()),
                    new("route_ids", "Allowed route IDs (optional)", ConfigurationFieldKind.Choices, "Leave empty to allow on any command-enabled route reaching this node.",
                        Choices: Items("routes").Select(r => new ConfigurationChoice(r["id"]?.ToString() ?? "", $"{r["id"]} ({r["connection_id"]})")).ToArray()),
                    T("template", "Game command template", "Use {0}, {1} for validated arguments and {player} only when binding is required. Do not add a leading slash.", "say {player}: {0}"),
                    new("arguments", "Argument patterns (one per line)", ConfigurationFieldKind.StringList, "Core validates each argument using Go regular expressions."),
                    new("roles", "Allowed roles", ConfigurationFieldKind.Choices, "Built-in adapters normalize administrators to moderator. No selected role means all users.",
                        Choices: [new("owner", "Group owner"), new("moderator", "Administrator"), new("member", "Member")]),
                    B("require_binding", "Require exactly one bound player"), I("cooldown_seconds", "Cooldown (seconds)", "10")];
            case "database":
                return [new("driver", "Database driver", ConfigurationFieldKind.Choice, "Switch engines and restart Core to apply.", Choices: [
                        new("sqlite", "SQLite (built-in)"), new("mysql", "MySQL"), new("postgres", "PostgreSQL")]),
                    T("dsn", "Database DSN / file: reference", "Required for MySQL/PostgreSQL (e.g. file:database.dsn or env:SBU_DB_DSN). Leave empty for default SQLite.", "file:database.dsn"),
                    I("max_open_conns", "Max open connections", "16"),
                    I("max_idle_conns", "Max idle connections", "4")];
            case "tasks":
                var daily = record["schedule"]?["kind"]?.ToString() == "daily";
                var botMessage = record["action"]?["kind"]?.ToString() == "bot.message";
                var taskFields = new List<ConfigurationField> { id, T("name", "Task name"), B("enabled", "Enable this task"),
                    new("schedule.kind", "Schedule", ConfigurationFieldKind.Choice, Choices: [new("interval", "Fixed interval"), new("daily", "Daily time")]) };
                if (daily) taskFields.AddRange([T("schedule.at", "Daily time (HH:MM)", placeholder: "20:00"), T("schedule.timezone", "IANA timezone", "For example Asia/Shanghai or Etc/UTC; do not use Local.", "Asia/Shanghai")]);
                else taskFields.Add(I("schedule.every_seconds", "Interval (seconds)", "300", "60 to 604800 seconds. Missed occurrences are not replayed."));
                taskFields.Add(new("action.kind", "Task action", ConfigurationFieldKind.Choice,
                    Choices: new[] { "bot.message", "chat.send", "command.execute" }.Select(a => new ConfigurationChoice(a, DisplayFormatters.ActionLabel(a))).ToArray()));
                taskFields.Add(botMessage
                    ? new("action.route_id", "Target message route", ConfigurationFieldKind.Choice,
                        Choices: Items("routes").Select(r => new ConfigurationChoice(r["id"]?.ToString() ?? "", $"{r["id"]} · {r["connection_id"]}")).ToArray())
                    : new("action.node_id", "Target game node", ConfigurationFieldKind.Choice, Choices: Items("nodes")
                        .Where(item => item["actions"] is JsonArray actions && actions.Any(action => action?.ToString() == record["action"]?["kind"]?.ToString()))
                        .Select(item => new ConfigurationChoice(item["id"]?.ToString() ?? "", $"{item["server_id"]} ({item["network_id"]}) · {item["id"]}")).ToArray()));
                taskFields.Add(T("action.text", "Message / game command", "Bot tasks are active sends and need platform permission. Game commands have no leading slash."));
                return taskFields;
            case "binding":
                return [B("enabled", "Enable bindings"), B("kick_on_unbind", "Kick player on unbind"),
                    I("code_ttl_seconds", "Code lifetime (seconds)", "300"), I("max_attempts", "Maximum attempts", "5"),
                    I("attempt_window_seconds", "Attempt window (seconds)", "600"), I("max_players_per_identity", "Maximum players per identity", "3")];
            case "rendering":
                return [T("browser_path", "Chromium executable path"), T("browser_version", "Exact browser product version", "Configure both browser path and exact CDP product version, or probe / download ChromeHeadlessShell on the Templates page."),
                    I("concurrency", "Concurrent renders", "2"), I("queue_size", "Render queue size", "8"), I("timeout_seconds", "Render timeout (seconds)", "30"),
                    T("online_template", "Online players template"), T("profile_template", "Player profile template"),
                    T("inventory_template", "Inventory template"), T("performance_template", "Performance template")];
            case "password_reset":
                return [
                    B("enabled", "Enable player password reset"),
                    I("cooldown_seconds", "Cooldown (seconds)", "60"),
                    I("temporary_password_length", "Temporary password length (8-32)", "12"),
                    B("allow_custom_password", "Allow players to specify custom password", defaultValue: "true"),
                    B("require_force_change", "Require password change on next login", defaultValue: "true"),
                    new("delivery_mode", "Delivery mode", ConfigurationFieldKind.Choice, DefaultValue: "auto", Choices: [
                        new("auto", "Auto (Private message / Email)"),
                        new("private_message", "Bot private message"),
                        new("email", "Recovery email (SMTP)"),
                        new("both", "Both private message & email"),
                        new("reply", "Chat reply (not recommended)"),
                        new("admin", "Admin console only")]),
                    new("execution_mode", "Execution mode", ConfigurationFieldKind.Choice, DefaultValue: "bridge", Choices: [
                        new("bridge", "Plugin bridge (sub-server AuthMe API)"),
                        new("auto", "Auto (Bridge preferred, command fallback)"),
                        new("command", "Console command template (legacy)")]),
                    T("command_template", "Command template", "Used in command mode. Must contain {player} and {password} without leading slash.", "authme password {player} {password}"),
                    T("target_node_id", "Target node ID (optional)", "Leave empty to auto-select the player's online sub-server node (skipping proxies).", ""),
                    B("smtp.enabled", "Enable SMTP email delivery"),
                    T("smtp.host", "SMTP server host", placeholder: "smtp.qq.com"),
                    I("smtp.port", "SMTP port", "465"),
                    new("smtp.security", "SMTP security", ConfigurationFieldKind.Choice, DefaultValue: "ssl", Choices: [
                        new("ssl", "SSL / TLS (465)"),
                        new("starttls", "STARTTLS (587)"),
                        new("none", "Plaintext (None)")]),
                    T("smtp.username", "SMTP username", placeholder: "123456789@qq.com"),
                    T("smtp.password", "SMTP password reference", "Use file:NAME or env:NAME (8+ chars for *.smtp / smtp.* secrets).", "file:password_reset.smtp"),
                    T("smtp.from_address", "From email address", placeholder: "123456789@qq.com"),
                    T("smtp.from_name", "From display name", placeholder: "ShitBotUltra"),
                    T("smtp.recipient_domain", "Default recipient domain", "Fallback domain for numeric QQ IDs (e.g. qq.com).", "qq.com"),
                    T("smtp.subject_template", "Email subject template (optional)", "Supports {player} placeholder. Leave empty for default.", "[ShitBotUltra] Password Reset"),
                    T("smtp.body_template", "Email body template (optional)", "Supports {player}, {password}, {expire_hint_line} placeholders. Leave empty for default."),
                    B("smtp.allow_insecure_remote", "Allow insecure remote SMTP")
                ];
            default:
                return [];
        }
    }

    private static ConfigurationChoice[] NamedChoices(string[] values) => values.Select(value => new ConfigurationChoice(value, value)).ToArray();
    private static ConfigurationField T(string path, string label, string hint = "", string placeholder = "") => new(path, label, Hint: hint, Placeholder: placeholder);
    private static ConfigurationField I(string path, string label, string defaultValue, string hint = "") => new(path, label, ConfigurationFieldKind.Integer, hint, defaultValue);
    private static ConfigurationField B(string path, string label, string hint = "", string defaultValue = "false") => new(path, label, ConfigurationFieldKind.Boolean, hint, defaultValue);
    private static ConfigurationField C(string path, string label, string[] choices, bool readOnly = false) => new(path, label, ConfigurationFieldKind.Choice, ReadOnly: readOnly, Choices: NamedChoices(choices));
}
