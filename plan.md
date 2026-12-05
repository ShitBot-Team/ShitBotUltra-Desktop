# ShitBotUltra Desktop 计划与实现状态

更新日期：2026-12-05。已完成原生界面美化与可读性优化、无窗口静默拉起本地 Core、`admin123` 默认口令与公网安全改密、WebUI 浏览器一键打开、删除“配置原文”页面、全面弹窗式新建/编辑体验（支持 OneBot v11 / QQ 官方 / Discord 适配器）、扩展数据导入选项、`core-host` 只读配置校验、离线逻辑校验与 Windows Compact / Standalone 编译打包。

## 组件边界

Desktop 采用 C# / .NET 10、WinUI 3 / XAML，通过 Core 管理 API 工作，不复制机器人、数据库或游戏业务。公共协议、身份与配置规则以 [Core](https://github.com/ShitBot-Team/ShitBotUltra) 维护的契约为准。具体源码与使用边界见 [Desktop 实现](docs/desktop-architecture.md)。

## 本轮完成

1. 新设置打开 Desktop 即无窗口静默启动（`WindowsConsoleControl`）或发现本地 Core，核对运行元数据并自动鉴权；本机默认口令 `admin123` 可直接接入并在需要或开放公网时通过 `AdminTokenDialog` 随时改密。
2. 读取 Core 发布的实际 URL / PID / 实例 ID，支持动态端口；工作台支持一键开启并在默认浏览器打开 WebUI；停止、重启及强制停止只针对自己启动的进程。
3. 重写原生工作台、分组导航、卡片布局、明暗主题与易读状态文案，去除开发者向 UUID/底层噪声展示，保留中英文切换与托盘行为。
4. 节点、OneBot v11 / QQ 官方 / Discord 机器人适配器、路由、命令、任务与绑定白名单均改为集中列表 + 原生居中弹窗（`RecordEditorDialog` 与绑定弹窗）创建和编辑，取消不留脏草稿；移除了面向开发者的“配置原文”页面，仅保留折叠的高级分区 JSON 应急入口。
5. 补齐玩家 / 背包槽位查看、绑定与无账号白名单、远程动作、插件授权、模板草稿预览以及可选的 ShitBot 玩家时长 / 历史背包扩展迁移。
6. `tools/core-host` 补齐 `--help`、`--version` 与只读离线 `config validate`（不持有运行锁）；Release 默认下载并校验 Core 最新正式发行，Debug 使用本地源码打包 Compact 目录与 Standalone 单 EXE。
7. 已完成 `ShitBotUltra.Desktop.Checks` 离线逻辑校验与 `core-host` Go 单元测试，并成功产出无错编译打包产物。

## 后续验收与外部依赖

实际 Windows 图形窗口交互、DPI 缩放、托盘驻留、真实 QQ / Discord / 游戏节点 / Chromium 联调以及 Core GitHub Releases 正式发行资产构建仍需维护者在目标环境运行验收；Desktop 自身更新与 Core `/updates` 需待对应 GitHub Releases 发布后联调。

## 公共文档

- [Core 总体规划](https://github.com/ShitBot-Team/ShitBotUltra/blob/main/docs/plan/01-总体规划.md)
- [Core 协议配置与迁移](https://github.com/ShitBot-Team/ShitBotUltra/blob/main/docs/plan/03-协议配置与迁移.md)
- [扩展接口与数据导入](https://github.com/ShitBot-Team/ShitBotUltra/blob/main/docs/plan/06-扩展接口与数据导入.md)
- [公共 AGENTS.md](https://github.com/ShitBot-Team/ShitBotUltra/blob/main/AGENTS.md) 与 [贡献指南](https://github.com/ShitBot-Team/ShitBotUltra/blob/main/CONTRIBUTING.md)

遵守本仓库 [AGPL-3.0-only LICENSE](LICENSE)。补丁由维护者自行应用与提交，本轮未创建提交、推送或 PR。
