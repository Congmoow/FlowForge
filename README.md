# FlowForge

用拖放搭建能在本地执行的 AI 工作流。启动后按 **F5**，即可看到三笔订单从 CSV 分批读入、逐条处理并输出，无需 API Key。

[![30 秒实窗演示，包含配置、拖动、连线诊断和恢复运行](docs/assets/flowforge-demo.gif)](docs/assets/flowforge-demo.mp4)

[打开 MP4](docs/assets/flowforge-demo.mp4) · [查看整窗截图](docs/assets/flowforge-screenshot.png) · [90 秒演示与设计取舍](docs/portfolio.md) · [架构图](docs/architecture.md)

<details>
<summary>查看 Windows 桌面编辑器</summary>

![FlowForge 原生标题栏、分组节点库、画布和工作流概览](docs/assets/flowforge-screenshot.png)

</details>

- **能编辑**。搜索或拖放节点，连接强类型端口，撤销、重做和保存工作流。关闭或切换前会检查未保存的修改。
- **能诊断**。运行前检查缺少的输入和配置，失败时选中相应节点。结果面板展示可复制的输出、实际耗时和成功节点数。
- **能扩展**。节点目录统一管理工具箱、反序列化和运行时实例。插件共享 Core 协议，并在独立的程序集加载上下文中解析依赖。

## 快速开始

安装 [.NET 11 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/11.0)（11.0.101 或同系列更新的稳定 SDK），在仓库根目录执行以下命令。

```powershell
dotnet restore FlowForge.sln
dotnet run --project src/FlowForge.App -c Release
dotnet test FlowForge.sln -c Release
```

启动后点击画布上的「CSV 读取」，可以看到批大小为 2。[订单文件](samples/data/orders.csv)有三行，最后一批只有一行。按 **F5** 后应看到三条输出，最后一条包含 `FF-1043`。选中 CSV 与遍历之间的连线，按 **Delete** 再运行，界面会定位到缺少输入的「遍历」节点。按 **Ctrl+Z** 恢复连线后再次运行。

| [运行成功](docs/assets/flowforge-success.png) | [断开输入后的诊断](docs/assets/flowforge-failure.png) |
| --- | --- |
| ![三笔订单逐行输出](docs/assets/flowforge-success.png) | ![最小窗口下定位缺少集合输入的节点](docs/assets/flowforge-failure.png) |

### 编辑操作

| 操作 | 入口 |
| --- | --- |
| 添加节点 | 从节点库拖入画布，或双击模板。Ctrl+F 搜索后按回车 |
| 连接、选择与删除 | 从输出端口拖到兼容的输入端口。Ctrl / Shift 多选，Delete 删除 |
| 画布导航 | Ctrl+滚轮缩放，空格拖动或中键平移，Ctrl+0 适应画布，Ctrl+1 恢复 100% |
| 运行与停止 | F5 运行，Shift+F5 请求取消 |
| 文档 | Ctrl+N 新建，Ctrl+O 打开，Ctrl+S 保存，Ctrl+Shift+S 另存为 |
| 历史 | Ctrl+Z 撤销，Ctrl+Y 或 Ctrl+Shift+Z 重做 |

### 四份示例

| 工作流 | 输入与输出 | 是否联网 |
| --- | --- | --- |
| [订单明细逐行预览](samples/csv-stream.ffw) | CSV → 遍历 → 三条 JSON 记录 | 否 |
| [CSV 到控制台](samples/csv-to-console.ffw) | CSV → 整批 JSON 数组 | 否 |
| [CSV 摘要](samples/csv-summarize-with-llm.ffw) | 文本提示 → OpenAI → 摘要 | 是 |
| [日志提取与分类](samples/log-extract-classify.ffw) | 日志 → 正则提取 → 文本拼接 → OpenAI → 分类 | 是 |

语言模型节点在运行时会向配置的服务发送提示词。请先核对文件路径与服务地址，再通过属性面板的密码框配置密钥。`.ffw` 保存不透明引用，系统密钥由 Windows DPAPI、macOS Keychain 或 Linux Secret Service 管理。运行第三方工作流前也要检查写文件节点，已经完成的写入不会随工作流失败回滚。

## 架构

