# ADR-0006: 性能预算与证据门禁

**Status**: Accepted  
**Date**: 2026-08-05

## Context

FlowForge 是面向作品集展示的桌面应用。性能目标不能只依靠主观感受，也不能用无头单元测试伪造 GUI 帧率。Stage 5 已经引入了 world/view 视口、节点和连线剔除、retained operation、确定性压力场景和 FPS HUD；Stage 6 需要把这些指标固化为可复查的预算和发布门禁。

## Decision

采用以下 v0.1 性能预算：

| 指标 | 预算 | 测量口径 |
| --- | ---: | --- |
| 冷启动到主窗口可交互 | < 1.5 s | Release 应用在 `App.OnFrameworkInitializationCompleted` 的 Stopwatch。 |
| 1000 节点画布平移 | ≥ 55 FPS | 真实 Release Avalonia 窗口，固定窗口尺寸、确定性场景、实际 `NodeCanvas.Render` 计数。 |
| 100 节点工作流加载 | < 200 ms | 从文件读取、迁移、NodeRegistry 创建和边校验的完整路径。 |
| 1000 节点空闲内存 | < 300 MB | 真实进程 `Process.WorkingSet64` 峰值；不使用托管堆估算替代。 |
| LLM 节点首次响应 | < 500 ms（不含网络） | 节点内部 Stopwatch；网络等待单独记录，不把网络延迟混入本地预算。 |

预算的测量与代码版本、运行时、RID、窗口尺寸、节点数、seed 和采样参数一起保存。100/250/500/1000 节点性能场景使用相同窗口、seed `20260803`、每档 5 秒预热、随后 30 秒自动平移、每秒一个样本；原始 JSON 是性能结论的主证据，HTML/PNG 是可读摘要。

## 证据规则

1. 真实 Release 窗口采样优先于无头模拟；无头测试只验证剔除、bounds、operation 生命周期和统计逻辑。
2. `SceneInvalidated` 的 root 级通知、`PushClip`、待处理矩形或 `LastDirtyRect` 不能单独证明 Avalonia renderer 只重绘局部区域。
3. 性能报告必须保留原始样本、环境信息和被测 commit；缺少其中任意一项时只能标记为未验证。
4. 本机一次成功运行不代表所有平台 GUI 启动已验证；跨平台构建和跨平台 GUI 启动分别报告。
5. 任何 PR 使预算指标退化超过 10% 时，必须先优化或记录新的 ADR 决策，再进入发布流程。

## Consequences

- Positive: 画布性能和发布质量有明确、可重复和可审查的目标；性能结论可以追溯到真实窗口和原始 JSON。
- Positive: 明确区分代码行为测试、渲染器证据和平台发布证据，减少过度解读。
- Negative: 真实窗口采样受操作系统、GPU、窗口管理器和当前负载影响，需要保存环境信息并谨慎比较。
- Negative: 启动、加载和 LLM 本地延迟需要额外的测量入口，不能从 FPS 采样推导。
- Trade-offs: v0.1 采用固定场景和固定 seed 换取可比较性；后续若支持更多硬件或动态场景，应扩展报告格式而不是覆盖旧证据。

## Validation

1. **1000 节点画布平移 FPS 与内存**（commit `7764672`，`stage/6-polish-and-release` 采样提交，对应 `main` 侧树内容一致的 rebase 等价提交 `86b9068`）：1000 节点平均 FPS `59.931`（中位数 `59.946`、P95 `63.886`、1% low `54.516`）、峰值 `WorkingSet64` `299,520,000` bytes；100/250/500/1000 四档原始数据见 [`docs/perf/fps-vs-node-count.html`](../perf/fps-vs-node-count.html)。
2. **三代采样 13% FPS 差异说明（`75d670d` `68.997` → `b0005bf` `68.216` → `7764672` `59.931`）**：git 历史表明，`b0005bf` 之后的 `4b6dc45`（`fix(perf): keep stress nodes inside viewport`）将自动平移由无边界单向漂移改为按场景 `WorldBounds` 往返边界限制，且 `00e5e23` 修正了 retained visual 的真实 world 坐标布局。早期两代在采样后期视口漂出节点区域导致可见图元趋近 0 而抬高了 FPS；第三代始终保持视口内有可见节点，因此 `59.931` 是更保守、更贴近真实交互的基线，而非渲染退化。
3. **FPS 采样口径与指标升级**：`NodeCanvas.RenderFrameCount` 统计背景层 Render 且受 8ms 平移节拍自限速，不能单独解读为渲染余量。自 commit `139cbec` 起，采样器同时记录节点/连线 `ICustomDrawOperation.Render` 实际执行次数（`renderedSceneOperations`），并在 `PerfRunResult` 中输出中位数、P95、1% low 与标准差。
4. **冷启动与 100 节点工作流加载**（Windows Release 实机实测，commit `139cbec`）：
   - 冷启动探针（`--startup-probe`，[`docs/perf/startup-139cbec.json`](../perf/startup-139cbec.json)）：`App.OnFrameworkInitializationCompleted` 耗时 `865.87 ms`，真实 1200×760 窗口 `Opened` 可交互耗时 `1029.78 ms`（预算 `< 1500 ms` 通过，`WorkingSet64` `129,097,728` bytes）。
   - 100 节点 `.ffw` 完整磁盘加载探针（`--load-probe`，[`docs/perf/load-100-139cbec.json`](../perf/load-100-139cbec.json)，100 节点 + 99 条强类型边，含磁盘读取、`WorkflowMigrator`、`NodeRegistry` 构造与边校验）：冷加载 `26.59 ms`，10 次稳态中位数 `3.07 ms`（最大 `3.79 ms`，预算 `< 200 ms` 通过）。
5. **未验证边界**：LLM 节点本地首次响应延迟与 macOS/Linux 真实 GUI 窗口启动仍未完成真机采样，继续标记为未验证。

## 2026-12-27 预览版的 Windows 渲染取舍

升级到 Avalonia 12 与 .NET 11 后，Windows 默认图形后端的一次千节点预览测试峰值工作集超过 300 MB。视口同步改为复用矩阵与可见 ID 集合，正式连线不再订阅仅草稿需要的端点变化。Windows 采用 Skia 软件渲染，Windows 发布包启用 ReadyToRun，其他平台保持框架默认渲染选择。

在测试机上，软件渲染降低了工作集，也牺牲了一部分峰值吞吐量。该取舍针对当前二维编辑器，需要在高分屏与其他 CPU 上继续复测。采样期间如有完整区间没有绘制、节点和连线操作总数为零，或千节点场景未同时满足两项预算，程序写出原始数据并返回非零退出码。详见[本地预览版记录](../perf/desktop-preview.md)。
