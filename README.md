<p align="center">
  <img src="docs/assets/flowforge-demo.gif" alt="FlowForge 30 秒画布演示" width="800">
</p>

<p align="center">
  <img src="docs/assets/flowforge-studio-light.png" alt="FlowForge Studio 浅色工作台" width="1200">
</p>

# FlowForge

FlowForge 是一款面向本地执行的节点式可视化 AI 工作流编辑器：在 Avalonia 自绘点阵画布上拖拽节点、连接强类型数据端口，再沿 DAG 流式运行工作流。

- **现代双主题工作台**：内置 `ThemeDictionaries` 语义 Token 体系，默认清爽浅色工作台并支持顶栏一键切换深色模式；节点库、画布卡片与属性检查器共享五类节点配色与矢量图标。
- **可控流式执行引擎**：通过统一的 `NodeRegistry`、强类型端口、有界容量 `Channel` 背压、协作式取消与超时保护实现可观察的本地流式执行。
- **高性能自绘画布**：采用 world/view 视口变换、节点与连线视口剔除、缓存点阵网格及 retained draw operation 支撑 1000 节点压力场景。

## 界面一览（浅色 / 深色双主题）

| 浅色工作台（默认） | 深色工作室（顶栏一键切换） |
| --- | --- |
| <img src="docs/assets/flowforge-studio-light.png" alt="FlowForge 浅色主题" width="580"> | <img src="docs/assets/flowforge-studio-dark.png" alt="FlowForge 深色主题" width="580"> |

GIF 演示展示真实 Avalonia 窗口中的压力画布与视口移动，也可下载[30 秒 MP4 视频演示](docs/assets/flowforge-demo.mp4)；1000 节点性能 HUD 快照见[`docs/assets/flowforge-screenshot.png`](docs/assets/flowforge-screenshot.png)。完整架构见[架构总览](docs/architecture.md)，节点扩展规则见[节点协议](docs/node-protocol.md)。

## 已实现能力

- **双主题桌面工作台**：顶部集成品牌标识、文件/编辑菜单、撤销/重做/删除快捷栏、当前文档与实时运行状态胶囊、`浅色 / 深色` 一键切换及运行控制；未选中节点与空画布均提供引导态卡片。
- **节点库检索与分类**：支持按名称/类型实时搜索及分类胶囊筛选（`全部 / 数据源 / 转换 / LLM / 输出 / 扩展`），每张模板卡片展示分类矢量图标、稳定 `TypeId` 与端口数量摘要。
- **全幅点阵自绘画布**：支持节点投放、拖动、多选、连线选中高亮、端口悬停反馈与类型兼容校验、带柔和光晕与流向箭头的贝塞尔连线、0.25x–4x 缩放、悬浮缩放/复位工具栏、空格/中键平移、`Delete`/`Backspace` 与右键上下文菜单可撤销删除。
- **流式 DAG 执行引擎**：Core 层提供 `Workflow` 聚合、Kahn 拓扑排序、每边独立有界 `Channel` 背压调度、可选单节点超时、空输入端口检测、协作式取消与失败传播。
- **内置节点与插件隔离**：内置 CSV（支持流式读取）/文本数据源、JSON 解析、文本拼接、遍历、正则提取、文件写入、控制台输出、OpenAI 与 DeepSeek 节点；插件显式实现 `INodePlugin`，由可卸载 `AssemblyLoadContext` 隔离依赖，坏插件仅产出诊断而不阻断启动。
- **持久化与撤销重做**：`.ffw` schema v1 保存节点位置、稳定类型标识、配置与连线，加载路径自动接入 `WorkflowMigrator` 完成 v0→v1 升级；节点/连线的增删、移动与属性修改统一纳入 `CommandHistory`（`Ctrl+Z` / `Ctrl+Y` / `Ctrl+Shift+Z`）。
- **属性检查器与密钥安全**：属性面板展示选中节点的分类摘要、执行状态徽章、输入/输出端口类型标签，并依据 `[ConfigField]` 自动生成六类编辑器；API Key 仅保存不透明 `apiKeySecretId` 引用，支持一键清除密钥与未保存会话孤儿密钥清理（Windows DPAPI / macOS Keychain / Linux Secret Service）。

