# FlowForge 架构总览

FlowForge 是一个本地桌面应用。Avalonia View 负责交互和绘制，ReactiveUI ViewModel 负责可观察状态与命令，`FlowForge.Core` 负责工作流领域模型、节点协议、执行引擎、序列化和插件契约。文件系统与系统密钥服务属于应用边界适配器，不进入 Core 的 UI 依赖。

## 整体分层

```mermaid
flowchart TB
    subgraph View[View 层]
        MainWindow[MainWindow]
        Canvas[NodeCanvas\n自绘网格、节点、连线]
        Panels[NodeLibraryView / PropertyPanelView]
    end

    subgraph ViewModel[ViewModel 层]
        MainVM[MainWindowViewModel]
        CanvasVM[CanvasViewModel]
        Inspector[RunInspectorViewModel]
        NodeVM[NodeViewModel / EdgeViewModel / PortViewModel]
        Commands[命令、撤销与重做]
    end

    subgraph Application[应用服务]
        Documents[WorkflowDocumentSession]
        Mapper[WorkflowCanvasMapper]
        Runner[WorkflowRunner]
        Output[RunProgress / RunOutputWriter]
    end

    subgraph Core[Core 层]
        Graph[Workflow / Node / Port / Edge]
        Execution[WorkflowScheduler / ChannelEdgeRouter]
        Nodes[内置节点与 INode 协议]
        Serialization[WorkflowDocument / schema v1 / 迁移]
        Registry[NodeRegistry / NodeDefinition]
        Plugin[INodePlugin / PluginLoader]
    end

    subgraph Boundary[本地边界]
        Files[.ffw 与本地数据文件]
        Secrets[DPAPI / Keychain / Secret Service]
        PluginFiles[plugins/*.dll]
    end

    MainWindow --> MainVM
    Canvas --> CanvasVM
    Panels --> MainVM
    MainVM --> CanvasVM
    MainVM --> Documents
    MainVM --> Inspector
    Documents --> Mapper
    Documents --> Serialization
    Inspector --> Mapper
    Inspector --> Runner
    Output --> Inspector
    Runner --> Execution
    Execution --> Output
    Mapper --> Graph
    CanvasVM --> NodeVM
    Commands --> CanvasVM
    NodeVM --> Graph
    Registry --> Nodes
    Plugin --> Registry
    Serialization --> Files
    Plugin --> PluginFiles
    Nodes --> Secrets
```

### View 层

`MainWindow` 组合节点库、画布、运行结果与属性面板。窗口标题只在系统标题栏显示。`NodeCanvas` 继承 Avalonia `Panel`，自身以透明背景接收指针，背景层绘制点阵与草稿连线，场景层承载当前可见节点和连线。节点位置存为世界坐标。拖动时先在视口坐标中求差，再按比例转换一次，平移和缩放都不会改变保存位置。

整份文档替换时，节点与连线集合各发送一次 `Reset`。视口移动时复用变换矩阵和可见对象集合，只有进入、离开视口或位置改变的对象需要调整布局。开发者 HUD 的 FPS 统计来自背景层 `Render` 调用，不能直接解释为显示器实际呈现帧率。

View 不直接创建 Core 节点，也不直接写 `.ffw`。交互通过绑定命令和 ViewModel 暴露的状态完成，这样 ViewModel 测试不需要 UI 线程。

### ViewModel 层

- `MainWindowViewModel` 协调文件命令、运行和停止，避免文档切换与执行重叠。命令通知由 Avalonia 同步上下文调度。
- `CanvasViewModel` 管理节点、连线、选择与编辑命令。`CanvasViewport` 单独保存视口。
- `NodeViewModel`、`PortViewModel`、`EdgeViewModel` 将 Core 节点协议映射到画布可观察状态。
- `CommandHistory` 为每次编辑分配独立版本号。撤销、重做可以回到原保存点，同一深度上的新分支会得到不同版本。
- `RunInspectorViewModel` 保存最近一次结果、节点耗时和运行版本。画布修改后标示结果已过期，撤销回原版本时重新匹配。

