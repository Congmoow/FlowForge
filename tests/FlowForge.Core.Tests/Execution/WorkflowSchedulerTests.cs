using System.Collections.Concurrent;
using System.Diagnostics;
using FluentAssertions;
using FlowForge.Core.Abstractions;
using FlowForge.Core.Execution;
using FlowForge.Core.Graph;

namespace FlowForge.Core.Tests.Execution;

public sealed class WorkflowSchedulerTests
{
    [Fact]
    public async Task ExecuteAsync_EmptyWorkflow_CompletesWithoutEventsAsync()
    {
        var progress = new RecordingProgress();

        await new WorkflowScheduler().ExecuteAsync(new Workflow(), progress, CancellationToken.None);

        progress.Events.Should().BeEmpty();
    }

    [Fact]
    public async Task ExecuteAsync_StreamingEdge_StartsDownstreamBeforeSourceCompletesAsync()
    {
        var output = new TestPort<int>("output", "输出");
        var input = new TestPort<int>("input", "输入");
        var releaseSource = CreateCompletionSource();
        var targetReceived = new TaskCompletionSource<int?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var source = new ScriptedNode(
            outputs: [output],
            execute: async (context, ct) =>
            {
                await context.WriteAsync(output, 42, ct);
                await releaseSource.Task.WaitAsync(ct);
            });
        var target = new ScriptedNode(
            inputs: [input],
            execute: async (context, ct) =>
            {
                targetReceived.TrySetResult(await context.ReadAsync(input, ct));
            });
        var workflow = CreateWorkflow(source, target);
        workflow.AddEdge(CreateEdge(source, output, target, input));

        var execution = new WorkflowScheduler().ExecuteAsync(workflow, progress: null, CancellationToken.None);
        var received = await targetReceived.Task.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);

        received.Should().Be(42);
        execution.IsCompleted.Should().BeFalse();