## 架构

```mermaid
flowchart LR
    View["View\nAvalonia 双主题工作台与自绘画布"]
    ViewModel["ViewModel\nReactiveUI 状态、命令与选择"]
    Core["Core\n图模型、节点、Channel 执行与序列化"]
    Storage["本地文件与系统密钥服务"]
    Plugins["插件 DLL\nINodePlugin"]

    View --> ViewModel
    ViewModel --> Core
    Core --> Storage
    Plugins --> Core
```

## 快速开始

```powershell
dotnet restore
dotnet run --project src/FlowForge.App/FlowForge.App.csproj
dotnet test FlowForge.sln --configuration Release
```

运行应用不需要云端服务。若使用 LLM 节点，请通过属性面板密码编辑器写入当前操作系统的密钥存储（或在节点配置中填写不透明的 `apiKeySecretId`）；不要把明文 API Key 写进 `.ffw` 或提交到仓库。

## 示例工作流

- [`samples/csv-to-console.ffw`](samples/csv-to-console.ffw)：读取仓库内 CSV 后流式输出到控制台。
- [`samples/csv-summarize-with-llm.ffw`](samples/csv-summarize-with-llm.ffw)：读取提示文件，调用 OpenAI 节点生成摘要，再输出到控制台。该样例不包含明文 API Key。
- [`samples/log-extract-classify.ffw`](samples/log-extract-classify.ffw)：读取日志、提取结构化字段、拼接分类提示并输出结果。

更多字段与迁移规则见[工作流 schema 规范](docs/workflow-schema.md)。

## 性能证据

Release 实窗测量使用固定窗口 1200 × 760、seed `20260803`、每档 5 秒预热、随后 30 秒自动平移和每秒一个实际 Render 样本。下表是最终 commit `7764672`（`stage/6-polish-and-release` 采样提交，对应 `main` 侧内容一致的 rebase 等价提交 `86b9068`）的真实窗口证据，原始 JSON 与环境信息见[性能报告](docs/perf/fps-vs-node-count.html)：

| 节点数 | 平均 FPS | 中位数 / P95 / 1% low | 峰值 WorkingSet64 |
|--------|---------:|----------------------:|------------------:|
| 100 | 57.968 | 58.679 / 60.929 / 53.241 | 283,795,456 bytes |
| 250 | 59.904 | 60.211 / 66.623 / 54.597 | 294,084,608 bytes |
| 500 | 56.667 | 56.954 / 59.927 / 50.543 | 291,090,432 bytes |
| 1000 | 59.931 | 59.946 / 63.886 / 54.516 | 299,520,000 bytes |

Windows Release 冷启动与 100 节点 `.ffw` 完整磁盘加载实测（commit `139cbec`）：

| 预算项 | 目标 | 实测结果 | 原始 JSON |
| --- | ---: | --- | --- |
| 冷启动到窗口可交互 | < 1500 ms | 初始化 `865.87 ms` / 窗口 `Opened` `1029.78 ms` | [`docs/perf/startup-139cbec.json`](docs/perf/startup-139cbec.json) |
| 100 节点 `.ffw` 完整加载 | < 200 ms | 冷加载 `26.59 ms` / 10 次中位数 `3.07 ms` | [`docs/perf/load-100-139cbec.json`](docs/perf/load-100-139cbec.json) |

性能场景入口（按 [ADR-0006](docs/decisions/0006-performance-budget.md) 规则，性能 JSON 必须记录完整的提交号与 CPU/GPU/SDK 环境元数据；若缺少 `FLOWFORGE_PERF_CPU`、`FLOWFORGE_PERF_GPU`、`DOTNET_SDK_VERSION` 或 `--commit`，产物中的对应字段会回落为 `unknown` 并只能标记为未验证）：

