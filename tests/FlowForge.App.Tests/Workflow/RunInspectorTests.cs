using System.Reactive.Threading.Tasks;
using System.Windows.Input;
using Avalonia;
using FlowForge.App.Services;
using FlowForge.App.ViewModels;
using FlowForge.Core.Execution;
using FluentAssertions;
using CoreWorkflow = FlowForge.Core.Graph.Workflow;

namespace FlowForge.App.Tests.Workflow;

public sealed class RunInspectorTests
{
    [Fact]
    public async Task RunCommand_AfterEditsAndUndo_IdentifiesPreviousOutputUntilRestored()
    {
        using var editor = new MainWindowViewModel();
        await editor.ExampleCommand.Execute().ToTask();
        await editor.RunCommand.Execute().ToTask();
        var result = editor.Inspector.Output;
        editor.Canvas.DeleteEdgeCommand.Execute(editor.Canvas.Edges[0].Id);
        editor.Inspector.IsStale.Should().BeTrue();
        editor.Inspector.Output.Should().Be(result);
        await editor.UndoCommand.Execute().ToTask();
        editor.Inspector.IsStale.Should().BeFalse();
        editor.Inspector.Output.Should().Be(result);
    }

    [Fact]
    public async Task RunCommand_UnconnectedInput_SelectsNodeAndDisplaysActionableFailure()
    {
        using var editor = new MainWindowViewModel();
        ((ICommand)editor.RunCommand).CanExecute(null).Should().BeFalse();
        var sink = editor.Toolbox.Templates.Single(item => item.TypeId == "core.sink.console");
        editor.Canvas.AddNodeFromTemplateCommand.Execute(new AddNodeFromTemplateRequest(sink, new Point(0, 0)));
        await editor.RunCommand.Execute().ToTask();

        editor.Canvas.SelectedNode.Should().BeSameAs(editor.Canvas.Nodes.Single());
        editor.Canvas.SelectedNode!.ExecutionState.Should().Be(NodeExecutionVisualState.Failed);
        editor.Inspector.IsExpanded.Should().BeTrue();
        editor.Inspector.HasError.Should().BeTrue();
        editor.Inspector.Output.Should().Contain("控制台输出").And.Contain("输入端口");
        editor.Inspector.Metrics.Should().Contain("0/1");
        editor.StatusBarText.Should().Contain("重试").And.NotContain("输入端口");
        editor.Inspector.IsExpanded = false;
        editor.StatusBarText.Should().Contain("输入端口");
    }

    [Fact]
    public async Task RunCommand_MissingRequiredConfig_RejectsWorkflowBeforeStartingOtherNodes()
    {
        using var editor = EditorTestGraph.Create(new WorkflowRunner(new WorkflowScheduler()));
        await editor.RunCommand.Execute().ToTask();

        editor.Inspector.Output.Should().Contain("文件路径");
        editor.Canvas.Nodes[0].ExecutionState.Should().Be(NodeExecutionVisualState.Failed);
        editor.Canvas.Nodes[1].ExecutionState.Should().Be(NodeExecutionVisualState.Idle);
        editor.Canvas.SelectedNode.Should().BeSameAs(editor.Canvas.Nodes[0]);
        await editor.NewCommand.Execute().ToTask();
        editor.Inspector.HasError.Should().BeFalse();
        editor.Inspector.IsExpanded.Should().BeFalse();
        editor.Inspector.Metrics.Should().BeEmpty();
    }

    [Fact]
    public async Task StopCommand_LateEventsCannotChangeNewRun_WhileDocumentCommandsAreLocked()
    {
        var runner = new DelayedRunner();
        using var editor = EditorTestGraph.Create(runner);
        var first = editor.RunCommand.Execute().ToTask();
        var progress = await runner.Started.Task.WaitAsync(TestContext.Current.CancellationToken);
        var source = editor.Canvas.Nodes[0];
        ((ICommand)editor.OpenCommand).CanExecute(null).Should().BeFalse();
        ((ICommand)editor.SaveCommand).CanExecute(null).Should().BeFalse();
        (await editor.TryCloseAsync()).Should().BeFalse();
        await editor.StopCommand.Execute().ToTask();
        await first;
        editor.Inspector.Result.Should().Be("已停止");

        await editor.RunCommand.Execute().ToTask();
        progress.Report(new NodeExecutionEvent(source.Id, NodeExecutionStatus.Failed));
        source.ExecutionState.Should().Be(NodeExecutionVisualState.Success);
        editor.Inspector.Result.Should().Be("运行成功");
        editor.Inspector.HasError.Should().BeFalse();
        editor.Inspector.Output.Should().Contain("没有控制台输出");
    }

    [Fact]
    public async Task WriteLineAsync_LongOutput_BoundsPreviewAndForwardsFullText()
    {
        var token = TestContext.Current.CancellationToken;
        using var destination = new StringWriter();
        using var output = new RunOutputWriter(destination);
        var text = new string('x', RunOutputWriter.Limit - 1) + "🌍";
        await output.WriteLineAsync(text.AsMemory(), token);
        await output.WriteLineAsync("tail".AsMemory(), token);
        destination.ToString().Should().Contain(text).And.Contain("tail");
        var preview = output.ToString();
        preview.Should().Contain("预览已截断").And.NotContain("tail");
        preview.Any(char.IsSurrogate).Should().BeFalse();
        preview.Length.Should().BeLessThan(RunOutputWriter.Limit + 100);
    }

    private sealed class DelayedRunner : IWorkflowRunner
    {
        public TaskCompletionSource<IProgress<NodeExecutionEvent>> Started { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task RunAsync(CoreWorkflow workflow, IProgress<NodeExecutionEvent> progress, CancellationToken cancellationToken)
        {
            var id = workflow.Nodes[0].Id;
            progress.Report(new NodeExecutionEvent(id, NodeExecutionStatus.Running));
            if (Started.TrySetResult(progress))
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            progress.Report(new NodeExecutionEvent(id, NodeExecutionStatus.Succeeded));
        }
    }
}