        releaseSource.TrySetResult();
        await execution;
    }

    [Fact]
    public async Task ExecuteAsync_CyclicWorkflow_ThrowsBeforeStartingAnyNodeAsync()
    {
        var firstInput = new TestPort<string>("input", "输入");
        var firstOutput = new TestPort<string>("output", "输出");
        var secondInput = new TestPort<string>("input", "输入");
        var secondOutput = new TestPort<string>("output", "输出");
        var first = new ScriptedNode(inputs: [firstInput], outputs: [firstOutput]);
        var second = new ScriptedNode(inputs: [secondInput], outputs: [secondOutput]);
        var workflow = CreateWorkflow(first, second);
        workflow.AddEdge(CreateEdge(first, firstOutput, second, secondInput));
        workflow.AddEdge(CreateEdge(second, secondOutput, first, firstInput));

        var action = async () => await new WorkflowScheduler().ExecuteAsync(workflow, progress: null, CancellationToken.None);

        await action.Should().ThrowAsync<CyclicGraphException>();
        first.ExecutionCount.Should().Be(0);
        second.ExecutionCount.Should().Be(0);
    }

    [Fact]
    public async Task ExecuteAsync_NodeFailure_ThrowsRootFailureAndCancelsSiblingAsync()
    {
        var siblingStarted = CreateCompletionSource();
        var siblingCancelled = CreateCompletionSource();
        var expected = new InvalidOperationException("boom");
        var failing = new ScriptedNode(execute: async (_, ct) =>
        {
            await siblingStarted.Task.WaitAsync(ct);
            throw expected;
        });
        var sibling = new ScriptedNode(execute: async (_, ct) =>
        {
            siblingStarted.TrySetResult();
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            }
            catch (OperationCanceledException)
            {
                siblingCancelled.TrySetResult();
                throw;
            }
        });
        var workflow = CreateWorkflow(failing, sibling);

        var action = async () => await new WorkflowScheduler().ExecuteAsync(workflow, progress: null, CancellationToken.None);

        var exception = (await action.Should().ThrowAsync<WorkflowExecutionException>()).Which;
        exception.NodeId.Should().Be(failing.Id);
        exception.InnerException.Should().BeSameAs(expected);
        await siblingCancelled.Task.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ExecuteAsync_ExternalCancellation_StopsCooperativeNodeWithinBudgetAsync()
    {
        var started = CreateCompletionSource();
        var node = new ScriptedNode(execute: async (_, ct) =>
        {
            started.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
        });
        var workflow = CreateWorkflow(node);
        using var cancellation = new CancellationTokenSource();
        var execution = new WorkflowScheduler().ExecuteAsync(workflow, progress: null, cancellation.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);

        var stopwatch = Stopwatch.StartNew();
        cancellation.Cancel();
        OperationCanceledException? caught = null;
        try
        {
            await execution;
        }
        catch (OperationCanceledException exception)
        {
            caught = exception;
        }

        // 在进入 FluentAssertions 断言前停止计时，避免把断言库冷启动/JIT 耗时计入取消预算。
        stopwatch.Stop();

        caught.Should().NotBeNull();
        stopwatch.Elapsed.Should().BeLessThan(TimeSpan.FromMilliseconds(200));
    }

    [Fact]
    public async Task ExecuteAsync_SuccessfulNode_ReportsRunningThenSucceededAsync()
    {
        var node = new ScriptedNode();
        var progress = new RecordingProgress();

        await new WorkflowScheduler().ExecuteAsync(CreateWorkflow(node), progress, CancellationToken.None);

        progress.Events.Should().Equal(
            new NodeExecutionEvent(node.Id, NodeExecutionStatus.Running),
            new NodeExecutionEvent(node.Id, NodeExecutionStatus.Succeeded));
    }

    [Fact]
    public async Task ExecuteAsync_FailingNode_ReportsRunningThenFailedAsync()
    {
        var expected = new InvalidOperationException("失败");
        var node = new ScriptedNode(execute: (_, _) => ValueTask.FromException(expected));
        var progress = new RecordingProgress();

        var action = async () => await new WorkflowScheduler().ExecuteAsync(CreateWorkflow(node), progress, CancellationToken.None);

        await action.Should().ThrowAsync<WorkflowExecutionException>();
        progress.Events.Should().HaveCount(2);
        progress.Events[0].Should().Be(new NodeExecutionEvent(node.Id, NodeExecutionStatus.Running));
        progress.Events[1].NodeId.Should().Be(node.Id);
        progress.Events[1].Status.Should().Be(NodeExecutionStatus.Failed);
        progress.Events[1].Error.Should().BeSameAs(expected);
    }

    [Fact]
    public async Task ExecuteAsync_EmptyWorkflow_CompletesWithoutErrorAsync()
    {
        var workflow = new Workflow();

        await new WorkflowScheduler().ExecuteAsync(workflow, progress: null, CancellationToken.None);

        workflow.Nodes.Should().BeEmpty();
    }

    [Fact]
    public async Task ExecuteAsync_PreCancelledToken_ThrowsWithoutStartingNodesAsync()
    {
        var node = new ScriptedNode();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var action = async () => await new WorkflowScheduler().ExecuteAsync(CreateWorkflow(node), progress: null, cancellation.Token);

        await action.Should().ThrowAsync<OperationCanceledException>();
        node.ExecutionCount.Should().Be(0);
    }

    [Fact]
    public async Task ExecuteAsync_ThrowingProgressReporter_DoesNotFailWorkflowAsync()
    {
        var node = new ScriptedNode();
        var reporter = new ThrowingProgress();

        await new WorkflowScheduler().ExecuteAsync(CreateWorkflow(node), reporter, CancellationToken.None);

        node.ExecutionCount.Should().Be(1);
        reporter.CallCount.Should().Be(2);
    }

    [Fact]
    public async Task ExecuteAsync_SimultaneousFailures_PreservesFirstRootCauseAsync()
    {
        var firstFailed = CreateCompletionSource();
        var firstError = new InvalidOperationException("首个失败");
        var secondError = new InvalidOperationException("次要失败");
        var first = new ScriptedNode(execute: (_, _) =>
        {
            firstFailed.TrySetResult();
            return ValueTask.FromException(firstError);
        });
        var second = new ScriptedNode(execute: async (_, _) =>
        {
            await firstFailed.Task.WaitAsync(TimeSpan.FromSeconds(1), CancellationToken.None);
            throw secondError;
        });

        var action = async () => await new WorkflowScheduler().ExecuteAsync(CreateWorkflow(first, second), progress: null, CancellationToken.None);

        var exception = (await action.Should().ThrowAsync<WorkflowExecutionException>()).Which;
        exception.InnerException.Should().BeOneOf(firstError, secondError);
    }

    [Fact]
    public async Task ExecuteAsync_NodeExceedsNodeTimeout_FailsWithNodeTimeoutExceptionAndCancelsSiblingAsync()
    {
        var siblingCancelled = CreateCompletionSource();
        var slow = new ScriptedNode(execute: async (_, ct) => await Task.Delay(Timeout.InfiniteTimeSpan, ct));
        var sibling = new ScriptedNode(execute: async (_, ct) =>
        {
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            }
            catch (OperationCanceledException)
            {
                siblingCancelled.TrySetResult();
                throw;
            }
        });
        var scheduler = new WorkflowScheduler(new ExecutionOptions { NodeTimeout = TimeSpan.FromMilliseconds(80) });
        var progress = new RecordingProgress();

        var action = async () => await scheduler.ExecuteAsync(CreateWorkflow(slow, sibling), progress, CancellationToken.None);

        var exception = (await action.Should().ThrowAsync<WorkflowExecutionException>()).Which;
        var timeoutError = exception.InnerException.Should().BeOfType<NodeTimeoutException>().Subject;
        timeoutError.NodeId.Should().Be(exception.NodeId);
        timeoutError.Timeout.Should().Be(TimeSpan.FromMilliseconds(80));
        await siblingCancelled.Task.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
        progress.Events.Should().Contain(e => e.NodeId == exception.NodeId && e.Status == NodeExecutionStatus.Failed);
    }

    [Fact]
    public async Task ExecuteAsync_UpstreamCompletesWithoutOutput_FailsDownstreamWithDomainExceptionAsync()
    {
        var sourceOutput = new TestPort<string>("output", "输出");
        var targetInput = new TestPort<string>("input", "输入");
        var silentSource = new ScriptedNode(outputs: [sourceOutput]);
        var consumer = new ScriptedNode(
            inputs: [targetInput],
            execute: async (ctx, ct) => _ = await ctx.ReadAsync(targetInput, ct));
        var workflow = CreateWorkflow(silentSource, consumer);
        workflow.AddEdge(CreateEdge(silentSource, sourceOutput, consumer, targetInput));

        var action = async () => await new WorkflowScheduler().ExecuteAsync(workflow, progress: null, CancellationToken.None);

        var exception = (await action.Should().ThrowAsync<WorkflowExecutionException>()).Which;
        exception.NodeId.Should().Be(consumer.Id);
        var portError = exception.InnerException.Should().BeOfType<UpstreamCompletedWithoutOutputException>().Subject;
        portError.SourceNodeId.Should().Be(silentSource.Id);
        portError.PortId.Should().Be(targetInput.Id);
    }

    [Fact]
    public async Task ExecuteAsync_UnresponsiveNodeWithGracePeriod_CancelsWithinGraceBudgetAsync()
    {
        var started = CreateCompletionSource();
        var releaseBackgroundNode = CreateCompletionSource();
        var unresponsive = new ScriptedNode(execute: async (_, _) =>
        {
            started.TrySetResult();
            await releaseBackgroundNode.Task.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        });
        using var cancellation = new CancellationTokenSource();
        var scheduler = new WorkflowScheduler(new ExecutionOptions
        {
            CancellationGracePeriod = TimeSpan.FromMilliseconds(60),
        });
        var execution = scheduler.ExecuteAsync(CreateWorkflow(unresponsive), progress: null, cancellation.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);

        var stopwatch = Stopwatch.StartNew();
        cancellation.Cancel();
        OperationCanceledException? caught = null;
        try
        {
            await execution;
        }
        catch (OperationCanceledException exception)
        {
            caught = exception;
        }

        stopwatch.Stop();
        releaseBackgroundNode.TrySetResult();

        caught.Should().NotBeNull();
        stopwatch.Elapsed.Should().BeLessThan(TimeSpan.FromMilliseconds(400));
    }

    private sealed class ThrowingProgress : IProgress<NodeExecutionEvent>
    {
        private int _callCount;

        public int CallCount => Volatile.Read(ref _callCount);

        public void Report(NodeExecutionEvent value)
        {
            Interlocked.Increment(ref _callCount);
            throw new InvalidOperationException("进度接收器异常");
        }
    }

    private static Workflow CreateWorkflow(params INode[] nodes)
    {
        var workflow = new Workflow();
        foreach (var node in nodes)
        {
            workflow.AddNode(node);
        }

        return workflow;
    }

    private static WorkflowEdge CreateEdge(INode source, IPort sourcePort, INode target, IPort targetPort)
    {
        return new WorkflowEdge(Guid.NewGuid(), source.Id, sourcePort.Id, target.Id, targetPort.Id);
    }

    private static TaskCompletionSource CreateCompletionSource()
    {
        return new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class RecordingProgress : IProgress<NodeExecutionEvent>
    {
        private readonly ConcurrentQueue<NodeExecutionEvent> _events = new();

        public NodeExecutionEvent[] Events => _events.ToArray();

        public void Report(NodeExecutionEvent value)
        {
            _events.Enqueue(value);
        }
    }

    private sealed record TestConfig : INodeConfig;

    private sealed class TestPort<T>(string id, string name) : IPort<T>
    {
        public string Id { get; } = id;

        public string Name { get; } = name;

        public Type DataType => typeof(T);
    }

    private sealed class ScriptedNode(
        IReadOnlyList<IPort>? inputs = null,
        IReadOnlyList<IPort>? outputs = null,
        Func<IExecutionContext, CancellationToken, ValueTask>? execute = null) : INode
    {
        private readonly Func<IExecutionContext, CancellationToken, ValueTask> _execute =
            execute ?? ((_, _) => ValueTask.CompletedTask);
        private int _executionCount;

        public Guid Id { get; } = Guid.NewGuid();

        public string TypeId => "test.scripted";

        public IReadOnlyList<IPort> Inputs { get; } = inputs ?? [];

        public IReadOnlyList<IPort> Outputs { get; } = outputs ?? [];

        public INodeConfig Config { get; set; } = new TestConfig();

        public int ExecutionCount => Volatile.Read(ref _executionCount);

        public ValueTask ExecuteAsync(IExecutionContext ctx, CancellationToken ct)
        {
            Interlocked.Increment(ref _executionCount);
            return _execute(ctx, ct);
        }
    }
}
