using System.Collections.Specialized;
using System.Diagnostics;
using System.Reactive.Linq;
using FlowForge.App.Diagnostics;
using FlowForge.App.Services;
using FlowForge.Core.Abstractions;
using FlowForge.Core.Execution;
using FlowForge.Core.Graph;
using FlowForge.Core.Plugin;
using FlowForge.Core.Serialization;
using Microsoft.Extensions.DependencyInjection;
using ReactiveUI;
using ReactiveUI.SourceGenerators;
using RxVoid = ReactiveUI.Primitives.RxVoid;

namespace FlowForge.App.ViewModels;

/// <summary>协调编辑、文件操作和运行命令。文档转换与执行进度各自管理生命周期。</summary>
public sealed partial class MainWindowViewModel : ReactiveObject, IDisposable
{
    private readonly IWorkflowRunner runner;
    private readonly WorkflowDocumentSession document;
    private readonly IDisposable statusSubscription;
    private string? lastRunStatus;
    private CancellationTokenSource? runCancellation;
    private bool isDisposed;

    /// <summary>使用内置节点目录创建编辑器。</summary>
    public MainWindowViewModel()
        : this(new WorkflowRunner(new WorkflowScheduler()), new AvaloniaWorkflowFileService())
    {
    }

    /// <summary>使用默认节点目录初始化主窗口。</summary>
    public MainWindowViewModel(IWorkflowRunner workflowRunner, IWorkflowFileService workflowFileService)
        : this(workflowRunner, workflowFileService, NodeRegistry.CreateDefault())
    {
    }

    /// <summary>使用共享节点目录和桌面服务初始化主窗口。</summary>
    [ActivatorUtilitiesConstructor]
    public MainWindowViewModel(
        IWorkflowRunner workflowRunner,
        IWorkflowFileService workflowFileService,
        NodeRegistry nodeRegistry,
        ISecretStore? secretStore = null,
        IFilePickerService? filePickerService = null)
    {
        ArgumentNullException.ThrowIfNull(workflowRunner);
        ArgumentNullException.ThrowIfNull(workflowFileService);
        ArgumentNullException.ThrowIfNull(nodeRegistry);
        runner = workflowRunner;
        Canvas = new CanvasViewModel(nodeRegistry);
        Toolbox = new ToolboxViewModel(nodeRegistry);
        PropertyPanel = new PropertyPanelViewModel(Canvas, secretStore: secretStore, filePickerService: filePickerService);
        document = new WorkflowDocumentSession(Canvas, PropertyPanel, workflowFileService, nodeRegistry);
        Canvas.Nodes.CollectionChanged += OnNodesChanged;
        Canvas.CommandHistory.Changed += OnHistoryChanged;
        statusSubscription = this.WhenAnyValue(vm => vm.StatusMessage, vm => vm.Inspector.IsExpanded)
            .Subscribe(_ => this.RaisePropertyChanged(nameof(StatusBarText)));

        var available = this.WhenAnyValue(vm => vm.IsRunning, vm => vm.IsBusy, (running, busy) => !running && !busy);
        var canRun = available.CombineLatest(this.WhenAnyValue(vm => vm.HasNodes), (ready, any) => ready && any);
        var historyChanges = Observable.FromEventPattern(
                handler => Canvas.CommandHistory.Changed += handler,
                handler => Canvas.CommandHistory.Changed -= handler)
            .Select(_ => RxVoid.Default)
            .StartWith(RxVoid.Default);

        RunCommand = ReactiveCommand.CreateFromTask(RunAsync, canRun);
        StopCommand = ReactiveCommand.Create(Stop, this.WhenAnyValue(vm => vm.IsRunning));
        NewCommand = ReactiveCommand.CreateFromTask(() => ReplaceAsync(DocumentAction.New), available);
        OpenCommand = ReactiveCommand.CreateFromTask(() => ReplaceAsync(DocumentAction.Open), available);
        ExampleCommand = ReactiveCommand.CreateFromTask(() => ReplaceAsync(DocumentAction.Example), available);
        SaveCommand = ReactiveCommand.CreateFromTask(() => SaveAsync(saveAs: false), available);
        SaveAsCommand = ReactiveCommand.CreateFromTask(() => SaveAsync(saveAs: true), available);
        UndoCommand = ReactiveCommand.Create(() => { Canvas.CommandHistory.Undo(); },
            available.CombineLatest(historyChanges, (ready, _) => ready && Canvas.CommandHistory.CanUndo));
        RedoCommand = ReactiveCommand.Create(() => { Canvas.CommandHistory.Redo(); },
            available.CombineLatest(historyChanges, (ready, _) => ready && Canvas.CommandHistory.CanRedo));
    }

