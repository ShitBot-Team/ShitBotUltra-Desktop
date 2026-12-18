using System.Collections.Frozen;
using System.ComponentModel;
using System.Globalization;
using System.Text.RegularExpressions;

namespace shitbotteam.ultra.desktop.Services;

/// <summary>Desktop UI language selection. Core and system messages retain their original language.</summary>
public sealed partial class LocalizationService : INotifyPropertyChanged
{
    public static LocalizationService Current { get; } = new();
    private static readonly Lazy<FrozenDictionary<string, string>> AllChinese = new(BuildCatalog);
    private readonly bool _systemChinese = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh";
    private bool _chinese;
    private string _preference = "system";

    private LocalizationService() { _chinese = _systemChinese; }
    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? LanguageChanged;
    public string Preference => _preference;
    public bool IsChinese => _chinese;
    public static string NormalizePreference(string? value) => value is "zh-CN" or "en-US" ? value : "system";
    public string Text(string? english)
    {
        if (string.IsNullOrEmpty(english)) return string.Empty;
        if (!_chinese) return english;
        return AllChinese.Value.TryGetValue(english, out var translated) ? translated : TranslateDynamic(english);
    }

    private static FrozenDictionary<string, string> BuildCatalog()
    {
        var merged = new Dictionary<string, string>(1024, StringComparer.Ordinal);
        Dictionary<string, string>[] catalogs =
        [
            Chinese, PagesChinese, MessagesChinese, DesignChinese,
            LifecycleChinese, SectionsChinese, WorkflowsChinese, UpdatesChinese
        ];
        foreach (var catalog in catalogs)
        {
            foreach (var pair in catalog) merged.TryAdd(pair.Key, pair.Value);
        }
        return merged.ToFrozenDictionary(StringComparer.Ordinal);
    }

    [GeneratedRegex(@"^(\d+) online / (\d+) known$", RegexOptions.CultureInvariant, 50)]
    private static partial Regex PlayersOnlineRegex();
    [GeneratedRegex(@"^(\d+) connected / (\d+) configured$", RegexOptions.CultureInvariant, 50)]
    private static partial Regex NodesConnectedRegex();
    [GeneratedRegex(@"^(\d+) reported$", RegexOptions.CultureInvariant, 50)]
    private static partial Regex ReportedCountRegex();
    [GeneratedRegex(@"^Page (\d+) · (\d+) rows \(100 per page\)$", RegexOptions.CultureInvariant, 50)]
    private static partial Regex ImportPageRegex();
    [GeneratedRegex(@"^Managed Core exited \(code (-?\d+)\)\.$", RegexOptions.CultureInvariant, 50)]
    private static partial Regex ManagedExitRegex();
    [GeneratedRegex(@"^The Core host exited before Core became ready \(exit code (-?\d+)\)\.$", RegexOptions.CultureInvariant, 50)]
    private static partial Regex ReadyExitRegex();

    private string TranslateDynamic(string english)
    {
        // Keep server messages, identifiers and paths intact; translate only prefixes or
        // suffixes added by Desktop itself, and retranslate the nested local error if known.
        foreach (var (suffix, translation) in DynamicSuffixes)
        {
            if (english.EndsWith(suffix, StringComparison.Ordinal))
                return Text(english[..^suffix.Length]) + translation;
        }
        foreach (var (prefix, translation) in DynamicPrefixes)
        {
            if (english.StartsWith(prefix, StringComparison.Ordinal))
                return translation + english[prefix.Length..];
        }
        if (english.Length <= 256)
        {
            var match = PlayersOnlineRegex().Match(english);
            if (match.Success) return $"在线 {match.Groups[1].Value} / 已知 {match.Groups[2].Value}";
            match = NodesConnectedRegex().Match(english);
            if (match.Success) return $"已连接 {match.Groups[1].Value} / 已配置 {match.Groups[2].Value}";
            match = ReportedCountRegex().Match(english);
            if (match.Success) return $"已报告 {match.Groups[1].Value} 个";
            match = ImportPageRegex().Match(english);
            if (match.Success) return $"第 {match.Groups[1].Value} 页 · 共 {match.Groups[2].Value} 条（每页 100 条）";
            match = ManagedExitRegex().Match(english);
            if (match.Success) return $"Desktop 启动的 Core 已退出（代码 {match.Groups[1].Value}）。";
            match = ReadyExitRegex().Match(english);
            if (match.Success) return $"Core 宿主在 Core 就绪前退出（退出代码 {match.Groups[1].Value}）。";
        }
        return english;
    }

    private static readonly (string English, string Chinese)[] DynamicPrefixes =
    [
        ("Connected to Core on port ", "已连接 Core 端口："),
        ("Connected to Core ", "已连接 Core "),
        ("Instance: ", "实例："),
        ("Desktop assembly version: ", "Desktop 程序版本："),
        ("Available networks: ", "可用网络："),
        ("Could not display the preview: ", "无法显示预览："),
        ("Could not update the system tray: ", "无法更新系统托盘："),
        ("The latest result is unknown. Verify the target and acknowledge it before executing again. Run ID: ", "最近一次结果未知。请核实目标并确认后再运行。运行 ID："),
    ];
    private static readonly (string English, string Chinese)[] DynamicSuffixes =
    [
        (" Refresh the Core state before retrying a change.", " 请先刷新 Core 状态，再重试修改。"),
        (" Your draft was kept; reload and merge if Core reports a revision conflict.", " 草稿已保留；如 Core 报告版本冲突，请重新加载并合并。"),
        (" Refresh the host state before retrying.", " 请刷新宿主状态后再重试。"),
    ];

