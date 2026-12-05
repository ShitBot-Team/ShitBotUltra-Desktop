namespace shitbotteam.ultra.desktop.Services;

public sealed partial class LocalizationService
{
    private static readonly Dictionary<string, string> UpdatesChinese = new(StringComparer.Ordinal)
    {
        ["Desktop and the connected Core host have separate update flows."] = "Desktop 与已连接 Core 宿主分别更新。",
        ["Desktop application"] = "桌面程序",
        ["Connected Core host"] = "已连接的 Core 宿主",
        ["Check Desktop updates"] = "检查桌面更新",
        ["Download and verify"] = "下载并校验",
        ["Install and restart Desktop"] = "安装并重启桌面程序",
        ["Open staged package"] = "打开暂存目录",
        ["Discard staged package"] = "清除暂存包",
        ["Desktop release notes"] = "桌面版本说明",
        ["Host release notes"] = "宿主版本说明",
        ["Check the latest Desktop release for this installation."] = "检查适合当前安装的最新桌面版本。",
        ["No Desktop release has been checked."] = "尚未检查桌面发行版本。",
        ["Checking Desktop release"] = "正在检查桌面版本",
        ["Desktop release check completed"] = "桌面版本检查完成",
        ["A newer Desktop package is available. Download and verify it before installing."] = "发现新桌面版本，请先下载校验后安装。",
        ["This Desktop installation is already up to date."] = "当前桌面程序已是最新版本。",
        ["Downloading and verifying the Desktop package."] = "正在下载并校验桌面发行包。",
        ["Downloading Desktop package"] = "正在下载桌面发行包",
        ["Verifying Desktop package"] = "正在校验桌面发行包",
        ["Desktop package verified"] = "桌面发行包校验通过",
        ["Desktop package verified. Installation will close Desktop and preserve Core data and preferences."] = "桌面发行包已校验。安装会关闭桌面程序，并保留 Core 数据和偏好设置。",
        ["Preparing Desktop installation"] = "正在准备桌面安装",
        ["Desktop installation was handed off. The helper replaces publish files and restarts Desktop; verify the new version after it opens."] = "桌面安装已交接。辅助程序会替换发布文件并重启桌面，请在打开后核对新版本。",
        ["Desktop installation was cancelled. The verified package is still staged."] = "桌面安装已取消，已校验的发行包仍保留在暂存目录。",
        ["The staged Desktop package was removed."] = "桌面暂存包已移除。",
        ["No public stable Desktop release is available yet."] = "目前尚无公开的桌面正式发行版。",
        ["This Desktop installation has no bundle manifest. Use a packaged Desktop release before updating it."] = "当前桌面安装缺少发行清单，请使用打包后的桌面发行版再更新。",
        ["Run the packaged ShitBotUltra.Desktop.exe before updating this installation."] = "请运行发行包内的 ShitBotUltra.Desktop.exe 后再更新此安装。",
        ["The update must be newer and match this Desktop architecture and distribution."] = "更新包必须是更高版本，且与当前架构和发布模式一致。",
        ["Discard the staged Desktop package before checking another release."] = "检查其他版本前，请先清除当前桌面暂存包。",
        ["Check for a newer Desktop release before downloading."] = "下载前请先检查是否有新版桌面程序。",
        ["Download and verify a Desktop package first."] = "请先下载并校验桌面发行包。",
        ["Only a newer package for the current architecture and distribution can be installed. SHA-256, the complete manifest and every publish file are checked. Existing data, secrets and Desktop preferences are preserved."] = "只安装适合当前架构和发布模式的更高版本。会校验 SHA-256、完整清单及每个发布文件，并保留已有数据、凭据和桌面偏好。",
        ["These controls ask the connected Core host to manage its own installation. Desktop does not replace an attached Core service."] = "这些操作由已连接的 Core 宿主管理自己的安装，Desktop 不替换附加的 Core 服务。",
        ["A host handoff does not confirm installation. Refresh or reconnect to confirm the final version."] = "宿主交接不代表安装已完成，请刷新或重新连接核对最终版本。"
    };
}
