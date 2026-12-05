# Windows Desktop 与 Core 打包

2026-12-05。本轮修改与复核均为静态操作；未执行打包脚本、构建、测试或启动程序。

## 默认行为

`pack-windows.ps1` 默认使用 **Release + Compact + x64**。它读取 Core 仓库的最新正式 GitHub Release，选择目标 Windows 架构的唯一发行资产，核对 SHA-256 后携带已经编译好的 Core 宿主。Release 不运行 Git 或 Go，也不会在没有 Release 时悄悄改成源码构建。

只有 `-Configuration Debug` 或 PowerShell 公共参数 `-Debug` 才拉取最新 Core 源码并编译本仓库的 `tools/core-host`；`-Debug:$false` 仍按 Release 处理。调试时也可显式指定本地源码或 Git ref。

| 模式 | 输出 | 目标机器要求 | 体积取舍 |
| --- | --- | --- | --- |
| Compact（默认） | framework-dependent 完整目录和 ZIP | 对应架构的 .NET 10 Runtime、Microsoft.WindowsAppSDK 2.7.0 所需 Windows App Runtime；Windows 10 build 19041 或更新 | 不重复携带共享运行时，因此发行内容更少；本轮未测量具体大小 |
| Standalone | 自包含单 EXE，以及含固定原名 EXE 的发行 ZIP | Windows 10 build 19041 或更新，不另装 .NET / Windows App Runtime | 携带运行时，压缩单文件内容，保留 XAML 与反射支持 |

WinUI 的单文件发布要求 .NET 与 Windows App SDK 均为 self-contained。因此 Compact 保留完整目录；不能只复制它的 EXE。Standalone 的单 EXE 会在启动前自行提取运行载荷，并非零提取运行。两种模式均保持程序名 **`ShitBotUltra.Desktop.exe`**，不要改名以免破坏 WinUI PRI 资源查找。

体积优化明确关闭 ReadyToRun、Release PDB、Trim 和 AOT；不通过裁剪 WinUI / JSON / MVVM 所需元数据换取未经验证的缩小效果。

## 构建入口

在 Windows 安装 .NET 10 SDK、Windows SDK 与 WinUI 构建工具。Release 需要 NuGet / GitHub 网络访问；仅 Debug 源码模式还需要 Go 1.24 或更新及 Git（未指定本地源码时）。

```powershell
# 默认：最新 Core 正式 Release + Compact 目录 ZIP
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\pack-windows.ps1

# 自包含压缩单 EXE + 发行 ZIP
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\pack-windows.ps1 -Distribution Standalone

# ARM64
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\pack-windows.ps1 -Architecture arm64

# Debug：拉取最新 Core 源码并编译宿主
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\pack-windows.ps1 -Configuration Debug

# 等价的显式调试入口
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\pack-windows.ps1 -Debug

# Debug：包括本地尚未提交的 Core 修改
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\pack-windows.ps1 -Configuration Debug -CoreSource C:\src\ShitBotUltra

# 发行版本号应与发布 tag 对应，写入程序集与 bundle manifest
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\pack-windows.ps1 -Version 1.2.3
```

`-CoreRef` 只用于 Debug，可指定分支、tag 或 commit；默认取 Core HEAD。`-CoreSource` 与 `-CoreRef` 不能用于 Release。Debug 保留 Core 符号，临时 Go workspace 不修改提供的 Core `go.mod`，退出时恢复 Go 环境变量。

普通 Windows Visual Studio / `dotnet build` 同样通过 `PrepareBundledCore` target 准备对应模式的 Core；设计时构建不联网，也不编译 Core。项目在显式打包时收到已经准备的资源目录，跳过重复下载。Release 每次读取最新元数据，但按 SHA-256 缓存且重新校验已下载的不可变发行字节，默认缓存位于项目 `obj/core-downloads`，不会被发行包携带。

正常 IDE 构建可设置 MSBuild 属性 `CoreSource`、`CoreRef`（仅 Debug）或 `CoreReleaseTag`、`CoreAssetName`、`CoreNoticesAssetName`（Release）。专用脚本还支持 `-DownloadCacheDirectory` 和 `-OutputDirectory`。`-PrepareCoreOnly -PreparedAssetsDirectory <专用目录>` 只准备 Core 资源，不递归调用 dotnet；该内部入口只替换它自己创建并标记的目录。

