# Windows 打包说明

打包脚本为 `scripts/pack-windows.ps1`，支持 `x64` / `arm64` 架构以及 `Compact` / `Standalone` 两种版本。

| 版本 | 包含内容 | 环境要求 |
| --- | --- | --- |
| `Compact` | 精简程序目录 + 独立 `sbu.exe` + 校验清单 | Windows Server 2012 / 2012 R2+、Win 7/8/10/11；需预装 `.NET 8 Desktop Runtime` |
| `Standalone` | 主 EXE + `bundle-manifest.json`（请保留别删） | Windows Server 2012 / 2012 R2+、Win 7/8/10/11；免装运行库 |

两个版本都不要修改 `ShitBotUltra.Desktop.exe` 的文件名，以便自更新正常定位。

## 兼容性与体积控制

锁定 `.NET 8` 和 `Avalonia 11.3.23`（Avalonia 12 已移除 Win7 / Server 2012 支持），低于 Win10 1809 自动切换软件绘制界面，不依赖 WebView2 或显卡驱动。打包时仅保留 Windows 渲染后端和中英文语言资源，数据序列化和界面绑定均在编译期生成，以便单文件版安全裁剪和压缩。截图浏览器 `ChromeHeadlessShell` 留到运行时按需下载，不打进安装包。

## 打包命令

在 Windows 下执行。`Release` 模式从 `ShitBotUltra` GitHub Release 拉取并校验 Core（无需本地 Go），`Debug` 模式可直接编译本地 Core 源码：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\pack-windows.ps1 `
  -Architecture x64 -Configuration Debug -Distribution Compact -CoreSource ..\ShitBotUltra

powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\pack-windows.ps1 `
  -Architecture x64 -Configuration Debug -Distribution Standalone -CoreSource ..\ShitBotUltra

powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\pack-windows.ps1 `
  -Architecture x64 -Configuration Release -Distribution Standalone -Version 1.0.0
```

也可通过 `dotnet build` 传入 `-CoreSource`、`-CoreReleaseTag` 等 MSBuild 参数（见 `ShitBotUltra.Desktop.csproj`）。

## 校验规则

Release 构建严格从 `ShitBot-Team/ShitBotUltra` 正式 Release 下载对应架构资产，解压前核对 SHA-256、路径安全和 EXE 架构头，不会回退到源码编译。`bundle-manifest.json` 只记录程序发布文件，不含 `data/`、`secrets/`、`logs/` 等用户目录，保证更新不覆盖用户数据。