    public string this[string key] => Text(key);

    public IObservable<string> Observe(string key) => new TranslationObservable(this, key);

    public void SetPreference(string? preference)
    {
        _preference = NormalizePreference(preference);
        var chinese = _preference == "zh-CN" || (_preference == "system" && _systemChinese);
        if (_chinese == chinese) return;
        _chinese = chinese;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChinese)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item"));
        LanguageChanged?.Invoke();
    }

    private sealed class TranslationObservable(LocalizationService service, string key) : IObservable<string>
    {
        public IDisposable Subscribe(IObserver<string> observer)
        {
            observer.OnNext(service.Text(key));
            void HandleLanguageChanged() => observer.OnNext(service.Text(key));
            service.LanguageChanged += HandleLanguageChanged;
            return new Subscription(service, HandleLanguageChanged);
        }

        private sealed class Subscription(LocalizationService service, Action handler) : IDisposable
        {
            public void Dispose() => service.LanguageChanged -= handler;
        }
    }

    private static readonly Dictionary<string, string> Chinese = new(StringComparer.Ordinal)
    {
        ["Overview"] = "概览",
        ["Connections"] = "连接",
        ["Configuration sections"] = "配置分区",
        ["Configuration"] = "配置原文",
        ["Tasks"] = "定时任务",
        ["Whitelist import"] = "白名单导入",
        ["Templates"] = "图片模板",
        ["Plugins"] = "插件",
        ["Events"] = "事件",
        ["Activity logs"] = "活动日志",
        ["Updates"] = "更新",
        ["Settings"] = "设置",
        ["Language"] = "语言",
        ["Follow Windows"] = "跟随系统",
        ["Connection details and local host paths. Admin credentials are kept in memory only."] = "连接信息和本地宿主路径。管理员凭据仅保存在内存中。",
        ["Core management URL"] = "Core 管理地址",
        ["Core host executable"] = "Core 宿主程序",
        ["Path to sbu.exe"] = "sbu.exe 的路径",
        ["Core host arguments"] = "Core 宿主启动参数",
        ["The bundled Core host is started automatically by default. The launch arguments are passed directly to the host without a shell. Default: serve."] = "默认会自动启动附带的 Core 宿主。Desktop 将启动参数直接传给宿主，不经过命令行解释器。默认值：serve。",
        ["Core configuration directory"] = "Core 配置目录",
        ["The Core owns its database and runtime files. Desktop stores them beside its executable."] = "数据库和运行文件由 Core 管理。Desktop 将它们存放在 EXE 所在目录。",
        ["Open configuration directory"] = "打开配置目录",
        ["Admin token"] = "管理员令牌",
        ["Blank: read local token only for loopback"] = "留空时仅为本机连接读取本地令牌",
        ["Start or attach to Core when Desktop opens"] = "打开 Desktop 时启动或连接 Core",
        ["Minimize to the system tray when closing the window"] = "关闭窗口时最小化到系统托盘",
        ["Save preferences"] = "保存设置",
        ["Discard changes and reload"] = "放弃修改并重新读取",
        ["Connect"] = "连接",
        ["Unsaved preferences are open. Save them or explicitly discard them before reloading."] = "设置尚未保存。请先保存或明确放弃修改，再重新读取。",
        ["Credentials are never written to Desktop settings."] = "凭据不会写入 Desktop 设置。",
        ["Desktop preferences saved."] = "Desktop 设置已保存。",
        ["Enter the remote Core admin token explicitly. The local token file is only used for loopback connections."] = "请手动输入远程 Core 的管理员令牌。本地令牌文件仅用于本机连接。",
        ["Enter an admin token or create secrets/admin.token in the Core configuration directory."] = "请输入管理员令牌，或在 Core 配置目录创建 secrets/admin.token。",
        ["Connected. The token is held in memory for this session only."] = "已连接。令牌仅在本次会话中保存在内存里。",
        ["Opened the Core configuration directory."] = "已打开 Core 配置目录。",
        ["The Core host executable path is required."] = "必须填写 Core 宿主程序路径。",
        ["Core host arguments must be 2048 characters or fewer and cannot contain NUL."] = "Core 宿主参数最多 2048 个字符，且不能包含 NUL。",
        ["Discard Desktop preferences?"] = "放弃 Desktop 设置？",
        ["The current endpoint, Core host path or language has not been saved. Reloading restores the saved preferences."] = "当前地址、Core 宿主路径或语言尚未保存。重新读取会恢复已保存的设置。",
        ["Discard and reload"] = "放弃并重新读取",
        ["Keep changes"] = "保留修改",
    };
}