    /// <summary>应用名称。</summary>
    public string ApplicationName { get; } = "FlowForge";

    /// <summary>节点库标题。</summary>
    public string ToolboxTitle { get; } = "节点库";

    /// <summary>画布标题。</summary>
    public string CanvasTitle { get; } = "工作流画布";

    /// <summary>属性面板标题。</summary>
    public string PropertyPanelTitle { get; } = "属性面板";

    /// <summary>当前画布。</summary>
    public CanvasViewModel Canvas { get; }

    /// <summary>开发模式性能叠层。</summary>
    public PerfHudViewModel PerfHud { get; } = new();

    /// <summary>可投放的节点模板。</summary>
    public ToolboxViewModel Toolbox { get; }

    /// <summary>选中节点的配置表单。</summary>
    public PropertyPanelViewModel PropertyPanel { get; }

    /// <summary>本次运行的结果详情。</summary>
    public RunInspectorViewModel Inspector { get; } = new();

    /// <summary>运行当前画布。</summary>
    public ReactiveCommand<RxVoid, RxVoid> RunCommand { get; }

    /// <summary>请求停止当前运行。</summary>
    public ReactiveCommand<RxVoid, RxVoid> StopCommand { get; }

    /// <summary>创建空白工作流。</summary>
    public ReactiveCommand<RxVoid, RxVoid> NewCommand { get; }

    /// <summary>从磁盘打开工作流。</summary>
    public ReactiveCommand<RxVoid, RxVoid> OpenCommand { get; }

    /// <summary>加载随应用分发的离线示例副本。</summary>
    public ReactiveCommand<RxVoid, RxVoid> ExampleCommand { get; }

    /// <summary>保存当前文档。</summary>
    public ReactiveCommand<RxVoid, RxVoid> SaveCommand { get; }

    /// <summary>另存工作流。</summary>
    public ReactiveCommand<RxVoid, RxVoid> SaveAsCommand { get; }

    /// <summary>撤销上一次编辑。</summary>
    public ReactiveCommand<RxVoid, RxVoid> UndoCommand { get; }

    /// <summary>重新应用已撤销的编辑。</summary>
    public ReactiveCommand<RxVoid, RxVoid> RedoCommand { get; }

    /// <summary>当前文档路径，未命名文档和示例副本为空。</summary>
    public string? CurrentFilePath => document.CurrentPath;

    /// <summary>当前文件名或工作流名称。</summary>
    public string DocumentName => document.Name;

    /// <summary>带未保存标记的窗口标题。</summary>
    public string WindowTitle => $"{(HasChanges ? "* " : string.Empty)}{DocumentName} — {ApplicationName}";

    /// <summary>是否有尚未保存的编辑。</summary>
    public bool HasChanges => Canvas.CommandHistory.HasChanges;

    /// <summary>当前画布是否为示例副本。</summary>
    public bool IsExample => document.IsExample;

    /// <summary>是否存在可运行的节点。</summary>
    [Reactive]
    public partial bool HasNodes { get; private set; }

    /// <summary>是否正在执行工作流。</summary>
    [Reactive]
    public partial bool IsRunning { get; private set; }

    /// <summary>是否正在进行互斥的文档操作。</summary>
    [Reactive]
    public partial bool IsBusy { get; private set; }

    /// <summary>编辑器状态栏提示。</summary>
    [Reactive]
    public partial string StatusMessage { get; private set; } = "就绪。";

    /// <summary>结果面板展开时给出后续操作提示，保留文件和插件诊断的显示优先级。</summary>
    public string StatusBarText => Inspector.IsExpanded && StatusMessage == lastRunStatus
        ? Inspector.HasError ? "检查节点配置和连线，按 F5 重试。" : "可选中并复制运行结果。"
        : StatusMessage;

    /// <summary>成功替换文档后请求视图重新定位画布。</summary>
    public event EventHandler? DocumentReplaced;

    /// <summary>根据当前画布构造领域图，不包含拖动中的临时连线。</summary>
    public Workflow CreateCurrentWorkflow() => WorkflowCanvasMapper.CreateWorkflow(Canvas);

    /// <summary>通知当前窗口插件加载结果，并同步共享目录中的节点。</summary>
    public void ApplyPluginLoadReport(PluginLoadReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        Toolbox.Refresh();
        foreach (var diagnostic in report.Diagnostics)
        {
            Trace.WriteLine($"插件加载诊断 {diagnostic.Severity}：{diagnostic.Message}");
        }

        if (report.Diagnostics.Count > 0 || report.LoadedPluginCount > 0)
        {
            StatusMessage = $"已加载 {report.LoadedPluginCount} 个插件。{string.Join("；", report.Diagnostics.Select(item => item.Message))}";
        }
    }

