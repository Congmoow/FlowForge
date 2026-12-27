using System.Diagnostics;
using FlowForge.App.ViewModels;
using FlowForge.Core.Execution;

namespace FlowForge.App.Services;

/// <summary>按采集顺序在发起运行的上下文刷新节点，每次运行拥有自己的队列和节点索引。</summary>
internal sealed class RunProgress(IEnumerable<NodeViewModel> nodes) : IProgress<NodeExecutionEvent>
{
    private readonly SynchronizationContext? context = SynchronizationContext.Current;
    private readonly Dictionary<Guid, NodeViewModel> byId = nodes.ToDictionary(node => node.Id);
    private readonly Dictionary<Guid, long> starts = [];
    private readonly Queue<(NodeExecutionEvent Event, long Time)> pending = new();
    private readonly Lock gate = new();
    private bool posted;
    private bool closed;

    public void Report(NodeExecutionEvent value)
    {
        lock (gate)
        {
            if (closed)
            {
                return;
            }

            pending.Enqueue((value, Stopwatch.GetTimestamp()));
            if (posted)
            {
                return;
            }

            posted = true;
        }

        if (context is null || ReferenceEquals(context, SynchronizationContext.Current))
        {
            Drain();
        }
        else
        {
            context.Post(static state => ((RunProgress)state!).Drain(), this);
        }
    }

    internal void Complete(NodeExecutionVisualState remaining)
    {
        lock (gate)
        {
            closed = true;
            Drain();
            foreach (var node in byId.Values.Where(node => node.ExecutionState == NodeExecutionVisualState.Running))
            {
                node.ExecutionState = remaining;
            }
        }
    }

    private void Drain()
    {
        lock (gate)
        {
            posted = false;
            while (pending.TryDequeue(out var entry))
            {
                var update = entry.Event;
                if (!byId.TryGetValue(update.NodeId, out var node))
                {
                    continue;
                }

                if (update.Status == NodeExecutionStatus.Running)
                {
                    starts[update.NodeId] = entry.Time;
                }
                else if (starts.Remove(update.NodeId, out var start))
                {
                    node.ElapsedText = $"{Stopwatch.GetElapsedTime(start, entry.Time).TotalMilliseconds:N1} ms";
                }

                node.ExecutionState = update.Status switch
                {
                    NodeExecutionStatus.Running => NodeExecutionVisualState.Running,
                    NodeExecutionStatus.Succeeded => NodeExecutionVisualState.Success,
                    NodeExecutionStatus.Failed => NodeExecutionVisualState.Failed,
                    _ => NodeExecutionVisualState.Idle,
                };
            }
        }
    }
}
