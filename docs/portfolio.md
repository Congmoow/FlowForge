# FlowForge 实习作品评估与演示

适合面向 .NET 桌面开发、客户端工程和工作流工具岗位展示。建议先让面试官看到一份可以运行、可以故意弄坏、也能恢复的工作流，再解释实现。整个演示不需要网络、账号或 API Key。

## 按优先级完成的改进

| 顺序 | 审查时发现的问题 | 处理结果 | 复核入口 |
| --- | --- | --- | --- |
| 1 · 构建 | SDK 和包版本分散，插件测试固定读取旧的 Release 目录 | 集中维护目标框架与包版本，测试引用当前构建产出的插件 DLL | [ADR-0009](decisions/0009-desktop-toolchain.md)、[集中版本](../Directory.Packages.props) |
| 2 · 文件安全 | 新建、切换文件会丢弃编辑，覆盖保存先截断原文件 | 按编辑版本跟踪保存点，确认保存、放弃或取消。同目录临时文件写完再替换 | [文档会话测试](../tests/FlowForge.App.Tests/Workflow/DocumentSessionTests.cs) |
| 3 · 架构 | 示例走单独运行器，主窗口同时负责文档转换、进度和异常处理 | 示例与普通工作流共用执行图。拆分文档会话、映射、预检查、事件队列与结果展示。两种 LLM 节点共用请求层 | [架构与时序](architecture.md)、[请求层](../src/FlowForge.Core/Nodes/Llm/ChatCompletionClient.cs) |
| 4 · 首次运行 | 空画布缺少可运行入口，桌面用户看不到标准输出 | 启动即加载订单副本，显示运行耗时、可复制输出和失败节点。编辑后标出旧结果 | [订单集成测试](../tests/FlowForge.Integration.Tests/CsvToConsoleWorkflowTests.cs)、[运行检查器测试](../tests/FlowForge.App.Tests/Workflow/RunInspectorTests.cs) |
| 5 · 画布交互 | 标题重复、控件不可见、缩放后首次拖动跳位，断开连接后重试按钮失效 | 只在系统标题栏显示文档名和应用名，支持搜索、快速投放、适应画布、端口提示和重试 | [正常窗口](assets/flowforge-screenshot.png)、[最小窗口失败状态](assets/flowforge-failure.png)、[桌面验收](../tests/FlowForge.Desktop.Smoke/Program.cs) |
| 6 · 交付证据 | 旧演示只有压力画布，部分测试通过时仍可能丢失覆盖率报告 | 用真实窗口演示修改与恢复，在 CI 中单独检查桌面交互和三个覆盖率报告，保留原始性能数据 | [演示视频](assets/flowforge-demo.mp4)、[CI](../.github/workflows/ci.yml)、[性能记录](perf/desktop-preview.md) |

## 90 秒演示

| 时间 | 操作 | 观众应该看到什么 |
| --- | --- | --- |
| 0–15 秒 | 启动，点击画布上的「CSV 读取」，按 F5 | 三个节点均成功。输入文件有三笔订单，批大小为 2，输出仍有三行 |
| 15–35 秒 | 选中 CSV 和遍历之间的连线，按 Delete，再按 F5 | 「遍历」变红，属性面板定位到它，运行结果提示缺少「集合」输入，其他节点尚未执行 |
| 35–55 秒 | 从 CSV 的输出端口重新拖到遍历输入端口，按 F5 | 再次显示三行订单。按 Ctrl+0 可恢复完整视野 |
| 55–75 秒 | 移动节点，按 Ctrl+Z 和 Ctrl+Y，再新建工作流并在提示框中选择取消 | 编辑能撤销重做，取消新建后画布和历史仍在 |
| 75–90 秒 | 展示[运行结果](assets/flowforge-success.png)和[性能记录](perf/desktop-preview.md) | 用具体的环境、样本和限制解释结果，区分节点耗时与整图耗时 |

## 面试时值得展开的三个问题

**为什么三行数据、批大小为二能检验流式执行？** 第一批有两行，最后一批只有一行。下游只读一次就会遗漏尾批。订单示例检查三条记录的编号和城市顺序。[调度器测试](../tests/FlowForge.Core.Tests/Execution/WorkflowSchedulerTests.cs)还单独验证了上游尚未结束时下游就能收到值。仅凭三行结果无法证明并发时序。

**保存后撤销一次，再做另一项修改，怎样知道当前内容没有保存？** 两条编辑路径可能恰好具有相同的栈深度。每条新命令拥有独立版本号。写入前捕获版本，写入成功后才标记该版本。保存期间新增的编辑仍会触发离开确认。

**为什么有 ViewModel 测试还要启动真实窗口？** 无头测试能验证命令和坐标换算，无法发现控件模板未生效、绘制层不接收指针、命令状态没有通知到按钮等问题。独立桌面进程先做命中测试，再向控件发送按下、移动和释放事件，用真实配置执行并重试。

## 边界

- 运行调度发生在本机。LLM 节点会把连接的提示发送给配置的服务，离线订单示例不调用模型。
- 运行前能拦截缺少输入和必填配置的情况。开始执行后的外部写入没有事务回滚。
- 插件通过可卸载的程序集上下文隔离依赖，仍具有宿主进程权限。
- Windows 已做实窗检查。macOS 与 Linux 的交叉发布只证明产物可以生成，桌面、输入法和系统密钥服务还需要对应平台的实机验证。

## 复现演示素材

在有桌面的机器上执行下列命令。首条命令调用实际应用和订单文件，导出界面关键帧及时间轴。后两条用本机的 FFmpeg 编码 30 秒回放，停留时间用于阅读，运行耗时以窗口中显示的测量值为准。普通构建、测试与运行不依赖 FFmpeg。

```powershell
dotnet run --project tests/FlowForge.Desktop.Smoke -c Release -- artifacts/demo --record
ffmpeg -f concat -safe 1 -i artifacts/demo/frames.ffconcat -filter_complex "fps=10,split=2[a][b];[a]palettegen=max_colors=192:stats_mode=full[p];[b][p]paletteuse=dither=none:diff_mode=rectangle" -t 30 -loop 0 artifacts/demo.gif
ffmpeg -f concat -safe 1 -i artifacts/demo/frames.ffconcat -vf "fps=10,format=yuv420p" -t 30 -c:v libx264 -crf 14 -movflags +faststart artifacts/demo.mp4
```
