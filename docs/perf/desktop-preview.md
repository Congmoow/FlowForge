# Windows 桌面预览版实测

2026-12-27 在 Windows x64 上，从解压后的自包含包直接运行探针。预览包使用 .NET 11.0.1、Avalonia 12.2.2、ReadyToRun 与 Skia 软件渲染。测量机器为 i5-12400F，系统报告的图形设备包括 RTX 4060 Ti 与两个虚拟显示适配器。

## 复核结论

| 项目 | 此次测量 | 项目预算 | 原始证据 |
| --- | ---: | ---: | --- |
| 进程入口至主窗口 Opened | 725.98 ms | < 1500 ms | [启动](preview-0382fde-838323643a34/startup.json) |
| 100 节点、99 条边的文件首次加载 | 14.26 ms | < 200 ms | [加载](preview-0382fde-838323643a34/load-100.json) |
| 同一文件后续 10 次加载中位数 | 1.06 ms | — | [全部样本](preview-0382fde-838323643a34/load-100.json) |
| 1000 节点、999 条边的平移平均值 | 64.38 FPS | ≥ 55 FPS | [30 个区间](preview-0382fde-838323643a34/fps-1000.json) |
| 最低一秒采样区间 | 63.44 FPS | — | [原始帧数和时间间隔](preview-0382fde-838323643a34/fps-1000.json) |
| 采样期间峰值 WorkingSet64 | 216,702,976 字节 | < 300,000,000 字节 | [内存记录](preview-0382fde-838323643a34/fps-1000.json) |

![千节点压力场景，右上角显示本轮平均 FPS 和峰值工作集](preview-0382fde-838323643a34/fps-1000.png)

**证据范围**　本次从本地工作区生成 `FlowForge-0.2.0-preview-win-x64.zip`，大小为 64,253,080 字节，SHA-256 为 `838323643a341f982a4f74d366ff1e46f7fa9c4369d8455a6ff1c488b0aaca15`。JSON 中的 `0382fde-worktree-838323643a34` 由基线提交、工作区标记及压缩包摘要前缀组成。该标记对应本地构建，尚无包含全部修改的独立发布提交。正式发布前需按 [ADR-0006](../decisions/0006-performance-budget.md) 用最终提交重新归档。旧版四档数据保留在[历史报告](fps-vs-node-count.html)。

## 怎样读这些数字

- 启动探针从 `Program.Main` 计时到真实窗口 `Opened`，不包含进程创建之前的操作系统耗时、示例执行或网络请求。文件加载包括读取、迁移、节点工厂和连线校验。
- 实窗尺寸 1200 × 760，种子 `20260803`，预热 5 秒，再自动平移 30 秒。每秒采样一次，用实际间隔折算背景层绘制频率。中位数为 64.29，P95 为 65.06。另有 69,044 次节点及连线绘制操作。该计数不能用来推断显示器实际呈现帧率。
- 复测期间独立观察了 [132 次窗口状态](preview-0382fde-838323643a34/visible.csv)，均为前台、可见、未最小化。外部观察器只读取被测窗口状态。
- 工作集按十进制 MB 报告。Windows 试验中，硬件渲染的一份预览构建峰值超过 300 MB。软件渲染降低了本机工作集，代价是本机峰值帧率下降。不同构建、窗口覆盖状态和系统计时精度都会影响结果，未据此推算其他硬件的提升比例。
- 未测量模型服务的真实延迟，也未在 macOS 或 Linux 桌面上运行 FPS 探针。LLM 协议测试使用模拟响应。

## 未通过的两轮采样

[第一次解压包测试](preview-0382fde-838323643a34/fps-1000-interrupted.json)平均 60.83 FPS，其中一个区间没有绘制。该轮未记录窗口状态，无法判断停绘原因。探针按失败返回。

[第二次采样](preview-0382fde-838323643a34/fps-1000-minimized.json)的 30 个区间均没有绘制。[同期状态记录](preview-0382fde-838323643a34/minimized.csv)显示 133 次观察中有 123 次窗口已最小化，且最小化始于预热期。上述失败数据均完整保留。表格报告的是之后从同一压缩包进行的一次连续可见复测。

## 在自己的机器上复测

在仓库根目录使用 PowerShell 7。请保留应用窗口可见，避免最小化或遮挡。每轮使用独立的输出文件名，工作区有未提交修改时在提交号后加入标记。

```powershell
$revision = (git rev-parse --short HEAD).Trim()
if (git status --porcelain) { $revision += "-worktree" }
$env:FLOWFORGE_PERF_CPU = (Get-CimInstance Win32_Processor | Select-Object -ExpandProperty Name -First 1).Trim()
$env:FLOWFORGE_PERF_GPU = (Get-CimInstance Win32_VideoController | Select-Object -ExpandProperty Name) -join ', '
$env:DOTNET_SDK_VERSION = (dotnet --version).Trim()
./eng/publish-release.ps1 -Version 0.2.0-preview -RuntimeIdentifier win-x64 -OutputRoot artifacts/perf-package
$app = "./artifacts/perf-package/FlowForge-0.2.0-preview-win-x64/app/FlowForge.App.exe"
& $app --startup-probe --commit $revision --output "artifacts/perf/startup-$revision.json" | Out-Null
& $app --load-probe --nodes 100 --iterations 10 --commit $revision --output "artifacts/perf/load-$revision.json" | Out-Null
& $app --perf --nodes 1000 --commit $revision --output "artifacts/perf/fps-$revision.json" --screenshot "artifacts/perf/fps-$revision.png" | Out-Null
```

开发时也可以用 `./eng/run-perf-sample.ps1 -Nodes 100,250,500,1000 -CaptureScreenshot` 对常规 Release 构建采样。该命令使用 SDK 执行目标项目，和上表的自包含包是两种交付形式。
