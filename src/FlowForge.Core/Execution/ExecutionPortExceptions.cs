namespace FlowForge.Core.Execution;

/// <summary>
/// 表示节点执行期间访问了无效端口。
/// </summary>
public class ExecutionPortException : InvalidOperationException
{
    /// <summary>
    /// 使用指定错误消息初始化异常。
    /// </summary>
    /// <param name="message">描述端口错误的消息。</param>
    public ExecutionPortException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// 表示执行上下文尝试读取未连接的输入端口。
/// </summary>
public sealed class UnconnectedInputPortException : ExecutionPortException
{
    /// <summary>
    /// 使用节点与端口标识初始化异常。
    /// </summary>
    /// <param name="nodeId">节点标识。</param>
    /// <param name="portId">端口标识。</param>
    public UnconnectedInputPortException(Guid nodeId, string portId)
        : base($"输入端口 {nodeId}/{portId} 未连接。")
    {
    }
}

/// <summary>
/// 表示 Channel 中的运行时值与声明端口类型不兼容。
/// </summary>
public sealed class PortValueTypeMismatchException : ExecutionPortException
{
    /// <summary>
    /// 使用端口和实际值类型初始化异常。
    /// </summary>
    /// <param name="nodeId">节点标识。</param>
    /// <param name="portId">端口标识。</param>
    /// <param name="expectedType">声明的数据类型。</param>
    /// <param name="actualType">实际值类型。</param>
    public PortValueTypeMismatchException(Guid nodeId, string portId, Type expectedType, Type actualType)
        : base($"端口 {nodeId}/{portId} 需要 {expectedType}，实际收到 {actualType}。")
    {
    }
}

/// <summary>
/// 表示上游节点已正常结束，但从未向已连接的输入端口写入任何数据。
/// </summary>
public sealed class UpstreamCompletedWithoutOutputException : ExecutionPortException
{
    /// <summary>
    /// 使用下游与上游端口标识初始化异常。
    /// </summary>
    /// <param name="nodeId">下游节点标识。</param>
    /// <param name="portId">下游输入端口标识。</param>
    /// <param name="sourceNodeId">上游节点标识。</param>
    /// <param name="sourcePortId">上游输出端口标识。</param>
    public UpstreamCompletedWithoutOutputException(
        Guid nodeId,
        string portId,
        Guid sourceNodeId,
        string sourcePortId)
        : base($"上游节点 {sourceNodeId}/{sourcePortId} 已结束，但未向输入端口 {nodeId}/{portId} 写入任何数据。")
    {
        NodeId = nodeId;
        PortId = portId;
        SourceNodeId = sourceNodeId;
        SourcePortId = sourcePortId;
    }

    /// <summary>下游节点标识。</summary>
    public Guid NodeId { get; }

    /// <summary>下游输入端口标识。</summary>
    public string PortId { get; }

    /// <summary>上游节点标识。</summary>
    public Guid SourceNodeId { get; }

    /// <summary>上游输出端口标识。</summary>
    public string SourcePortId { get; }
}

/// <summary>
/// 表示单个工作流节点超过配置的执行超时预算。
/// </summary>
public sealed class NodeTimeoutException : TimeoutException
{
    /// <summary>
    /// 使用超时节点标识和预算时长初始化异常。
    /// </summary>
    /// <param name="nodeId">超时的节点标识。</param>
    /// <param name="timeout">配置的超时预算。</param>
    public NodeTimeoutException(Guid nodeId, TimeSpan timeout)
        : base($"节点 {nodeId} 执行超时（上限 {timeout.TotalMilliseconds:F0} ms）。")
    {
        NodeId = nodeId;
        Timeout = timeout;
    }

    /// <summary>超时的节点标识。</summary>
    public Guid NodeId { get; }

    /// <summary>配置的超时预算。</summary>
    public TimeSpan Timeout { get; }
}
