# Changelog

所有重要变更都会记录在此文件中。

格式参考 [Keep a Changelog](https://keepachangelog.com/zh-CN/1.1.0/)，提交信息遵循 Conventional Commits。

## [Unreleased]

### Added

- 新增无需密钥的 `csv-stream.ffw` 订单示例，支持 F5 运行、逐节点计时、可复制输出、失败节点定位和历史结果提示。
- 新增节点分组搜索、双击与回车投放、适应画布、节点定位、端口信息，以及新建、打开、重置示例和退出时的未保存确认。
- 增加独立桌面验收程序，检查实际窗口的输入命中、拖动、连线、搜索、错误恢复和最小布局，支持导出演示关键帧。
- 支持画布节点与连线的选中高亮、`Delete`/`Backspace` 快捷键删除、编辑菜单「删除所选」和画布右键上下文菜单，并将节点添加、连线添加与多选删除完整接入 `CommandHistory` 撤销/重做栈。
- 新增 `--startup-probe` 冷启动耗时探针与 `--load-probe` 100 节点 `.ffw` 完整磁盘加载探针，并在 `docs/perf/` 归档 commit `139cbec` 的 Windows Release 实测 JSON 证据。
- 新增 `NodeCanvas.SceneOperationRenderCount` 与 `PerfSample.RenderedSceneOperations` 追踪节点/连线 `ICustomDrawOperation.Render` 实际执行次数，并在 `PerfRunResult` 中增加中位数、P95、1% low、最小/最大值与标准差统计。
- 在 `eng/verify-viewmodel-coverage.ps1` 与 CI 中新增路径归一化的 `FlowForge.Core` 合并行覆盖率门禁（≥ 85.00%），并补充 `WorkflowScheduler`、`ChannelEdgeRouter`、`PluginLoader` 与序列化迁移分支测试。
- 新增 `docs/releases/v0.1.0-evidence.md` 记录经实测核验的 `v0.1.0` 三平台 GitHub Release 产物与 SHA-256 摘要。
- 接受 ADR-0008：引入 `ExecutionOptions`（默认每边有界容量 256 背压、可选单节点超时 `NodeTimeout` 与取消宽限 `CancellationGracePeriod`）、`NodeTimeoutException`、`UpstreamCompletedWithoutOutputException`、`CsvDataSourceNode.ReadRowsStreamAsync` / 可选分批流式 `BatchSize`，并将 `ForeachNode` 升级为 `ReadAllAsync` 多批流式消费。
- 新增属性面板密码字段清除入口（`ClearSecretAsync` 与编辑器「清除」按钮）及未保存会话孤儿密钥自动清理（保留已保存 `.ffw` 的持久化密钥）。

### Fixed

- 修复画布自身无法接收指针、非默认视口下首次拖动跳位、外部拖放误建节点、节点库缺少控件模板、文件选择按钮被长路径挤出和布尔配置显示空白的问题。
- 修复相对路径依赖启动目录、保存失败可能截断原文件、异步字段提交与保存竞争、运行结束后迟到回调覆盖状态的问题。
- 修复性能模式空状态遮挡场景与退出确认阻止自动结束的问题。无绘制区间与千节点预算失败会返回非零退出码。
- 修复属性面板撤销命令绑定可变 `SelectedNode` 导致的写错节点配置与空引用异常，并在异步保存密钥/选择文件前捕获目标节点。
- 修复新建/打开工作流后 `NodeCanvas` 未对账 `Reset` 前节点订阅及未清空命令历史导致的幽灵节点渲染问题。
- 修复 `WorkflowSerializer.LoadAsync` 未接入 `WorkflowMigrator` 及静默接受缺失/非法 `schemaVersion` 的问题，现显式将缺失版本按 v0 迁移并拒绝非整数或不支持的版本。
- 修复 `WorkflowSchedulerTests` 取消预算测试将 FluentAssertions 冷启动/JIT 耗时计入 200ms 计时窗口的问题，并串行化 Avalonia 控件测试集消除无头静态初始化竞态。
- 修正 Release workflow 归档名称匹配，并支持对既有 tag 手动触发发布流程。
- 修复 `MacOsKeychainSecretStore` 经 `-w` 命令行参数暴露密钥的问题（改走 `security -i` + `-X` 标准输入），修复 `LinuxSecretServiceSecretStore` 将非空 stderr 错误误判为「不存在」的问题，为 `ProcessRunner` 增加默认 10 秒超时与子进程树清理，并修复单节点失败后级联取消的兄弟节点停留在 `Running` 视觉状态的问题。

### Changed

- 根据 ADR-0009 升级到 .NET 11、Avalonia 12 和 ReactiveUI 28，采用集中 NuGet 版本管理与源码生成器，更新 CI、测试工具与插件夹具构建。
- 将文档会话、画布映射、运行进度和结果展示从根 ViewModel 拆分出来。示例与普通工作流共用运行入口，OpenAI 与 DeepSeek 共用 Chat Completions 请求、超时和重试逻辑。
- 重新组织三栏编辑器，应用名与文件名只在系统标题栏显示。Windows 采用 Skia 软件渲染，发布包使用 ReadyToRun 并排除 PDB。
- 为 `.github/workflows/release.yml` 增加三平台构建与测试前置门禁（`verify` job）、90 天产物留存与 `SHA256SUMS.txt` 校验和自动生成；为 `.github/workflows/ci.yml` 增加并发取消、超时上限与三平台 `.trx` 90 天留存。
- 新增 `eng/run-perf-sample.ps1` 并在 README 与性能报告中补全 `FLOWFORGE_PERF_CPU`、`FLOWFORGE_PERF_GPU`、`DOTNET_SDK_VERSION` 和 `--commit` 元数据注入说明。
- 在 README、性能报告与 ADR-0006 中补充 `7764672` 对应 `main` 侧等价提交 `86b9068` 的说明、三代采样 13% FPS 差异原因（`4b6dc45` 有界平移修复），并同步修正 `AGENTS.md`/`CLAUDE.md` 中 `ADR-0003` 的文件名引用。

## [0.1.0] - 2026-08-05

### Added

- 初始化 FlowForge 仓库骨架、解决方案结构与测试项目。
- 完成 Stage 1 骨架：Avalonia 应用壳、DI 与 ReactiveUI 集成、三栏主窗口、静态自绘画布节点、CI、Roslyn 分析和 ADR-0001/0002。
- 完成 Stage 2 节点与连线 UI：节点/端口/连线 ViewModel、节点模板、Toolbox 投放、节点拖动、多选、端口拖拽连线、类型兼容校验和贝塞尔连线渲染。
- 扩展 App 层无头单元测试，覆盖 CanvasViewModel、NodeViewModel、PortViewModel、EdgeViewModel、ToolboxViewModel 与贝塞尔几何。
- 完成 Stage 3 执行引擎：受控 Workflow 聚合、稳定 Kahn 拓扑排序、每边独立 Channel 路由、流式并发调度、异常传播与 200ms 协作取消。
- 新增 CSV/文本数据源、JSON 解析、文本拼接和控制台输出节点，控制台节点支持完整输入流与结构化 JSON 输出。
- 添加 Run/Stop 命令、节点 idle/running/success/failed 四态高亮，以及预置 CSV→Console 桌面执行入口。
- 新增 `samples/csv-to-console.ffw`、真实 CSV 数据和端到端集成测试，并接受 ADR-0003 Channel 执行契约。
- 完成 Stage 4：跨平台密钥存储、OpenAI/DeepSeek 节点、`.ffw` schema v1 与迁移、文件菜单、撤销重做和 CSV 摘要集成样例。
- 完成 Stage 5 画布性能基础：world/view 视口导航、自适应网格、节点与贝塞尔边剔除、按节点/边拆分的 retained draw operation，以及确定性的 100/250/500/1000 节点 dev/perf 场景。
- 新增 BenchmarkDotNet 0.15.8 的拓扑排序与 WorkflowScheduler/Channel 基准、FPS HUD、真实 Release JSON 采样和 Chart.js 4.5.1 性能报告。
- 新增 Foreach、Regex Extract、File Writer 节点；NodeRegistry、PortFactory、ConfigField 属性面板和六类编辑器；Password 配置继续只保存稳定 secret reference。
- 新增显式 `INodePlugin` 注册、可卸载依赖隔离加载器、示例插件和 App 的 `plugins` 目录扫描；失败插件形成诊断但不阻断其他插件。
- 当前性能报告中的 FPS/WorkingSet64 来自真实窗口；ADR-0004 记录 Avalonia 11.2.3 的公开 `SceneInvalidated` root 级通知边界。当前可复现证据是 retained operation 的无头测试和真实性能采样，仓库尚未提交 renderer smoke 的 dirty tracker 原始输出。
- 完成 Stage 6 收尾文档：重写 README，补齐架构、节点协议、工作流 schema 和 ADR-0006。
- 新增真实 Avalonia 窗口的 30 秒 GIF/MP4 演示、日志提取分类样例及端到端集成测试。
- 新增 Windows/macOS/Linux 构建矩阵、tag Release 流程、Issue 模板和 PR 模板。
- 归档最终 commit `7764672`（`main` 侧等价提交 `86b9068`）的 100/250/500/1000 节点 Release 性能 JSON 与 1000 节点截图；四档平均 FPS 和 WorkingSet64 均通过门禁。
