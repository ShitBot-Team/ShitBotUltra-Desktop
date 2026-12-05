# Desktop 实现与边界

更新日期：2026-12-05。本轮提供源码和补丁，只完成源码、语法、XAML、配置契约与补丁应用检查；未编译、测试、运行 Desktop / Core 或进行 Windows 联调。

## 技术与界面

Desktop 使用 C# / .NET 10、WinUI 3 / XAML，根命名空间为 `shitbotteam.ultra.desktop`。固定依赖为 Microsoft.WindowsAppSDK 2.7.0、CommunityToolkit.Mvvm 8.4.2 和 Microsoft.Extensions.DependencyInjection 10.0.0，不引入 WebView、外部图标或字体库。

原生界面采用分组导航、顶栏连接状态、卡片式工作台和明暗主题。玩家、绑定、节点动作与各扩展管理均使用 Core API；界面不直写业务数据库，也不另建机器人连接。

| 范围 | 当前源码功能 |
| --- | --- |
| 工作台 / 连接 | 真实 Core、玩家、节点与机器人状态，快捷入口，WebUI 会话开关 |
| 连接与路由配置 | 节点、OneBot / QQ 官方专用字段、观测会话填入路由、命令、任务、绑定与渲染表单 |
| 玩家与数据 | 按运行网络分页读取玩家、背包快照与导出；绑定和无账号白名单增删 |
| 远程动作 | 在线节点、平台能力及运行配置允许动作的交集，结果未知时不自动重发 |
| 插件 / 模板 / 导入 | 本地 ZIP、可视化授权、文件与样式草稿、图片预览、冲突排除及导入提交 / 撤销 |
| 任务 / 更新 | 任务历史与手动运行幂等性，Core 宿主更新状态，Desktop 独立更新下载与安装交接 |
| 本机设置 | 语言、主题切换、托盘、日志、自动连接及高级外部附加 |

页面实现 `IDraftPage.HasUnsavedChanges`。窗口缓存已打开页面，切换页面保留会话内草稿，退出和更新前检查全部已打开页面的草稿。配置源编辑仍使用 Core ETag；冲突或会话变更后保留草稿，不自动把旧数据写入新连接。

## 启动与连接

新设置默认自动启动并登录本地 Core，无需先点启动再点连接。配置目录仍是用户启动的 EXE 所在目录，保留 `desktop.settings.json`、`logs` 及既有 Core 数据位置；不迁移或删除 AppData 数据。

1. Core 持有自己的 `run/core.lock`，就绪后原子发布 `run/instance.json`。
2. Desktop 读取该文件中的 PID、实例标识、实际监听 URL 与启动时间，核对本地进程及时间。自己新启动的进程还必须匹配其 PID；动态端口直接采用发布的地址。
3. 凭据仅从本配置目录的 `http.admin_token` 所指向的 `file:` 或 `env:` 引用读取。支持生成式 YAML / JSON 中直接填写的引用；复杂 YAML 锚点、合并或行内映射明确转为高级手动凭据入口，不猜测另一个令牌。
4. 鉴权后的 `/status` 必须返回正确 Core 组件、API / Bridge 版本及与本地运行信息匹配的实例 ID，随后读取摘要并启动 SSE。

仅凭端口返回 401 / 403 / 5xx 不足以认定实例身份，也不会因此向任意本机服务发送本地凭据。外部或远程 Core 需在高级设置明确输入地址和令牌；非本机地址必须 HTTPS。

旧设置中的 `StartCoreOnLaunch: false` 会保留，不启动新进程；若同一配置目录已有经过核对的本地 Core，则仍可直接登录它。

## 生命周期与请求会话

Desktop 区分自己启动与附加的进程，只提供对自有进程的优雅停止、重启和明确强制停止。取消或启动超时会收回本次尚未完成启动的自有进程；不会终止附加实例。正常关闭 Desktop 保持原有 Core 继续运行；更新安装前会优雅停止本次 Desktop 管理的 Core，失败则不交接更新。

每次连接 / 断开增加会话代号并取消旧会话在途请求，配置原文与管理表单同时校验读取时的会话和 revision。HTTP 取消不代表平台或游戏动作未执行，副作用失败后仍需先确认结果。

SSE 使用认证 header、最后事件 ID 和有界历史；握手与空闲读取均有超时，断线退避重连。旧会话 runner 不加入新连接，节点、绑定和玩家等事件合并刷新运行摘要。Desktop 活动日志只保留生命周期与事件类型 / ID，不保存聊天正文、绑定验证码或管理员令牌。

## 打包与版本

默认 `Release + Compact` 下载 Core 仓库最新正式 Release 中匹配架构的已编译宿主，核对 SHA-256；不调用 Git / Go，不在缺少发行资产时自动回退源码构建。只有 Debug 显式取最新 Core 源码并编译本仓库的薄宿主。普通 Windows IDE / dotnet 构建遵循相同规则，设计时构建跳过准备。

Compact 是 framework-dependent 完整目录 ZIP，目标机器需安装对应 .NET 与 Windows App Runtime；Standalone 是压缩自包含单 EXE及其发行 ZIP。WinUI 的 framework-dependent 版本不能只分发单个 EXE。未测量具体体积，也未盲目启用 WinUI 的 Trim 或 AOT。详细命令、Core 发布资产契约及当前发行限制见 [Windows 打包说明](windows-package.md)。

## Desktop 自身更新

Desktop 更新与 Core `/updates` 宿主接口分开。仅从 Desktop 仓库最新正式 Release 选择当前架构、当前发布模式的唯一 ZIP，核对包 SHA-256、manifest 版本与每个发布文件的大小 / 摘要。ZIP 路径、数量、展开大小、链接与精确清单受限。

暂存和安装是两个显式操作。用户确认退出后，窗口检查草稿并停止自有 Core；安装 helper 就绪后 Desktop 才退出。helper 核对原进程 PID / 启动时间并等待退出，重新核对暂存文件，只替应用发布清单中的文件，保留备份，失败逐项回退。Compact 更新包含 DLL、依赖和 PRI；Standalone 更新保持固定 EXE 名称。配置、数据库、secrets、logs、插件数据等目录不属于发布载荷。

安装交接不等于已完成运行验收。外部附加 Core 不由 Desktop 停止或更新；若其锁定程序文件，安装会失败并回退，不强杀该进程。日志 / 结果保留在本机更新暂存目录供排障，不宣称已自动验证新版本的所有功能。

## 保留的边界

离线配置写入仍不开放：Core 的跨语言排他锁与只读配置验证契约尚未提供，不能以管理端口不可达推断目录可写。通过自动启动 Core 和在线配置事务完成普通管理流程。

本轮不提供 Chromium 安装器、系统快捷方式或系统级卸载器，也不修改 CLI、Minecraft、MC API 等其他仓库。Core、QQ 官方权限、Windows / ARM64、渲染效果、运行时前置要求及更新回退仍需维护者实际验证。
