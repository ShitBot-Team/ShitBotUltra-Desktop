# ShitBotUltra Desktop

[ShitBotUltra Core](https://github.com/ShitBot-Team/ShitBotUltra) 的 Windows 桌面客户端。双击打开会自动拉起后台，用窗口就能管机器人、服务器、白名单和旧数据导入，兼容 Windows Server 2012 / 2012 R2+ 和无独显的轻量 VPS。

## 版本选择

在 [本仓库 Releases](https://github.com/ShitBot-Team/ShitBotUltra-Desktop/releases) 或 [Core 汇总 Releases](https://github.com/ShitBot-Team/ShitBotUltra/releases) 下载：

| 版本 | 内容 | 适用环境 |
| --- | --- | --- |
| `Standalone` | 主程序 `ShitBotUltra.Desktop.exe` + `bundle-manifest.json`（后台已打进 EXE，不要删 JSON） | 免装运行库，一般直接选这个 |
| `Compact` | 精简目录 + 独立 `sbu.exe` | 电脑已安装 `.NET 8 Desktop Runtime` 时选，体积更小 |

两个版本都支持 Windows Server 2012 / 2012 R2+ 和 Windows 7 / 8 / 10 / 11。

## 使用

1. 解压到一个自己新建的普通目录（例如 `D:\ShitBotUltra`），不要放进 `C:\Program Files`，避免没权限写入配置和数据库。
2. 双击 `ShitBotUltra.Desktop.exe`（不要改文件名，否则自更新无法定位）。
3. 等两秒会自动启动并连接后台。右上角点“打开 WebUI”也可以切到浏览器操作，初始密码 `admin123`。

关闭窗口缩到托盘后后台会继续运行；在托盘图标右键退出（或未启用托盘时关闭主窗口）才会正常停掉它启动的后台。需要重启生效配置时，彻底退出再重新双击打开。

## 构建与文档

需要 Windows 和 `.NET 8 SDK`（仅 Debug 从本地源码编译 Core 时需要 Go `1.25+`）：

```powershell
dotnet restore tests\ShitBotUltra.Desktop.Checks\ShitBotUltra.Desktop.Checks.csproj
dotnet run --no-restore --project tests\ShitBotUltra.Desktop.Checks\ShitBotUltra.Desktop.Checks.csproj

powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\pack-windows.ps1 `
  -Architecture x64 -Configuration Debug -Distribution Compact -CoreSource ..\ShitBotUltra

powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\pack-windows.ps1 `
  -Architecture x64 -Configuration Debug -Distribution Standalone -CoreSource ..\ShitBotUltra
```

- [架构与运行方式](docs/desktop-architecture.md)
- [Windows 打包说明](docs/windows-package.md)
- [界面语言说明](docs/localization.md)
- [Core 仓库](https://github.com/ShitBot-Team/ShitBotUltra)

Copyright © 2026 ShitBot-Team and contributors. 许可证为 [AGPL-3.0-only](LICENSE)。
