# ADR-0008: 有界背压、取消超时语义与跨平台密钥存储加固

**Status**: Accepted  
**Date**: 2026-11-28  
**Refines**: ADR-0003, ADR-0007

## Context

在 v0.1 完成后进行的全面审计（`docs/PROJECT-STATUS-2026-08.md`）识别出三项涉及核心契约的技术债：

1. **R5（无背压与 CSV 全量物化）**：ADR-0003 将每条边设为无界 `Channel<object?>`，并明确将有界容量策略留到后续评估。上游高速生产（如 `ForeachNode`）对接慢速下游时内存无上限；同时 `CsvDataSourceNode` 在写出前将整文件读入内存 `List`，与流式目标不一致。
2. **R6（取消与上游空完成语义薄弱）**：`WorkflowScheduler` 仅提供协作取消传递，既无单节点超时预算，也无对不响应取消的第三方插件节点的宽限兜底；上游正常完成却未写入已连接端口时，下游 `ReadAsync` 抛出裸 `ChannelClosedException`，缺少节点与端口上下文；此外单节点失败级联取消兄弟节点时，UI 中仍处于 `Running` 的兄弟节点未被重置。
3. **R11（跨平台密钥存储安全与健壮性缺口）**：macOS 写入路径通过命令行参数 `-w <secret>` 传递明文（同机进程列表可见）；Linux 将所有 `exit 1` 视为“项不存在”，掩盖了 D-Bus/Keyring 守护进程不可用错误；`ProcessRunner` 无执行超时，系统弹窗挂起会无限阻塞调用方；`DeleteSecretAsync` 在生产代码中无调用入口，清空密码或丢弃未保存节点会残留孤儿密钥。

同时必须遵守项目硬约束：不破坏 `INode` / `IPort` / 现有 `TypeId` 及 `.ffw` schema v1 的向后兼容性。

## Decision

### 1. 有界 Channel 背压与流式 CSV（修订 ADR-0003）

- 引入 `ExecutionOptions`（默认 `ChannelCapacity = 256`、`NodeTimeout = null`、`CancellationGracePeriod = null`），并保留无参 `ChannelEdgeRouter(Workflow)` / `WorkflowScheduler()` 构造函数以兼容既有调用方。
- `ChannelEdgeRouter` 当 `ChannelCapacity > 0` 时使用 `Channel.CreateBounded<object?>(new BoundedChannelOptions(capacity) { FullMode = BoundedChannelFullMode.Wait, SingleReader = true, SingleWriter = true })`，使 `WriteAsync` 在下游消费滞后时真实阻塞提供背压；当 `ChannelCapacity == null` 时显式回退无界通道。
- `CsvDataSourceNode` 保持 `RowsOutput: IPort<IEnumerable<Dictionary<string, string>>>` 契约和 schema v1 兼容，新增公开的 `ReadRowsStreamAsync(CancellationToken)`（`IAsyncEnumerable<Dictionary<string, string>>` 逐行异步产出），并在 `CsvDataSourceConfig` 增加可选尾字段 `int BatchSize = 0`（默认 `0` 保持全量校验后单批写出的向后兼容；`BatchSize > 0` 时按批边读边写，与有界 Channel 配合实现 O(BatchSize + ChannelCapacity) 内存流式执行）。
- `ForeachNode` 改为通过 `ctx.ReadAllAsync(ItemsInput, ct)` 消费输入流，从而同时兼容单批集合输入与多批流式 CSV 输出。

### 2. 节点超时、上游空完成检测与取消宽限（修订 ADR-0003）

- `ChannelEdgeRouter.ReadAsync<T>` 捕获 `ChannelClosedException`，将其转换为携带下游与上游节点/端口标识的领域异常 `UpstreamCompletedWithoutOutputException`（继承 `ExecutionPortException`）。
- `WorkflowScheduler` 支持 `ExecutionOptions.NodeTimeout`：超时触发 `NodeTimeoutException`（继承 `TimeoutException`），向该节点报告 `Failed`、以该异常完成全部通道、取消兄弟节点并向上抛出 `WorkflowExecutionException(nodeId, timeoutException)`。
- `WorkflowScheduler` 支持可选 `ExecutionOptions.CancellationGracePeriod`：外部取消触发后等待协作退出至多宽限时长；若存在不遵守 `CancellationToken` 的插件节点超时未退出，则完成全部通道、记录 `Trace.TraceWarning` 并抛出 `OperationCanceledException`，防止宿主 UI 无限挂起。同步明确项目规范中的取消语义为“协作式取消 + 引擎级超时/宽限兜底”。
- `MainWindowViewModel.RunAsync` 在捕获 `WorkflowExecutionException` 并标记失败节点后调用 `ResetRunningNodes()`，确保被级联取消的兄弟节点退出 `Running` 高亮。