### 应用服务

| 组件 | 职责 | 可验证的边界 |
| --- | --- | --- |
| `WorkflowDocumentSession` | 管理路径、示例副本、保存点及放弃修改确认 | 保存取消或失败时保留当前编辑 |
| `WorkflowCanvasMapper` | 将图与位置映射为文档，为每次执行创建独立的节点实例 | 忽略草稿边，复用 Core 的序列化与端口校验 |
| `WorkflowFiles` | 解析内置文件节点的相对路径，向同目录临时文件写入 | 先完成写入，再替换目标文件 |
| `WorkflowRunner` | 在调度前检查内置节点的输入连接和标为必填的配置 | 配置缺失时定位节点，尚未启动其他节点 |
| `RunProgress` | 对本轮节点按 ID 建立索引，批量派发执行事件 | 结束时处理队列中已有事件，忽略迟到回调 |
| `RunOutputWriter` | 将控制台节点的完整文本转发至标准输出 | 每次运行最多预览 16,384 个 UTF-16 代码单元，不全局重定向控制台 |

### Core 层

Core 保持 Avalonia 无关。`Workflow` 负责节点和边的引用校验、端口方向、类型兼容和单输入连接约束；`TopologicalSorter` 使用稳定的 Kahn 算法检测环；`WorkflowScheduler` 为节点建立并行任务，并使用 `ChannelEdgeRouter` 为每条边提供独立数据通道。

`NodeRegistry` 是节点定义的统一入口。Toolbox 创建、`.ffw` 反序列化、属性面板和运行时都使用同一份 `NodeDefinition`，避免“画布能显示但文件不能加载”这类分裂状态。

OpenAI 和 DeepSeek 节点分别定义端口、配置与目标地址。它们共享 `ChatCompletionClient`，每次重试重新创建请求，授权头只属于该请求。非流式响应在单次 30 秒请求超时范围内缓冲，随后提取首个回答。重试仅覆盖 HTTP 请求异常、408、429 及 5xx 响应，最多重试两次。

## 用户操作与数据流

```mermaid
flowchart LR
    User[用户操作]
    View[View 事件或菜单]
    Command[编辑命令]
    VM[ViewModel 状态]
    Core[Workflow / NodeRegistry]
    Persist[WorkflowSerializer]
    Disk[.ffw 文件]
    Run[WorkflowScheduler]
    Progress[节点状态进度]
    UI[节点状态与控制台反馈]

    User --> View
    View --> Command
    Command --> VM
    VM --> Mapper[WorkflowCanvasMapper]
    Mapper --> Core
    Core --> Persist
    Persist --> Disk
    Mapper --> Check[WorkflowRunner 预检查]
    Check --> Run
    Run --> Progress
    Progress --> UI
    Run --> Writer[RunOutputWriter]
    Writer --> UI
```

编辑流程以 ViewModel 为单一状态入口：例如拖动节点时，画布把指针位移转换成 world 坐标，`CanvasViewModel` 更新节点位置并记录一个移动命令；节点位置变化只刷新相关 retained operation 和关联边。

保存流程先从当前画布构造 `WorkflowDocument`，再由 `WorkflowSerializer` 使用 `System.Text.Json` 写入 UTF-8 `.ffw`。打开流程先升级 schema，再通过 `NodeRegistry` 创建所有节点、校验边并整体替换画布，失败时不会留下半加载状态。LLM 配置只保存 `apiKeySecretId`，实际密钥由系统密钥存储读取。

## 执行引擎时序

