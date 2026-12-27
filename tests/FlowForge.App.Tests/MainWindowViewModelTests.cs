using System.Reactive.Threading.Tasks;
using System.Text.Json;
using Avalonia;
using System.Windows.Input;
using FlowForge.App.Services;
using FlowForge.App.ViewModels;
using FlowForge.Core.Execution;
using FlowForge.Core.Serialization;
using FluentAssertions;

namespace FlowForge.App.Tests;

public sealed class MainWindowViewModelTests
{
    private static readonly Guid CsvNodeId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ConsoleNodeId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    [Fact]
    public void Constructor_DefaultPanels_ExposesThreePaneTitles()
    {
        var viewModel = EditorTestGraph.Create(new FakeWorkflowRunner());

        viewModel.ToolboxTitle.Should().Be("节点库");
        viewModel.CanvasTitle.Should().Be("工作流画布");
        viewModel.PropertyPanelTitle.Should().Be("属性面板");
        FindNode(viewModel, CsvNodeId).Outputs.Should().ContainSingle();
        FindNode(viewModel, CsvNodeId).Outputs[0].DataType.Should()
            .Be<IEnumerable<Dictionary<string, string>>>();
    }

    [Fact]
    public async Task RunCommand_WhenWorkflowSucceeds_UpdatesNodeStatesAndStatusMessage()
    {
        var runner = new FakeWorkflowRunner
        {
            RunAsyncHandler = (progress, _) =>
            {
                progress.Report(new NodeExecutionEvent(CsvNodeId, NodeExecutionStatus.Running));
                progress.Report(new NodeExecutionEvent(CsvNodeId, NodeExecutionStatus.Succeeded));
                progress.Report(new NodeExecutionEvent(ConsoleNodeId, NodeExecutionStatus.Running));
                progress.Report(new NodeExecutionEvent(ConsoleNodeId, NodeExecutionStatus.Succeeded));
                return Task.CompletedTask;
            },
        };

        var viewModel = EditorTestGraph.Create(runner);

        await viewModel.RunCommand.Execute().ToTask();

        viewModel.IsRunning.Should().BeFalse();
        viewModel.StatusMessage.Should().Be("工作流运行完成。");
        FindNode(viewModel, CsvNodeId).ExecutionState.Should().Be(NodeExecutionVisualState.Success);
        FindNode(viewModel, ConsoleNodeId).ExecutionState.Should().Be(NodeExecutionVisualState.Success);
    }

    [Fact]
    public async Task RunCommand_WhileWorkflowRunning_DisablesRunAndEnablesStop()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runner = new FakeWorkflowRunner
        {
            RunAsyncHandler = async (progress, cancellationToken) =>
            {
                progress.Report(new NodeExecutionEvent(CsvNodeId, NodeExecutionStatus.Running));
                started.TrySetResult();
                await release.Task.WaitAsync(cancellationToken);
                progress.Report(new NodeExecutionEvent(CsvNodeId, NodeExecutionStatus.Succeeded));
            },
        };

        var viewModel = EditorTestGraph.Create(runner);
        var runTask = viewModel.RunCommand.Execute().ToTask();
        await started.Task;
        await WaitUntilAsync(() => viewModel.IsRunning && ((ICommand)viewModel.StopCommand).CanExecute(null));

        ((ICommand)viewModel.RunCommand).CanExecute(null).Should().BeFalse();
        ((ICommand)viewModel.StopCommand).CanExecute(null).Should().BeTrue();

        release.TrySetResult();
        await runTask;

        // ReactiveUI 会在执行结果之后发布命令状态，等到两个按钮都收到通知再断言。
        await WaitUntilAsync(() => ((ICommand)viewModel.RunCommand).CanExecute(null)
            && !((ICommand)viewModel.StopCommand).CanExecute(null));
        viewModel.IsRunning.Should().BeFalse();
        ((ICommand)viewModel.RunCommand).CanExecute(null).Should().BeTrue();
        ((ICommand)viewModel.StopCommand).CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task RunCommand_WhenWorkflowFails_MarksFailedNodeAndReportsChineseMessage()
    {
        var runner = new FakeWorkflowRunner
        {
            RunAsyncHandler = (progress, _) =>
            {
                progress.Report(new NodeExecutionEvent(CsvNodeId, NodeExecutionStatus.Running));
                progress.Report(new NodeExecutionEvent(CsvNodeId, NodeExecutionStatus.Succeeded));
                progress.Report(new NodeExecutionEvent(ConsoleNodeId, NodeExecutionStatus.Running));
                throw new WorkflowExecutionException(ConsoleNodeId, new InvalidOperationException("控制台写入失败"));
            },
        };

        var viewModel = EditorTestGraph.Create(runner);

        await viewModel.RunCommand.Execute().ToTask();

        viewModel.IsRunning.Should().BeFalse();
        FindNode(viewModel, CsvNodeId).ExecutionState.Should().Be(NodeExecutionVisualState.Success);
        FindNode(viewModel, ConsoleNodeId).ExecutionState.Should().Be(NodeExecutionVisualState.Failed);
        viewModel.StatusMessage.Should().Contain("运行失败");
        viewModel.StatusMessage.Should().Contain("控制台写入失败");
    }

