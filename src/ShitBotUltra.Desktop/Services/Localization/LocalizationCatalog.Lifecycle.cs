namespace shitbotteam.ultra.desktop.Services;

public sealed partial class LocalizationService
{
    private static readonly Dictionary<string, string> LifecycleChinese = new(StringComparer.Ordinal)
    {
        ["Core started by this Desktop session."] = "Core 由本次 Desktop 会话启动。",
        ["Attached Core. Its process remains under its own host's control."] = "已附加现有 Core，进程仍由原宿主管理。",
        ["Local Core connects automatically. External connections are available in advanced settings."] = "本地 Core 会自动连接，外部实例可在高级设置中连接。",
        ["Automatic startup is disabled. Reconnect or use advanced connection settings."] = "已关闭自动启动。可点击重新连接，或使用高级连接设置。",
        ["Enter the external Core admin token explicitly."] = "请手动输入外部 Core 的管理令牌。",
        ["No verified local Core instance was found. Start Core or enter its token explicitly."] = "未找到经过核对的本地 Core 实例。请先启动 Core，或手动输入其令牌。",
        ["The entered address does not match this configuration directory's Core instance. Enter its token explicitly."] = "该地址与此配置目录的 Core 实例不一致，请手动输入其令牌。",
        ["Starting or locating Core..."] = "正在启动或查找 Core…",
        ["Located an existing Core instance."] = "已找到正在运行的 Core 实例。",
        ["This endpoint is external to the local Core configuration. Enter its admin token in advanced connection settings."] = "此地址不属于本地配置目录，请在高级设置中输入其管理令牌。",
        ["The local Core instance changed during discovery. Reconnect to refresh its identity."] = "发现期间本地 Core 实例已变化，请重新连接。",
        ["The verified Core has not created its local admin credential yet."] = "已核对的 Core 尚未创建本地管理凭据。",
        ["The Core instance identity did not match its local ready information."] = "Core 返回的实例标识与本地运行信息不一致。",
        ["The Core connection changed while connecting."] = "连接期间 Core 会话已变化。",
        ["Only a Core process started by this Desktop session can be restarted here."] = "这里只能重启本次 Desktop 会话启动的 Core。",
        ["The Core instance changed. Reconnect before continuing."] = "Core 实例已变化，请重新连接后继续。",
        ["Core is unavailable. Reconnect to try again."] = "Core 当前不可用，请重新连接。",
        ["Core authentication expired. Reconnect to sign in again."] = "Core 管理凭据已失效，请重新连接。",
        ["The managed Core is running but has not published valid instance information. Stop or wait for that process before starting another."] = "Desktop 管理的 Core 仍在运行，但尚未发布有效运行信息。请等待或停止该进程，不要重复启动。",
        ["Desktop starts local HTTP Core hosts only. Use advanced connection settings for an external Core."] = "Desktop 只启动本地 HTTP Core；外部实例请使用高级连接设置。",
        ["The bundled Core executable was not found. Set a compatible host path in advanced connection settings."] = "未找到附带的 Core 程序，请在高级连接设置中指定兼容的宿主路径。",
        ["Core did not publish its ready instance within 45 seconds."] = "Core 未在 45 秒内发布就绪信息。",
        ["The local Core admin_token must be a file: or env: reference. Use advanced connection settings for other credential layouts."] = "本地 admin_token 需要使用 file: 或 env: 引用，其他凭据布局请在高级连接设置中手动输入。",
        ["The local admin token file size or file type is invalid."] = "本地管理令牌文件的大小或类型无效。",
        ["The local admin token must contain 32-4096 UTF-8 bytes and no control separators."] = "本地管理令牌需要为 32–4096 个 UTF-8 字节，且不能包含换行或 NUL。",
        ["The local admin token must contain 8-4096 UTF-8 bytes and no control separators."] = "本地管理员口令须包含 8 至 4096 个 UTF-8 字节，且不能包含换行或 NUL。",
        ["The Core configuration exceeds the supported size."] = "Core 配置文件超过支持的大小。",
        ["Automatic local sign-in supports a literal http.admin_token in generated YAML or JSON. Enter the token in advanced connection settings for YAML anchors, merges or flow mappings."] = "自动登录支持生成的 YAML 或 JSON 中直接填写的 http.admin_token 引用。使用 YAML 锚点、合并或行内映射时，请在高级设置中手动输入令牌。",
        ["The local Core instance published an invalid URL."] = "本地 Core 发布的地址无效。",
        ["Automatic Core discovery requires a local listener."] = "自动发现 Core 需要本地监听地址。"
    };
}