```powershell
# 推荐：自动探测 commit、CPU、GPU 与 .NET SDK 元数据后运行真实窗口采样
.\eng\run-perf-sample.ps1 -Nodes 100,250,500,1000 -CaptureScreenshot

# 或手动显式注入环境变量后直接调用应用
$env:FLOWFORGE_PERF_CPU = (Get-CimInstance Win32_Processor | Select-Object -ExpandProperty Name -First 1).Trim()
$env:FLOWFORGE_PERF_GPU = ((Get-CimInstance Win32_VideoController | ForEach-Object { $_.Name.Trim() }) -join '; ')
$env:DOTNET_SDK_VERSION = (dotnet --version).Trim()
$commit = (git rev-parse --short HEAD).Trim()
dotnet run --project src/FlowForge.App/FlowForge.App.csproj --configuration Release -- --perf --nodes 1000 --commit $commit --output "artifacts/perf/fps-1000-$commit.json"
# 冷启动与 100 节点工作流加载探针
dotnet run --project src/FlowForge.App/FlowForge.App.csproj --configuration Release --no-build -- --startup-probe --commit $commit --output "artifacts/perf/startup-$commit.json"
dotnet run --project src/FlowForge.App/FlowForge.App.csproj --configuration Release --no-build -- --load-probe --nodes 100 --iterations 10 --commit $commit --output "artifacts/perf/load-100-$commit.json"
```

三代 1000 节点采样 13% FPS 差异原因（`4b6dc45` 有界平移修复）及背景/场景绘制计数边界见 [ADR-0006](docs/decisions/0006-performance-budget.md)。LLM 节点本地首次响应延迟与 macOS/Linux 真实 GUI 窗口启动不在本 README 中冒充已验证指标。

## 关键技术决策

- [ADR-0001：选用 Avalonia 构建桌面端](docs/decisions/0001-use-avalonia.md)
- [ADR-0002：选用 ReactiveUI 作为 MVVM 基础](docs/decisions/0002-reactiveui-over-toolkit-mvvm.md)
- [ADR-0003：Channel 执行契约](docs/decisions/0003-core-execution-contracts.md)
- [ADR-0004：视口导航、虚拟化与增量绘制](docs/decisions/0004-viewport-virtualization.md)
- [ADR-0005：插件加载隔离与节点注册](docs/decisions/0005-plugin-loading-isolation.md)
- [ADR-0006：性能预算策略](docs/decisions/0006-performance-budget.md)
- [ADR-0007：持久化与安全契约](docs/decisions/0007-stage4-persistence-and-security-contracts.md)
- [ADR-0008：有界背压、取消超时与密钥存储加固](docs/decisions/0008-backpressure-cancellation-and-secret-hardening.md)
- [v0.1.0 三平台发布证据清单](docs/releases/v0.1.0-evidence.md)

## 路线图

- v0.2：补充更多数据源与转换节点，完善执行检查器、失败节点重试策略和可导出的运行日志。
- v0.3：完善插件开发模板、工作流调试体验和更细粒度的跨平台发布验证。

## What I learned

第一，Channel 流式调度的难点不在于启动并发任务，而在于定义每条边的完成、失败和取消语义。把边做成独立 Channel，并让调度器统一完成输出和传播异常，才能让上游持续产出时下游立即消费，同时避免节点之间共享不可见状态。这也让我把完成、失败和取消传播固化成可测试的协议，而不是散落在每个节点里。

第二，Avalonia 自绘画布的性能不能只靠一次性绘制优化。统一 world/view 坐标、用几何 bounds 做节点和连线剔除，再把可见对象拆成可复用的 retained operation，才能让视口移动、节点移动和资源释放拥有可测试的边界。Stage 6 的性能复核进一步确认，性能结论最终仍必须来自真实 Release 窗口，而不是无头测试里的伪 FPS。

第三，插件机制需要同时解决扩展性和类型身份问题。显式 `INodePlugin`、统一 `NodeRegistry`、Default context 中共享 Core 契约，以及失败插件的结构化诊断，让插件可以被加载、验证、卸载，而不会把任意反射类型或坏依赖带进主应用。

## 协议

MIT
