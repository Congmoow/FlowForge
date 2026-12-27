using System.Diagnostics;
using FlowForge.App.Services;
using FlowForge.Core.Execution;
using ReactiveUI;
using ReactiveUI.SourceGenerators;

namespace FlowForge.App.ViewModels;

/// <summary>当前一次工作流运行的状态、耗时和有界输出预览。</summary>
public sealed partial class RunInspectorViewModel : ReactiveObject
{
    private long? runRevision;

    /// <summary>是否展开输出区域。</summary>
    [Reactive]
    public partial bool IsExpanded { get; set; }

    /// <summary>最近一次运行是否出现错误。</summary>
    [Reactive]
    public partial bool HasError { get; private set; }

    /// <summary>当前画布是否已偏离本次运行的版本。</summary>
    [Reactive]
    public partial bool IsStale { get; private set; }

    /// <summary>最近一次运行结果。</summary>
    [Reactive]
    public partial string Result { get; private set; } = "等待运行";

    /// <summary>成功节点数和墙钟耗时。</summary>
    [Reactive]
    public partial string Metrics { get; private set; } = string.Empty;

    /// <summary>控制台输出或可操作的诊断信息。</summary>
    [Reactive]
    public partial string Output { get; private set; } = "运行工作流后，可在这里查看控制台输出。";

    internal void Reset()
    {
        runRevision = null;
        IsStale = false;
        Result = "等待运行";
        Metrics = string.Empty;
        Output = "运行工作流后，可在这里查看控制台输出。";
        HasError = false;
        IsExpanded = false;
    }

    internal void UpdateRevision(long revision) => IsStale = runRevision is { } previous && previous != revision;

    internal async Task<string> RunAsync(CanvasViewModel canvas, IWorkflowRunner runner, CancellationToken cancellationToken)
    {
        runRevision = canvas.CommandHistory.Revision;
        IsStale = false;
        var nodes = canvas.Nodes.ToArray();
        foreach (var node in nodes)
        {
            node.ExecutionState = NodeExecutionVisualState.Idle;
            node.ElapsedText = string.Empty;
        }

        var progress = new RunProgress(nodes);
        using var output = new RunOutputWriter(Console.Out);
        var remaining = NodeExecutionVisualState.Idle;
        var started = Stopwatch.GetTimestamp();
        Result = "运行中";
        Metrics = string.Empty;
        Output = "正在执行工作流…";
        HasError = false;
        IsExpanded = true;

        try
        {
            var workflow = WorkflowCanvasMapper.CreateWorkflow(canvas, output);
            await runner.RunAsync(workflow, progress, cancellationToken);
            Result = "运行成功";
            Output = output.ToString();
            if (Output.Length == 0)
            {
                Output = "运行完成，没有控制台输出。可连接「控制台输出」节点预览数据。";
            }

            return "工作流运行完成。";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Result = "已停止";
            Output = "工作流运行已取消。";
            return Output;
        }
        catch (WorkflowExecutionException error)
        {
            progress.Report(new NodeExecutionEvent(error.NodeId, NodeExecutionStatus.Failed, error.InnerException));
            var node = nodes.FirstOrDefault(candidate => candidate.Id == error.NodeId);
            if (node is not null)
            {
                canvas.SelectNodeCommand.Execute(new SelectNodeRequest(node.Id, SelectionGesture.Replace));
            }

            var reason = error.InnerException?.Message ?? error.Message;
            return Fail(node is null ? reason : $"「{node.Title}」{reason}", error);
        }
        catch (Exception error)
        {
            remaining = NodeExecutionVisualState.Failed;
            return Fail(error.Message, error);
        }
        finally
        {
            progress.Complete(remaining);
            var succeeded = nodes.Count(node => node.ExecutionState == NodeExecutionVisualState.Success);
            Metrics = $"{succeeded}/{nodes.Length} 节点成功  ·  {Stopwatch.GetElapsedTime(started).TotalMilliseconds:N1} ms";
        }
    }

    private string Fail(string message, Exception error)
    {
        Trace.TraceError("工作流运行失败：{0}", error);
        Result = "运行失败";
        Output = message;
        HasError = true;
        return $"运行失败：{message}";
    }
}