    [Fact]
    public async Task StopCommand_WhenWorkflowCancelled_ResetsRunningNodesToIdle()
    {
        var cancellationObserved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runner = new FakeWorkflowRunner
        {
            RunAsyncHandler = async (progress, cancellationToken) =>
            {
                progress.Report(new NodeExecutionEvent(CsvNodeId, NodeExecutionStatus.Running));

                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    cancellationObserved.TrySetResult();
                    throw;
                }
            },
        };

        var viewModel = EditorTestGraph.Create(runner);
        var runTask = viewModel.RunCommand.Execute().ToTask();
        await WaitUntilAsync(() => viewModel.IsRunning);

        viewModel.StopCommand.Execute().Subscribe();
        await cancellationObserved.Task;
        await runTask;

        viewModel.IsRunning.Should().BeFalse();
        viewModel.StatusMessage.Should().Be("工作流运行已取消。");
        FindNode(viewModel, CsvNodeId).ExecutionState.Should().Be(NodeExecutionVisualState.Idle);
    }

    [Fact]
    public async Task NewCommand_ExistingCanvas_ClearsDocumentAndPathAsync()
    {
        var files = new FakeWorkflowFileService();
        var viewModel = EditorTestGraph.Create(new FakeWorkflowRunner(), files);

        await viewModel.NewCommand.Execute().ToTask();

        viewModel.Canvas.Nodes.Should().BeEmpty();
        viewModel.Canvas.Edges.Should().BeEmpty();
        viewModel.CurrentFilePath.Should().BeNull();
    }

    [Fact]
    public async Task OpenCommand_Document_RebuildsCanvasNodesAsync()
    {
        var nodeId = Guid.NewGuid();
        var files = new FakeWorkflowFileService
        {
            OpenResult = new WorkflowOpenResult(
                "sample.ffw",
                new WorkflowDocument(
                    new WorkflowMetadata("示例", DateTimeOffset.UnixEpoch, "0.1.0"),
                    [new WorkflowNodeDocument(nodeId, "core.datasource.text", new WorkflowNodePosition(12, 34), JsonElement.Parse("{}"))],
                    [])),
        };
        var viewModel = EditorTestGraph.Create(new FakeWorkflowRunner(), files);

        await viewModel.OpenCommand.Execute().ToTask();

        viewModel.CurrentFilePath.Should().Be("sample.ffw");
        viewModel.Canvas.Nodes.Should().ContainSingle(node => node.Id == nodeId && node.Position == new Avalonia.Point(12, 34));
    }

    [Fact]
    public async Task SaveCommand_CurrentCanvas_PreservesCurrentPathAsync()
    {
        var files = new FakeWorkflowFileService
        {
            OpenResult = new WorkflowOpenResult(
                "sample.ffw",
                new WorkflowDocument(new WorkflowMetadata("示例", DateTimeOffset.UnixEpoch, "0.1.0"), [], [])),
            SavedPath = "sample.ffw",
        };
        var viewModel = EditorTestGraph.Create(new FakeWorkflowRunner(), files);
        await viewModel.OpenCommand.Execute().ToTask();

        await viewModel.SaveCommand.Execute().ToTask();

        files.LastCurrentPath.Should().Be("sample.ffw");
        files.LastSaveAs.Should().BeFalse();
        files.LastDocument.Should().NotBeNull();
    }

    [Fact]
    public async Task SaveAsCommand_CurrentCanvas_ForcesPathSelectionAsync()
    {
        var files = new FakeWorkflowFileService { SavedPath = "copy.ffw" };
        var viewModel = EditorTestGraph.Create(new FakeWorkflowRunner(), files);

        await viewModel.SaveAsCommand.Execute().ToTask();

        files.LastSaveAs.Should().BeTrue();
        viewModel.CurrentFilePath.Should().Be("copy.ffw");
    }

    [Fact]
    public void UndoRedoCommands_CommittedCanvasMove_RestoreAndReapplyPosition()
    {
        var viewModel = EditorTestGraph.Create(new FakeWorkflowRunner());
        var node = FindNode(viewModel, CsvNodeId);
        var original = node.Position;
        node.Position = new Point(222, 333);

        viewModel.Canvas.CommitNodeMove(new Dictionary<NodeViewModel, Point> { [node] = original });
        viewModel.UndoCommand.Execute().Subscribe();

        node.Position.Should().Be(original);
        viewModel.RedoCommand.Execute().Subscribe();
        node.Position.Should().Be(new Point(222, 333));
    }

    [Fact]
    public async Task NewCommand_AfterCommittedMove_ClearsUndoHistoryAsync()
    {
        var viewModel = EditorTestGraph.Create(new FakeWorkflowRunner(), new FakeWorkflowFileService());
        var node = FindNode(viewModel, CsvNodeId);
        var original = node.Position;
        node.Position = new Point(222, 333);
        viewModel.Canvas.CommitNodeMove(new Dictionary<NodeViewModel, Point> { [node] = original });
        viewModel.Canvas.CommandHistory.CanUndo.Should().BeTrue();

        await viewModel.NewCommand.Execute().ToTask();

        viewModel.Canvas.CommandHistory.CanUndo.Should().BeFalse();
        viewModel.Canvas.CommandHistory.Undo().Should().BeFalse();
        node.Position.Should().Be(new Point(222, 333));
        viewModel.Canvas.Nodes.Should().BeEmpty();
        viewModel.Canvas.SelectedNode.Should().BeNull();
    }

    [Fact]
    public async Task OpenCommand_AfterCommittedMove_ClearsUndoHistoryAsync()
    {
        var files = new FakeWorkflowFileService
        {
            OpenResult = new WorkflowOpenResult(
                "sample.ffw",
                new WorkflowDocument(new WorkflowMetadata("示例", DateTimeOffset.UnixEpoch, "0.1.0"), [], [])),
        };
        var viewModel = EditorTestGraph.Create(new FakeWorkflowRunner(), files);
        var node = FindNode(viewModel, CsvNodeId);
        var original = node.Position;
        node.Position = new Point(222, 333);
        viewModel.Canvas.CommitNodeMove(new Dictionary<NodeViewModel, Point> { [node] = original });

        await viewModel.OpenCommand.Execute().ToTask();

        viewModel.Canvas.CommandHistory.CanUndo.Should().BeFalse();
        viewModel.Canvas.CommandHistory.CanRedo.Should().BeFalse();
        node.Position.Should().Be(new Point(222, 333));
    }

    [Fact]
    public async Task RunCommand_NodeFailsWhileSiblingRunning_ResetsSiblingAndMarksFailedNodeAsync()
    {
        var runner = new FakeWorkflowRunner
        {
            RunAsyncHandler = (progress, _) =>
            {
                progress.Report(new NodeExecutionEvent(CsvNodeId, NodeExecutionStatus.Running));
                progress.Report(new NodeExecutionEvent(ConsoleNodeId, NodeExecutionStatus.Running));
                return Task.FromException(new WorkflowExecutionException(CsvNodeId, new InvalidOperationException("节点故障")));
            },
        };
        using var viewModel = EditorTestGraph.Create(runner);

        await viewModel.RunCommand.Execute().ToTask();

        FindNode(viewModel, CsvNodeId).ExecutionState.Should().Be(NodeExecutionVisualState.Failed);
        FindNode(viewModel, ConsoleNodeId).ExecutionState.Should().Be(NodeExecutionVisualState.Idle);
    }

    private static NodeViewModel FindNode(MainWindowViewModel viewModel, Guid nodeId)
    {
        return viewModel.Canvas.Nodes.Single(node => node.Id == nodeId);
    }

    private static async Task WaitUntilAsync(Func<bool> predicate)
    {
        var deadline = DateTime.UtcNow.AddSeconds(3);
        while (!predicate())
        {
            if (DateTime.UtcNow >= deadline)
            {
                throw new TimeoutException("等待条件超时。");
            }

            await Task.Delay(10);
        }
    }

    private sealed class FakeWorkflowRunner : IWorkflowRunner
    {
        public Func<IProgress<NodeExecutionEvent>, CancellationToken, Task> RunAsyncHandler { get; set; }
            = static (_, _) => Task.CompletedTask;

        public Task RunAsync(FlowForge.Core.Graph.Workflow workflow, IProgress<NodeExecutionEvent> progress, CancellationToken cancellationToken)
        {
            return RunAsyncHandler(progress, cancellationToken);
        }
    }

    private sealed class FakeWorkflowFileService : IWorkflowFileService
    {
        public Task<UnsavedChangesChoice> ConfirmChangesAsync(string name) => Task.FromResult(UnsavedChangesChoice.Discard);

        public WorkflowOpenResult? OpenResult { get; set; }

        public string? SavedPath { get; set; }

        public WorkflowDocument? LastDocument { get; private set; }

        public string? LastCurrentPath { get; private set; }

        public bool LastSaveAs { get; private set; }

        public Task<WorkflowOpenResult?> OpenAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(OpenResult);
        }

        public Task<string?> SaveAsync(WorkflowDocument document, string? currentPath, bool saveAs, CancellationToken cancellationToken = default)
        {
            LastDocument = document;
            LastCurrentPath = currentPath;
            LastSaveAs = saveAs;
            return Task.FromResult(SavedPath ?? currentPath);
        }
    }
}
