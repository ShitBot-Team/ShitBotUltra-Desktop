using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using shitbotteam.ultra.desktop.Models;

namespace shitbotteam.ultra.desktop.Services;

internal static partial class DisplayFormatters
{
    [GeneratedRegex("^[0-9a-fA-F]{40}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 50)]
    private static partial Regex CommitHashRegex();

    public static string NormalizeLineEndings(string? value)
        => string.IsNullOrEmpty(value)
            ? string.Empty
            : value.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    public static string RestoreLineEndings(string? value, string lineEnding)
    {
        var normalized = NormalizeLineEndings(value);
        return lineEnding == "\n" ? normalized : normalized.Replace("\n", lineEnding, StringComparison.Ordinal);
    }

    public static string FormatVersion(string? version)
    {
        if (string.IsNullOrWhiteSpace(version)) return "-";
        var trimmed = version.Trim();
        return CommitHashRegex().IsMatch(trimmed) ? trimmed[..7] : trimmed;
    }

    public static string FormatTimestamp(string? isoText, bool includeSeconds = false)
    {
        if (string.IsNullOrWhiteSpace(isoText) || isoText.StartsWith("0001-01-01", StringComparison.Ordinal))
            return "—";
        if (!DateTimeOffset.TryParse(isoText, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed))
            return isoText;
        return FormatTimestamp(parsed, includeSeconds);
    }

    public static string FormatTimestamp(DateTimeOffset? value, bool includeSeconds = false)
    {
        if (value is null || value.Value == default || value.Value.Year <= 1) return "—";
        var local = value.Value.ToLocalTime();
        return local.ToString(includeSeconds ? "yyyy/MM/dd HH:mm:ss" : "yyyy/MM/dd HH:mm", CultureInfo.CurrentCulture);
    }

    public static string FormatDuration(long totalSeconds)
    {
        var seconds = Math.Max(0, totalSeconds);
        var zh = LocalizationService.Current.IsChinese;
        if (seconds < 60) return zh ? $"{seconds} 秒" : $"{seconds}s";
        var minutes = seconds / 60;
        if (minutes < 60) return zh ? $"{minutes} 分钟" : $"{minutes}m";
        var hours = minutes / 60;
        var remMinutes = minutes % 60;
        if (hours < 24)
        {
            return zh
                ? (remMinutes > 0 ? $"{hours} 小时 {remMinutes} 分钟" : $"{hours} 小时")
                : (remMinutes > 0 ? $"{hours}h {remMinutes}m" : $"{hours}h");
        }
        var days = hours / 24;
        var remHours = hours % 24;
        return zh
            ? (remHours > 0 ? $"{days} 天 {remHours} 小时" : $"{days} 天")
            : (remHours > 0 ? $"{days}d {remHours}h" : $"{days}d");
    }

    public static string FormatUptime(DateTimeOffset? startedAt)
    {
        if (startedAt is null || startedAt.Value == default || startedAt.Value.Year <= 1)
            return LocalizationService.Current.Text("Start time unavailable");
        var elapsed = (long)Math.Max(0, (DateTimeOffset.UtcNow - startedAt.Value).TotalSeconds);
        if (elapsed < 60) return LocalizationService.Current.Text("Core just started");
        return LocalizationService.Current.IsChinese
            ? $"已运行 {FormatDuration(elapsed)}"
            : $"Up {FormatDuration(elapsed)}";
    }

    public static string FormatByteSize(long bytes)
    {
        if (bytes < 1024) return $"{Math.Max(0, bytes)} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024d:0.#} KiB";
        if (bytes < 1024L * 1024 * 1024) return $"{bytes / 1048576d:0.##} MiB";
        return $"{bytes / 1073741824d:0.##} GiB";
    }

    public static string IdentityModeLabel(string? mode) => mode switch
    {
        "online" => LocalizationService.Current.Text("Online verification"),
        "forwarded" => LocalizationService.Current.Text("Proxy forwarded"),
        "offline" => LocalizationService.Current.Text("Offline mode"),
        _ => string.IsNullOrWhiteSpace(mode) ? "—" : mode
    };

    public static string ProtocolLabel(string? type) => type switch
    {
        "onebot.v11" => "OneBot v11",
        "qq.official" => LocalizationService.Current.Text("QQ Official Bot"),
        "discord" => LocalizationService.Current.Text("Discord Bot"),
        _ => string.IsNullOrWhiteSpace(type) ? "—" : type
    };

    public static string ConnectionStateLabel(string? state) => state switch
    {
        "connected" or "online" => LocalizationService.Current.Text("Connected"),
        "connecting" => LocalizationService.Current.Text("Connecting"),
        "reconnecting" => LocalizationService.Current.Text("Reconnecting"),
        "disconnected" or "offline" => LocalizationService.Current.Text("Offline"),
        "stopped" => LocalizationService.Current.Text("Stopped"),
        "failed" or "error" => LocalizationService.Current.Text("Error"),
        _ => string.IsNullOrWhiteSpace(state) ? LocalizationService.Current.Text("Unknown") : LocalizationService.Current.Text(state)
    };

    public static string ConversationKindLabel(string? kind) => kind switch
    {
        "group" => LocalizationService.Current.Text("Group chat"),
        "private" => LocalizationService.Current.Text("Private chat"),
        "channel" => LocalizationService.Current.Text("Channel"),
        "thread" => LocalizationService.Current.Text("Thread"),
        _ => string.IsNullOrWhiteSpace(kind) ? "—" : kind
    };

    public static string ActionLabel(string? action) => action switch
    {
        "bot.message" => LocalizationService.Current.Text("Bot conversation message"),
        "chat.send" => LocalizationService.Current.Text("Send game message"),
        "player.kick" => LocalizationService.Current.Text("Kick player"),
        "command.execute" => LocalizationService.Current.Text("Run game console command"),
        "inventory.read" => LocalizationService.Current.Text("Collect inventory snapshot"),
        "tps.read" => LocalizationService.Current.Text("Read Minecraft performance"),
        "permission.check" => LocalizationService.Current.Text("Check game permission"),
        "placeholder.resolve" => LocalizationService.Current.Text("Resolve placeholders"),
        "password.reset" => LocalizationService.Current.Text("Reset player password"),
        "password.change" => LocalizationService.Current.Text("Change player password"),
        _ => string.IsNullOrWhiteSpace(action) ? "—" : action
    };

    public static string CapabilityLabel(string? capability) => capability switch
    {
        "events" => LocalizationService.Current.Text("Subscribe events"),
        "commands" => LocalizationService.Current.Text("Register commands"),
        "timers" => LocalizationService.Current.Text("Scheduled timers"),
        "storage" => LocalizationService.Current.Text("Plugin storage"),
        "bindings.read" => LocalizationService.Current.Text("Read bindings"),
        "bindings.write" => LocalizationService.Current.Text("Edit bindings & whitelist"),
        "players.read" => LocalizationService.Current.Text("Read player records"),
        "inventory.read" => LocalizationService.Current.Text("Read inventory snapshots"),
        "messages.send" => LocalizationService.Current.Text("Send bot messages"),
        "render.request" => LocalizationService.Current.Text("Render images"),
        "render.provider" => LocalizationService.Current.Text("Provide render data"),
        "game.chat.send" or "chat.send" => LocalizationService.Current.Text("Send game message"),
        "game.player.kick" or "player.kick" => LocalizationService.Current.Text("Kick player"),
        "game.command.execute" or "command.execute" => LocalizationService.Current.Text("Run game console command"),
        "game.inventory.read" => LocalizationService.Current.Text("Collect inventory snapshot"),
        "game.tps.read" or "tps.read" => LocalizationService.Current.Text("Read Minecraft performance"),
        "game.permission.check" or "permission.check" => LocalizationService.Current.Text("Check game permission"),
        "game.placeholder.resolve" or "placeholder.resolve" => LocalizationService.Current.Text("Resolve placeholders"),
        "game.password.reset" or "password.reset" => LocalizationService.Current.Text("Reset player password"),
        "game.password.change" or "password.change" => LocalizationService.Current.Text("Change player password"),
        "send" => LocalizationService.Current.Text("Send messages"),
        "reply" => LocalizationService.Current.Text("Reply messages"),
        "image" => LocalizationService.Current.Text("Send images"),
        _ => string.IsNullOrWhiteSpace(capability) ? "" : capability
    };

    public static string FormatOwner(string? platform, string? scope, string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return LocalizationService.Current.Text("Whitelist without an account");
        return platform switch
        {
            "qq.numeric" => $"QQ · {id}",
            "qq.official" => LocalizationService.Current.IsChinese ? $"QQ 官方 · {id}" : $"QQ Official · {id}",
            "qq.channel" => LocalizationService.Current.IsChinese ? $"QQ 频道 · {id}" : $"QQ Channel · {id}",
            "discord" => $"Discord · {id}",
            _ => string.IsNullOrWhiteSpace(platform) ? id : $"{platform} · {id}"
        };
    }

    public static string TaskStatusLabel(string? status) => status switch
    {
        "queued" => LocalizationService.Current.Text("Queued"),
        "running" => LocalizationService.Current.Text("Running"),
        "succeeded" => LocalizationService.Current.Text("Succeeded"),
        "failed" => LocalizationService.Current.Text("Failed"),
        "unknown" => LocalizationService.Current.Text("Unknown result"),
        "skipped" => LocalizationService.Current.Text("Skipped"),
        "canceled" => LocalizationService.Current.Text("Canceled"),
        _ => string.IsNullOrWhiteSpace(status) ? LocalizationService.Current.Text("Unknown") : status
    };

    public static string CompatibilityLabel(string? status) => status?.ToLowerInvariant() switch
    {
        "latest" => LocalizationService.Current.IsChinese ? "最新" : "Latest",
        "compatible" => LocalizationService.Current.IsChinese ? "兼容" : "Compatible",
        "outdated" => LocalizationService.Current.IsChinese ? "可更新" : "Update available",
        "ahead" => LocalizationService.Current.IsChinese ? "较新（兼容）" : "Ahead (compatible)",
        "incompatible" => LocalizationService.Current.IsChinese ? "不适配 · 需更新" : "Incompatible · Update required",
        _ => LocalizationService.Current.IsChinese ? "未知" : "Unknown"
    };

    public static string NodeVersionSummary(NodeStatusInfo? node)
        => node is null ? string.Empty : NodeVersionSummary(node.McApiVersion, node.AdapterVersion, node.MinecraftVersion, node.ProtocolVersion);

    public static string NodeVersionSummary(string? mcApiVersion, string? adapterVersion, string? minecraftVersion, int protocolVersion)
    {
        var zh = LocalizationService.Current.IsChinese;
        var parts = new List<string>(4);
        if (!string.IsNullOrWhiteSpace(mcApiVersion))
            parts.Add($"MC API {mcApiVersion}");
        if (!string.IsNullOrWhiteSpace(adapterVersion) && !string.Equals(adapterVersion, "unknown", StringComparison.OrdinalIgnoreCase))
            parts.Add(zh ? $"插件 {adapterVersion}" : $"Plugin {adapterVersion}");
        if (!string.IsNullOrWhiteSpace(minecraftVersion) && !string.Equals(minecraftVersion, "unknown", StringComparison.OrdinalIgnoreCase))
            parts.Add($"MC {minecraftVersion}");
        if (protocolVersion > 0)
            parts.Add($"v{protocolVersion}");
        return string.Join(" · ", parts);
    }

    public static string EventTitle(string? type) => type switch
    {
        "core.started" => LocalizationService.Current.Text("Core started"),
        "node.connected" => LocalizationService.Current.Text("Game server connected"),
        "node.disconnected" => LocalizationService.Current.Text("Game server disconnected"),
        "node.incompatible" => LocalizationService.Current.Text("Game server incompatible"),
        "node.outdated" => LocalizationService.Current.Text("Game server update available"),
        "adapter.error" => LocalizationService.Current.Text("Bot connection error"),
        "config.saved" => LocalizationService.Current.Text("Configuration saved"),
        "bindings.changed" => LocalizationService.Current.Text("Bindings updated"),
        "blacklist.changed" => LocalizationService.Current.Text("Blacklist updated"),
        "players.changed" => LocalizationService.Current.Text("Player state updated"),
        "delivery.failed" => LocalizationService.Current.Text("Message delivery unconfirmed"),
        "kick.unconfirmed" => LocalizationService.Current.Text("Player kick unconfirmed"),
        "update.changed" => LocalizationService.Current.Text("Update state changed"),
        "webui.changed" => LocalizationService.Current.Text("WebUI status changed"),
        "admin_token.changed" => LocalizationService.Current.Text("Admin token updated"),
        "connections" => LocalizationService.Current.Text("Connections snapshot"),
        "template.imported" => LocalizationService.Current.Text("Template imported"),
        "template.published" => LocalizationService.Current.Text("Template published"),
        "tasks.reloaded" => LocalizationService.Current.Text("Scheduled tasks reloaded"),
        "tasks.changed" => LocalizationService.Current.Text("Scheduled tasks updated"),
        "tasks.paused" => LocalizationService.Current.Text("Task scheduler paused"),
        "plugin.state" => LocalizationService.Current.Text("Plugin state changed"),
        "render.failed" => LocalizationService.Current.Text("Image render failed"),
        "conversation.observed" => LocalizationService.Current.Text("New conversation observed"),
        "rendering.browser" or "browser.download.changed" => LocalizationService.Current.Text("Headless browser task updated"),
        "import.completed" => LocalizationService.Current.Text("Whitelist import committed"),
        "import.restored" => LocalizationService.Current.Text("Whitelist import restored"),
        "password.reset" => LocalizationService.Current.Text("Password reset executed"),
        "password.changed" => LocalizationService.Current.Text("Player password changed"),
        "reset" => LocalizationService.Current.Text("Event stream resynchronized"),
        _ => string.IsNullOrWhiteSpace(type) ? LocalizationService.Current.Text("Core event") : type
    };

    public static string EventLevel(string? type, string? rawJson)
    {
        var lower = (type ?? string.Empty).ToLowerInvariant();
        if (lower is "adapter.error" or "delivery.failed" or "render.failed" or "node.incompatible"
            || lower.Contains("error", StringComparison.Ordinal)
            || lower.Contains("failed", StringComparison.Ordinal))
        {
            return "ERROR";
        }
        if (!string.IsNullOrWhiteSpace(rawJson))
        {
            try
            {
                using var doc = JsonDocument.Parse(rawJson);
                var root = doc.RootElement;
                if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("data", out var nested) && nested.ValueKind == JsonValueKind.Object)
                    root = nested;
                if (root.ValueKind == JsonValueKind.Object)
                {
                    if (lower == "config.saved" && root.TryGetProperty("restart_required", out var rr) && rr.ValueKind == JsonValueKind.True)
                        return "WARN";
                    if (lower is "password.reset" or "password.changed" && string.Equals(ReadJsonString(root, "status"), "failed", StringComparison.OrdinalIgnoreCase))
                        return "ERROR";
                    if (lower is "rendering.browser" or "browser.download.changed" && root.TryGetProperty("task", out var taskObj) && taskObj.ValueKind == JsonValueKind.Object)
                    {
                        var phase = ReadJsonString(taskObj, "phase");
                        if (string.Equals(phase, "failed", StringComparison.OrdinalIgnoreCase)) return "ERROR";
                        if (string.Equals(phase, "canceled", StringComparison.OrdinalIgnoreCase)) return "WARN";
                    }
                    if (lower == "update.changed")
                    {
                        if (!string.IsNullOrWhiteSpace(ReadJsonString(root, "last_error"))
                            || string.Equals(ReadJsonString(root, "phase"), "failed", StringComparison.OrdinalIgnoreCase))
                            return "ERROR";
                    }
                }
            }
            catch (JsonException) { }
        }
        if (lower is "node.disconnected" or "node.outdated" or "kick.unconfirmed" or "tasks.paused"
            || lower.Contains("disconnect", StringComparison.Ordinal)
            || lower.Contains("unconfirmed", StringComparison.Ordinal)
            || lower.Contains("paused", StringComparison.Ordinal)
            || lower.Contains("warn", StringComparison.Ordinal))
        {
            return "WARN";
        }
        return "INFO";
    }

    public static string PasswordDeliveryModeLabel(string? mode) => mode switch
    {
        "auto" => LocalizationService.Current.Text("Auto"),
        "private_message" => LocalizationService.Current.Text("Private message"),
        "email" => LocalizationService.Current.Text("Email"),
        "both" => LocalizationService.Current.Text("PM & Email"),
        "reply" => LocalizationService.Current.Text("Chat reply"),
        "admin" => LocalizationService.Current.Text("Admin console"),
        _ => string.IsNullOrWhiteSpace(mode) ? "—" : mode
    };

    public static string FormatEventSummary(string? type, string? rawJson)
    {
        if (string.IsNullOrWhiteSpace(rawJson)) return string.Empty;
        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("data", out var nested) && nested.ValueKind == JsonValueKind.Object)
                root = nested;
            if (root.ValueKind != JsonValueKind.Object) return Truncate(rawJson, 180);

            var zh = LocalizationService.Current.IsChinese;
            switch (type)
            {
                case "connections":
                    var totalNodes = root.TryGetProperty("nodes", out var nodes) && nodes.ValueKind == JsonValueKind.Array ? nodes.GetArrayLength() : 0;
                    var onlineNodes = nodes.ValueKind == JsonValueKind.Array
                        ? nodes.EnumerateArray().Count(n => n.TryGetProperty("connected", out var c) && c.ValueKind == JsonValueKind.True)
                        : 0;
                    var totalAdapters = root.TryGetProperty("adapters", out var adapters) && adapters.ValueKind == JsonValueKind.Array ? adapters.GetArrayLength() : 0;
                    var onlineAdapters = adapters.ValueKind == JsonValueKind.Array
                        ? adapters.EnumerateArray().Count(a => a.TryGetProperty("state", out var st) && st.GetString() is "connected" or "online")
                        : 0;
                    return zh
                        ? $"游戏节点 {onlineNodes} / {totalNodes} 在线 · 机器人 {onlineAdapters} / {totalAdapters} 已连接"
                        : $"Nodes {onlineNodes}/{totalNodes} online · Bots {onlineAdapters}/{totalAdapters} connected";
                case "config.saved":
                    var restart = root.TryGetProperty("restart_required", out var rr) && rr.ValueKind == JsonValueKind.True;
                    return restart
                        ? (zh ? "配置已保存，重启 Core 后切换底层连接。" : "Configuration saved. Restart Core to switch listener or database.")
                        : (zh ? "配置已实时生效。" : "Configuration saved and activated.");
                case "webui.changed":
                    var enabled = root.TryGetProperty("enabled", out var en) && en.ValueKind == JsonValueKind.True;
                    return enabled
                        ? (zh ? "本次会话的 WebUI 已启用" : "WebUI enabled for this session")
                        : (zh ? "本次会话的 WebUI 已停用" : "WebUI disabled for this session");
                case "rendering.browser":
                case "browser.download.changed":
                    if (root.TryGetProperty("task", out var taskObj) && taskObj.ValueKind == JsonValueKind.Object)
                    {
                        var phase = ReadJsonString(taskObj, "phase");
                        var msg = ReadJsonString(taskObj, "message");
                        if (!string.IsNullOrWhiteSpace(msg)) return msg;
                        if (!string.IsNullOrWhiteSpace(phase)) return phase;
                    }
                    return zh ? "ChromeHeadlessShell 状态更新" : "ChromeHeadlessShell task updated";
                case "core.started":
                    var version = ReadJsonString(root, "version");
                    return string.IsNullOrEmpty(version) ? "" : (zh ? $"版本：{FormatVersion(version)}" : $"Version: {FormatVersion(version)}");
                case "node.incompatible":
                case "node.outdated":
                {
                    var nodeId = ReadJsonString(root, "node_id");
                    var mcApi = ReadJsonString(root, "mc_api_version");
                    var proto = root.TryGetProperty("protocol_version", out var pv) && pv.ValueKind == JsonValueKind.Number && pv.TryGetInt32(out var pn) ? pn : 0;
                    var compatMsg = root.TryGetProperty("compatibility", out var co) && co.ValueKind == JsonValueKind.Object ? ReadJsonString(co, "message") : "";
                    var compatParts = new List<string>();
                    if (!string.IsNullOrWhiteSpace(nodeId)) compatParts.Add(zh ? $"节点：{nodeId}" : $"Node: {nodeId}");
                    if (!string.IsNullOrWhiteSpace(mcApi)) compatParts.Add($"MC API {mcApi}");
                    if (proto > 0) compatParts.Add(zh ? $"协议 v{proto}" : $"Protocol v{proto}");
                    if (!string.IsNullOrWhiteSpace(compatMsg)) compatParts.Add(compatMsg);
                    return compatParts.Count > 0 ? string.Join(" · ", compatParts) : (zh ? "请检查节点版本兼容性" : "Check node version compatibility");
                }
            }

            var parts = new List<string>();
            AddPair(parts, root, "player_name", zh ? "玩家" : "Player");
            AddPair(parts, root, "node_id", zh ? "节点" : "Node");
            AddPair(parts, root, "network_id", zh ? "网络" : "Network");
            AddPair(parts, root, "connection_id", zh ? "连接" : "Connection");
            AddPair(parts, root, "task_id", zh ? "任务" : "Task");
            AddPair(parts, root, "status", zh ? "状态" : "Status");
            AddPair(parts, root, "error_code", zh ? "错误码" : "Error");
            AddPair(parts, root, "id", zh ? "项目" : "Item");
            if (root.TryGetProperty("added", out var added) && added.ValueKind == JsonValueKind.Number)
                parts.Add(zh ? $"新增 {added}" : $"Added {added}");
            if (parts.Count > 0) return string.Join(" · ", parts);

            var fallback = new List<string>();
            foreach (var prop in root.EnumerateObject().Take(4))
            {
                var val = prop.Value.ValueKind == JsonValueKind.String ? prop.Value.GetString() : prop.Value.GetRawText();
                fallback.Add($"{prop.Name}: {Truncate(val ?? "", 48)}");
            }
            return string.Join(" · ", fallback);
        }
        catch (JsonException)
        {
            return Truncate(rawJson, 180);
        }
    }

    private static void AddPair(List<string> parts, JsonElement root, string key, string label)
    {
        var value = ReadJsonString(root, key);
        if (!string.IsNullOrWhiteSpace(value)) parts.Add($"{label}: {value}");
    }

    private static string ReadJsonString(JsonElement root, string key)
        => root.TryGetProperty(key, out var prop) && prop.ValueKind == JsonValueKind.String ? prop.GetString() ?? "" : "";

    private static string Truncate(string value, int maxLength)
        => value.Length <= maxLength ? value : string.Concat(value.AsSpan(0, Math.Max(0, maxLength - 1)), "…");

    public static string FormatCombinedChangelogNotes(IReadOnlyList<ReleaseChangelogEntry> entries)
    {
        if (entries.Count == 0) return string.Empty;
        var zh = LocalizationService.Current.IsChinese;
        var blocks = new List<string>(entries.Count);
        foreach (var entry in entries)
        {
            var headerParts = new List<string> { entry.Version };
            if (!string.IsNullOrWhiteSpace(entry.Name)
                && !string.Equals(entry.Name.Trim(), entry.Version.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                headerParts.Add(entry.Name.Trim());
            }
            if (entry.PublishedAt is { } published && published != default)
            {
                headerParts.Add(FormatTimestamp(published));
            }
            var notes = string.IsNullOrWhiteSpace(entry.Notes)
                ? (zh ? "（该版本未填写更新说明）" : "(No release notes provided)")
                : entry.Notes.Trim();
            blocks.Add($"=== {string.Join(" · ", headerParts)} ===\n{notes}");
        }
        return string.Join("\n\n", blocks);
    }
}