    /// <summary>报告插件启动过程的错误。</summary>
    public void ReportPluginLoadFailure(Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);
        ReportError("插件加载失败", error);
    }

    /// <summary>在关闭窗口前处理未保存编辑和临时密钥。无法安全关闭时返回 false。</summary>
    public async Task<bool> TryCloseAsync()
    {
        if (IsRunning || IsBusy)
        {
            StatusMessage = IsRunning ? "请先停止当前运行，再关闭窗口。" : "请等待文件操作完成。";
            return false;
        }

        IsBusy = true;
        try
        {
            return await FinishEditsAsync() && await document.CanLeaveAsync();
        }
        catch (Exception error)
        {
            ReportError("关闭前保存失败", error);
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (isDisposed)
        {
            return;
        }

        isDisposed = true;
        Stop();
        Canvas.Nodes.CollectionChanged -= OnNodesChanged;
        Canvas.CommandHistory.Changed -= OnHistoryChanged;
        statusSubscription.Dispose();
        RunCommand.Dispose();
        StopCommand.Dispose();
        NewCommand.Dispose();
        OpenCommand.Dispose();
        ExampleCommand.Dispose();
        SaveCommand.Dispose();
        SaveAsCommand.Dispose();
        UndoCommand.Dispose();
        RedoCommand.Dispose();
        PropertyPanel.Dispose();
        PerfHud.Dispose();
    }

    private async Task RunAsync()
    {
        if (IsBusy || IsRunning || !HasNodes)
        {
            return;
        }

        using var cancellation = new CancellationTokenSource();
        runCancellation = cancellation;
        IsRunning = true;
        StatusMessage = "正在运行工作流…";
        try
        {
            if (await FinishEditsAsync())
            {
                lastRunStatus = await Inspector.RunAsync(Canvas, runner, cancellation.Token);
                StatusMessage = lastRunStatus;
            }
        }
        finally
        {
            runCancellation = null;
            IsRunning = false;
        }
    }

    private void Stop() => runCancellation?.Cancel();

    private async Task ReplaceAsync(DocumentAction action)
    {
        if (IsBusy || IsRunning)
        {
            return;
        }

        IsBusy = true;
        try
        {
            if (!await FinishEditsAsync() || !await document.ReplaceAsync(action, CancellationToken.None))
            {
                return;
            }

            Inspector.Reset();
            StatusMessage = action switch
            {
                DocumentAction.New => "已新建工作流。",
                DocumentAction.Example => "示例已就绪，点击运行即可查看输出。",
                _ => $"已打开 {DocumentName}。",
            };
            DocumentReplaced?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception error)
        {
            ReportError("打开失败", error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task SaveAsync(bool saveAs)
    {
        if (IsBusy || IsRunning)
        {
            return;
        }

        IsBusy = true;
        try
        {
            if (await FinishEditsAsync() && await document.SaveAsync(saveAs))
            {
                StatusMessage = HasChanges ? "已保存快照，仍有新的修改。" : $"已保存 {DocumentName}。";
            }
        }
        catch (Exception error)
        {
            ReportError("保存失败", error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void OnNodesChanged(object? sender, NotifyCollectionChangedEventArgs args) => HasNodes = Canvas.Nodes.Count > 0;

    private async Task<bool> FinishEditsAsync()
    {
        if (!PropertyPanel.HasPendingEdits || await PropertyPanel.WaitForEditsAsync())
        {
            return true;
        }

        StatusMessage = PropertyPanel.ErrorMessage ?? "属性编辑尚未完成，请检查后重试。";
        return false;
    }

    private void OnHistoryChanged(object? sender, EventArgs args)
    {
        var wasStale = Inspector.IsStale;
        Inspector.UpdateRevision(Canvas.CommandHistory.Revision);
        if (wasStale != Inspector.IsStale)
        {
            StatusMessage = Inspector.IsStale ? "按 F5 更新运行结果。" : "已恢复到上次运行时的版本。";
        }
        this.RaisePropertyChanged(nameof(CurrentFilePath));
        this.RaisePropertyChanged(nameof(DocumentName));
        this.RaisePropertyChanged(nameof(WindowTitle));
        this.RaisePropertyChanged(nameof(HasChanges));
        this.RaisePropertyChanged(nameof(IsExample));
    }

    private void ReportError(string action, Exception error)
    {
        Trace.TraceError("{0}：{1}", action, error);
        StatusMessage = $"{action}：{error.Message}";
    }
}