## Core Release 契约

默认 API 为 `ShitBot-Team/ShitBotUltra/releases/latest`，只选择带 `windows` / `win` 与目标 `x64` / `amd64` 或 `arm64` / `aarch64` 标记的 EXE / ZIP。若同架构有多个候选，使用 `-CoreAssetName` 明确选定；可用 `-CoreReleaseTag` 固定某次发行。不存在 Release、没有匹配资产或没有唯一校验信息时明确失败，**不会执行源码 fallback**。

发行资产必须满足：

- 宿主可执行文件兼容 `sbu.exe serve --no-webui` 及 `SHITBOTULTRA_CONFIG_DIR`；ZIP 内须有一个可识别的 `sbu.exe`、`Core.exe` 或 `ShitBotUltra[.Core].exe`。
- SHA-256 来自 GitHub asset 的 `digest: sha256:...`，或同一次 Release 中唯一匹配的 `.sha256` / `SHA256SUMS` / checksums 资产。下载长度必须与元数据一致。
- 保留 Core 与第三方许可。ZIP 自带许可与 notice；纯 EXE 需同一 Release 中可校验的 companion notices ZIP，可用 `-CoreNoticesAssetName` 指定。
- 下载只接受受支持的 GitHub HTTPS 来源，重定向与响应体有界，不把可选 `GITHUB_TOKEN` / `GH_TOKEN` 发到非 API 来源。ZIP 拒绝越界路径、链接和名称冲突；下载后静态读取 PE 架构，不执行下载文件作探测。

2026-12-05 静态复核时，Core `releases/latest` 返回 404。该结果表示当时没有可供默认入口使用的正式发行；应先发布符合上面契约的 Core 资产，或明确选择 Debug 源码模式。此事实不是已经完成 Release 下载或打包的证明。

## 发行内容与更新清单

默认输出在 `artifacts`：

```text
win-x64-compact-release/                     可运行完整目录
ShitBotUltra.Desktop-win-x64-compact.zip      可供 GitHub Release 分发的完整 ZIP
ShitBotUltra.Desktop-win-x64-compact.zip.sha256
```

Standalone ZIP 名末尾为 `standalone.zip`；其目录中的固定原名 EXE 可独立运行。`-Architecture arm64` 对应 `win-arm64`。Debug / Release 可运行目录分开，但同架构 / 模式的发行 ZIP 名相同；输出已存在时不会覆盖，请选择新的输出目录。

ZIP 根目录包含 `bundle-manifest.json`，`schema_version` 为 1，包含组件、版本、架构、模式、构建配置、固定入口、运行时前置要求和 Core 来源。`files` 中每项为 `{path, size, sha256}`，路径使用正斜线，覆盖发布文件但排除 manifest 自身，避免摘要自引用。Standalone 还在 EXE 内嵌不带文件清单的身份信息，以便只有单 EXE 时辨认当前模式；安装更新必须使用发行 ZIP 的完整清单。

清单只包含应用发布文件、Core 宿主及许可资源；不包含配置、数据库、secrets、logs、run、备份或插件数据。用户数据仍位于启动的 EXE 所在目录，更新不把数据目录当作程序资源覆盖。Desktop 更新按该清单处理完整 Compact 包或 Standalone EXE；Core 进程所有权与停止规则仍由 Desktop 生命周期管理。

## 使用与复核边界

首次使用按模式解压完整目录或运行 Standalone 原名 EXE。Desktop 自动启动自带 Core，读取其实际实例地址并完成本地鉴权；外部附加为高级入口，无需再做“启动后点击连接”。机器人、游戏节点和 Chromium 路径仍由 Core 配置管理。

本脚本不安装 Chromium、不创建系统快捷方式，也不提供系统级卸载器。维护者仍需自行完成 Windows 启动、原生 XAML、ARM64、运行时前置要求、停止 / 重启、Core Release 兼容与更新回退验证。

官方发布约束参考：[Unpackage a WinUI app](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/unpackage-winui-app)、[Windows App SDK deployment architecture](https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/deployment-architecture)、[.NET single-file deployment](https://learn.microsoft.com/en-us/dotnet/core/deploying/single-file/overview)。
