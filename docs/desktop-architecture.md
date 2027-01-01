# 桌面端架构说明

ShitBotUltra Desktop 基于 C# / .NET 8 和 Avalonia UI 11.3 构建，给 [ShitBotUltra Core](https://github.com/ShitBot-Team/ShitBotUltra) 提供 Windows 原生管理界面。桌面端不直接读写业务数据库，也不自己连机器人，所有数据都通过 Core 的本机接口获取，这样和网页后台看到的状态始终一致。

在 Windows Server 2012 / 2012 R2 / 2016 和无显卡 VPS 上直接使用 CPU 软件绘制界面；在 Win10 1809+ 默认尝试硬件加速，出问题时自动回退到软件渲染。

## 页面划分

| 页面 | 用途 |
| --- | --- |
| 工作台与连接状态 | 查看在线人数、绑定数、连接状态以及 Core 和各服务器节点的 CPU / 内存 / TPS（每 15 秒刷新，可隐藏单个节点），提供打开 WebUI 入口 |
| 服务器群组 | 查看群组关联的节点、路由和隔离规则，管理黑名单，诊断和模拟测试指令 |
| 配置分区 | 配置节点、机器人（OneBot v11 / QQ 官方 / Discord）、群组、路由、命令、定时任务、绑定和多数据库（SQLite / PostgreSQL / MySQL / MariaDB），支持测活和防覆盖校验 |
| 玩家与绑定白名单 | 按网络查看玩家和在线时长，导出背包快照，管理绑定和无账号白名单 |
| 数据导入 | 导入旧版 ShitBot（数据库格式 v7）或 EasyBot SQLite，支持冲突预览、排除异常行、自动备份和撤销 |
| 图片模板与截图浏览器 | 导入 ZIP 模板、编辑草稿、预览出图、发布和回滚；按需下载 `ChromeHeadlessShell`（带进度、可取消、自动测通） |
| 插件与远程动作 | 管理 JS 插件授权与启停，向在线节点下发动作（超时结果未知时会提醒人工确认，不自动重发） |
| 定时任务、事件流与日志 | 查看调度计划和手动试跑，记录脱敏后的本地轮转日志 |

## Core 启动与退出

配置、数据库、`secrets/`、插件和日志都存放在 `ShitBotUltra.Desktop.exe` 同级目录。

Core 启动后会写入 `run/instance.json`。桌面端核对进程确实存活后再接入。启动自带后台时，`Compact` 版调用 `tools/core-host/sbu.exe`，`Standalone` 版直接从主 EXE 内部启动（文件夹里不会有单独的 `sbu.exe`）。

最小化到托盘后窗口隐藏，Core 继续在后台运行；从托盘右键退出时，先发 `Ctrl+C` 让 Core 正常保存数据，超时才结束进程树。如果连接的是外部独立运行或远程的 Core，退出桌面端不会关掉对方的进程。

重连、切换地址或改密时会取消旧会话的在途请求与事件订阅，避免旧响应覆盖新界面。

## 桌面端自更新

桌面端更新与 Core 更新相互独立。检查 `ShitBot-Team/ShitBotUltra-Desktop` 正式 Release 时按架构（`x64` / `arm64`）和版本类型（`compact` / `standalone`）匹配唯一安装包，核对压缩包 SHA-256 及包内 `bundle-manifest.json` 里每个文件的大小和校验值。确认安装并退出后，更新助手只替换程序本身的文件并保留备份，不影响你的配置、数据库、`secrets/` 和插件。
