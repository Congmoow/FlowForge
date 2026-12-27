using FlowForge.App.ViewModels;
using FlowForge.Core.Execution;
using FlowForge.Core.Graph;

namespace FlowForge.App.Services;

/// <summary>
/// 使用 Core 调度器执行当前画布工作流。
/// </summary>
public sealed class WorkflowRunner : IWorkflowRunner
{
    private readonly WorkflowScheduler scheduler;

    /// <summary>
    /// 使用指定调度器初始化工作流运行器。
    /// </summary>
    /// <param name="scheduler">负责执行节点的调度器。</param>
    public WorkflowRunner(WorkflowScheduler scheduler)
    {
        ArgumentNullException.ThrowIfNull(scheduler);
        this.scheduler = scheduler;
    }

    /// <inheritdoc />
    public Task RunAsync(
        Workflow workflow,
        IProgress<NodeExecutionEvent> progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        ArgumentNullException.ThrowIfNull(progress);
        cancellationToken.ThrowIfCancellationRequested();
        if (workflow.Nodes.Count == 0)
        {
            throw new InvalidOperationException("请先添加节点或打开示例工作流。");
        }

        // 在任何节点开始产生文件或网络副作用之前，先检查可在本地确定的输入错误。
        var connected = workflow.Edges.Select(edge => (edge.TargetNodeId, edge.TargetPortId)).ToHashSet();
        var descriptors = new Dictionary<Type, ConfigDescriptor>();
        foreach (var node in workflow.Nodes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (node.TypeId.StartsWith("core.", StringComparison.Ordinal) &&
                node.Inputs.FirstOrDefault(input => !connected.Contains((node.Id, input.Id))) is { } port)
            {
                throw new WorkflowExecutionException(node.Id, new InvalidOperationException($"请连接输入端口“{port.Name}”。"));
            }

            var type = node.Config.GetType();
            if (!descriptors.TryGetValue(type, out var descriptor))
            {
                descriptor = ConfigDescriptor.Create(type);
                descriptors.Add(type, descriptor);
            }

            foreach (var field in descriptor.Fields)
            {
                if (field.Required && (field.GetValue(node.Config) is not { } value ||
                    value is string text && string.IsNullOrWhiteSpace(text)))
                {
                    throw new WorkflowExecutionException(node.Id, new InvalidOperationException($"请在属性面板填写“{field.Label}”。"));
                }
            }
        }

        return scheduler.ExecuteAsync(workflow, progress, cancellationToken);
    }
}