### 3. 跨平台密钥存储加固与孤儿密钥清理（修订 ADR-0007）

- `ProcessCommand` 增加可选 `Timeout`，`ProcessRunner` 增加默认 `10s` 超时控制；超时后终止子进程树并抛出 `TimeoutException`。
- `MacOsKeychainSecretStore.SetSecretAsync` 改用 `security -i` 交互模式，经标准输入传递 `add-generic-password -a "<id>" -s "FlowForge" -X "<hexUtf8>" -U\n`，彻底消除命令行参数暴露明文密钥的风险；校验退出码与标准错误，并拒绝含控制字符的 `secretId`。
- `LinuxSecretServiceSecretStore` 仅在 `ExitCode == 1` 且 `StandardError` 为空时视作“项不存在”；当 `StandardError` 非空（如 D-Bus / Secret Service 不可用）时抛出 `SecretStoreException`。
- `PropertyPanelViewModel` 记录脱敏后的保存失败异常信息（绝不输出明文密钥），新增 `ClearSecretAsync(propertyName)` 调用 `DeleteSecretAsync` 并清空引用；跟踪当前未保存会话新创建的密钥引用，在 `New`/`Open` 丢弃未保存节点时自动清理孤儿密钥，而绝不误删已保存到磁盘 `.ffw` 的密钥。

## Consequences

- Positive: 默认有界通道与可选分批流式 CSV 控制大文件/高扇出执行内存，不破坏 schema v1 与 `IPort` 强类型契约。
- Positive: 慢节点超时、上游静默不产出与无响应插件取消均有明确引擎行为和可定位的领域异常。
- Positive: macOS 不再通过进程 argv 暴露密钥，Linux 不再吞掉 keyring 故障，外部进程弹窗挂起不再永久冻结 UI，清空/未保存孤儿密钥可被回收。
- Negative: 若工作流图存在自环式或非标准单线程回环等待（已由拓扑排序禁止）或同步消费者死锁，有界容量会更快暴露阻塞问题。
- Trade-offs: `CsvDataSourceConfig.BatchSize` 默认为 `0` 以维持现有“解析校验全通过后再写出”的测试与样例语义；大文件流式场景显式设置 `BatchSize > 0` 启用分批流式输出。macOS/Linux 密钥库适配器的协议格式与错误处理通过单元测试严格校验，真实桌面钥匙串解锁仍需对应平台人工桌面验证。

## Validation

- R5（`3bbda6d`）：`ChannelEdgeRouterTests` 验证容量 1 时的 `WriteAsync` 背压阻塞/消费解锁与阻塞中取消；`CsvDataSourceNodeTests` 验证 `ReadRowsStreamAsync` 逐行流式与 `CSV(BatchSize=2) → Channel(1) → Foreach → Console` 端到端流式消费。
- R6（`39ce9e6`）：`WorkflowSchedulerTests` 与 `ChannelEdgeRouterTests` 验证 `NodeTimeoutException` 超时失败与兄弟节点取消、`UpstreamCompletedWithoutOutputException` 上游空完成检测、`CancellationGracePeriod` 不响应节点宽限取消；`MainWindowViewModelTests` 验证失败后兄弟节点脱离 `Running` 状态。
- R11（`35ae1ed`）：`MacOsKeychainSecretStoreTests`、`LinuxSecretServiceSecretStoreTests`、`SecretStoreContractTests`（含真实子进程 `ProcessRunner` 超时终止测试）和 `ConfigEditorTests` 验证 stdin `-X` 写入、stderr 故障识别、超时保护、密码清除和未保存孤儿密钥清理。全仓 Release 构建 0 警告 0 错误，376/376 测试通过，ViewModels 行覆盖率 97.31%、Core 行覆盖率 88.80%。
