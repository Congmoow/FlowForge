namespace FlowForge.Core.Execution;

/// <summary>
/// 控制工作流调度器与边路由器的背压容量、单节点超时和取消宽限策略。
/// </summary>
public sealed record ExecutionOptions
{
    /// <summary>默认每条边 Channel 的有界容量，用于提供异步背压。</summary>
    public const int DefaultChannelCapacity = 256;

    /// <summary>
    /// 默认执行选项（每边有界容量 256、不强制单节点超时与取消宽限）。
    /// </summary>
    public static ExecutionOptions Default { get; } = new();

    /// <summary>
    /// 每条边 Channel 的有界容量；为 <see langword="null"/> 时退回无界 Channel。
    /// </summary>
    public int? ChannelCapacity { get; init; } = DefaultChannelCapacity;

    /// <summary>
    /// 单个节点允许执行的最长时间；为 <see langword="null"/> 时不限制单节点时长。
    /// </summary>
    public TimeSpan? NodeTimeout { get; init; }

    /// <summary>
    /// 外部取消触发后等待不合作节点退出的宽限时间；为 <see langword="null"/> 时一直等待所有节点协作结束。
    /// </summary>
    public TimeSpan? CancellationGracePeriod { get; init; }

    /// <summary>
    /// 校验执行选项的取值范围。
    /// </summary>
    public void Validate()
    {
        if (ChannelCapacity is <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(ChannelCapacity),
                "Channel 有界容量必须为正整数，或为 null 表示无界。");
        }

        if (NodeTimeout is { } timeout && timeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(NodeTimeout),
                "单节点执行超时必须大于 0。");
        }

        if (CancellationGracePeriod is { } grace && grace <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(CancellationGracePeriod),
                "取消宽限时长必须大于 0。");
        }
    }
}