```mermaid
flowchart TB
    View["View · Avalonia 12<br/>节点库、画布、属性与运行结果"]
    VM["ViewModel · ReactiveUI 28<br/>选择、命令、保存点、运行状态"]
    Core["Core · .NET 11<br/>节点目录、DAG、Channel 调度、工作流协议"]
    Local[".ffw 文件和系统密钥存储"]
    Plugin["插件 DLL"]
    View --> VM
    VM -->|"文档会话与执行图映射"| Core
    Core -->|"节点事件和输出"| VM
    VM --> Local
    Plugin -->|"INodePlugin"| Core
```

`WorkflowDocumentSession` 管理打开、保存与切换确认。`WorkflowCanvasMapper` 将画布映射为文档，运行时用独立的节点实例固定配置。`WorkflowScheduler` 通过 Kahn 算法检查环，每条边默认有一个容量为 256 的 Channel。下游可以在上游完成之前消费数据。运行进度只更新所属轮次，编辑后的历史结果会显示过期提示。

详细说明见[架构与时序图](docs/architecture.md)、[节点协议](docs/node-protocol.md)、[工作流文件](docs/workflow-schema.md)和[插件示例](src/FlowForge.Plugins.Sample)。

| 技术问题 | 决策记录 |
| --- | --- |
| 为什么选择原生桌面和响应式状态 | [Avalonia](docs/decisions/0001-use-avalonia.md)、[ReactiveUI](docs/decisions/0002-reactiveui-over-toolkit-mvvm.md)、[当前工具链](docs/decisions/0009-desktop-toolchain.md) |
| 如何让生产者与消费者独立推进 | [Channel 协议](docs/decisions/0003-core-execution-contracts.md)、[背压、超时与取消](docs/decisions/0008-backpressure-cancellation-and-secret-hardening.md) |
| 如何控制大图绘制成本 | [视口与增量绘制](docs/decisions/0004-viewport-virtualization.md)、[性能预算](docs/decisions/0006-performance-budget.md) |
| 如何加载插件和保存文档 | [插件依赖隔离](docs/decisions/0005-plugin-loading-isolation.md)、[持久化与密钥](docs/decisions/0007-stage4-persistence-and-security-contracts.md) |

## 验证与性能

单元测试和集成测试可无头运行。Windows CI 另行启动真实桌面进程，检查节点命中、拖动、连线、保存确认、失败后重试，以及 1200 × 760 和 960 × 600 两种布局。

```powershell
dotnet run --project tests/FlowForge.Desktop.Smoke -c Release -- artifacts/desktop
dotnet test FlowForge.sln -c Release --settings coverage.runsettings --collect "XPlat Code Coverage" --results-directory artifacts/coverage
./eng/verify-viewmodel-coverage.ps1 -CoverageRoot artifacts/coverage
```

本地 Windows x64 预览包在 1200 × 760 窗口中平移 1000 个节点，连续可见的 30 秒平均为 **64.38 FPS**，峰值工作集 **216.7 MB**。从进程入口到窗口打开为 **726 ms**，首次加载 100 节点工作流为 **14.26 ms**。详见[原始样本、停绘记录与复测方法](docs/perf/desktop-preview.md)和[千节点实窗截图](docs/perf/preview-0382fde-838323643a34/fps-1000.png)。

历史版本的四档曲线见[性能报告](docs/perf/fps-vs-node-count.html)，v0.1.0 发布物见[三平台归档](docs/releases/v0.1.0-evidence.md)。

## 路线图

- v0.2 计划继续完善运行历史、可导出的诊断信息和失败节点重试。
- v0.3 计划补齐插件开发模板、调试体验和更多平台的实窗验证。

## What I learned

流式执行最容易遗漏的是结束条件。一个输入可能收到多批数据，也可能在第一条记录到来之前就结束。把输出完成、错误传播和取消交给调度器统一处理后，节点只需要按协议消费输入。三笔订单分成两批的示例，能直接暴露只读第一批的实现错误。

自绘画布让我把“画得出来”和“用户点得到”分开验证。背景与节点绘制层不接收指针时，外层面板也必须有可命中的区域。拖动则需要在同一个坐标系里求差。现在桌面验收会检查鼠标实际命中的控件，还会在非默认缩放下移动节点并撤销。

保存点也不能只看撤销栈的长度。用户撤销后再编辑，栈深度可能相同，内容却已不同。为每次编辑保存独立版本，并只标记真正写入文件的那个版本，才能同时处理分支历史和写入期间发生的新修改。

## 协议

MIT