```mermaid
sequenceDiagram
    actor User as 用户
    participant VM as MainWindowViewModel
    participant App as RunInspector / WorkflowRunner
    participant Scheduler as WorkflowScheduler
    participant Sorter as TopologicalSorter
    participant Router as ChannelEdgeRouter
    participant A as 上游节点
    participant B as 下游节点
    participant UI as 状态反馈

    User->>VM: 点击运行
    VM->>App: 创建执行图和本轮进度队列
    App->>App: 校验输入连接与必填配置
    App->>Scheduler: ExecuteAsync(workflow, progress, ct)
    Scheduler->>Sorter: Sort(workflow)
    Sorter-->>Scheduler: 稳定拓扑序
    Scheduler->>Router: 为每条边创建 Channel
    par 节点任务并行启动
        Scheduler->>A: ExecuteAsync(ctx, ct)
        Scheduler->>B: ExecuteAsync(ctx, ct)
    end
    A->>Router: WriteAsync(output, value)
    Router-->>B: ReadAsync(input) 立即可消费
    A-->>Router: 完成上游输出边
    Router-->>B: 输入流完成
    A-->>UI: running / succeeded
    B-->>UI: running / succeeded
    alt 任一节点失败
        A-->>Scheduler: 抛出异常
        Scheduler->>Router: CompleteAll(error)
        Scheduler->>Scheduler: 触发 linked cancellation
        Scheduler-->>UI: failed
    else 用户停止
        User->>VM: 点击停止
        VM->>Scheduler: 取消 CancellationToken
        Scheduler->>Router: 完成通道并传播取消
        Scheduler-->>UI: 取消执行
    end
```

运行采用流式语义：节点任务由调度器统一启动，但下游通过自己的输入 Channel 等待数据，不需要等上游节点完全结束。单节点异常会让工作流失败，已完成节点不会回滚；节点必须检查 `CancellationToken`，用户停止时沿所有执行上下文协作取消。

## 插件加载流程

```mermaid
flowchart TD
    Start[应用启动]
    Directory[定位 plugins 目录]
    Scan[按文件名扫描顶层 DLL]
    Context[创建可卸载 AssemblyLoadContext]
    Load[加载程序集并解析类型]
    Contract[查找公共无参 INodePlugin]
    Validate[校验 NodeDefinition 批次]
    Register[NodeRegistry 原子注册]
    Diagnostic[记录结构化诊断并跳过]
    Release[应用退出时 Unload]

    Start --> Directory --> Scan --> Context --> Load --> Contract
    Contract -->|有效| Validate
    Contract -->|缺失、坏依赖或反射失败| Diagnostic
    Validate -->|通过| Register --> Release
    Validate -->|重复 TypeId 或注册失败| Diagnostic --> Release
```

插件必须显式实现 `INodePlugin` 并返回 `IReadOnlyList<NodeDefinition>`，不扫描任意 `INode` 类型。插件上下文解析 `FlowForge.Core` 时回退到 Default 加载上下文，从而保持 `INode`、`IPort`、`NodeDefinition` 和 `INodePlugin` 的类型身份一致。加载失败只影响当前 DLL；应用关闭时统一注销已注册的 TypeId 并卸载上下文。

## 约束与验证边界

- Core 单元测试覆盖图校验、拓扑排序、Channel 路由、节点、序列化、迁移和插件加载。
- App 测试覆盖 ViewModel、画布视口、retained operation、命令和属性面板，并保持无 UI 线程依赖。
- 集成测试从真实 `.ffw` 文件加载并执行 CSV 工作流，包含默认订单示例与三行有序输出。
- `FlowForge.Desktop.Smoke` 在单独桌面进程中检查标题、命中测试、缩放拖动、投放、连线、重试和未保存确认。Windows CI 单独调用该程序，ViewModel 测试保持无头。
- 1000 节点 FPS 和 WorkingSet64 只采用真实 Release 窗口采样；无头测试不伪造渲染器指标。
- [ADR-0004](decisions/0004-viewport-virtualization.md) 记录了旧版渲染器的证据边界。升级到 Avalonia 12 后仍分别看待对象复用、实际绘制次数和最终呈现。
