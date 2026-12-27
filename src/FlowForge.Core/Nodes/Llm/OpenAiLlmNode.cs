using FlowForge.Core.Abstractions;
using FlowForge.Core.Nodes.Internal;

namespace FlowForge.Core.Nodes.Llm;

/// <summary>
/// 表示 OpenAI 聊天补全节点的配置。
/// </summary>
/// <param name="ApiKeySecretId">保存 API Key 的不透明密钥引用。</param>
/// <param name="Model">用于生成回答的模型标识。</param>
/// <param name="Temperature">控制输出随机性的温度值。</param>
/// <param name="BaseUrl">OpenAI 兼容服务的基础地址。</param>
public sealed record OpenAiLlmNodeConfig(
    [property: ConfigField(Label = "API Key 密钥引用", Editor = "Password", Required = true, Order = 0)]
    string ApiKeySecretId = "",
    [property: ConfigField(Label = "模型", Editor = "ComboBox", Options = "gpt-4o-mini,gpt-4o", Order = 1)]
    string Model = "gpt-4o-mini",
    [property: ConfigField(Label = "温度", Editor = "NumericUpDown", Min = 0, Max = 2, Order = 2)]
    double Temperature = 0.7,
    [property: ConfigField(Label = "服务地址", Editor = "TextBox", Required = true, Order = 3)]
    string BaseUrl = "https://api.openai.com/v1") : INodeConfig;

/// <summary>
/// 调用 OpenAI Chat Completions 接口并输出模型回答。
/// </summary>
public sealed class OpenAiLlmNode : INode
{
    private OpenAiLlmNodeConfig _config;
    private readonly ChatCompletionClient _client;

    /// <summary>
    /// 初始化使用新节点标识和默认配置的 OpenAI 聊天补全节点。
    /// </summary>
    /// <param name="secretStore">用于读取 API Key 的密钥存储。</param>
    /// <param name="httpClient">用于调用 OpenAI 兼容服务的 HTTP 客户端。</param>
    public OpenAiLlmNode(ISecretStore secretStore, HttpClient httpClient)
        : this(Guid.NewGuid(), new OpenAiLlmNodeConfig(), secretStore, httpClient)
    {
    }

    /// <summary>
    /// 初始化使用新节点标识和指定配置的 OpenAI 聊天补全节点。
    /// </summary>
    /// <param name="config">OpenAI 节点配置。</param>
    /// <param name="secretStore">用于读取 API Key 的密钥存储。</param>
    /// <param name="httpClient">用于调用 OpenAI 兼容服务的 HTTP 客户端。</param>
    public OpenAiLlmNode(
        OpenAiLlmNodeConfig config,
        ISecretStore secretStore,
        HttpClient httpClient)
        : this(Guid.NewGuid(), config, secretStore, httpClient)
    {
    }

    /// <summary>
    /// 初始化使用指定节点标识和配置的 OpenAI 聊天补全节点。
    /// </summary>
    /// <param name="id">跨会话保持稳定的节点标识。</param>
    /// <param name="config">OpenAI 节点配置。</param>
    /// <param name="secretStore">用于读取 API Key 的密钥存储。</param>
    /// <param name="httpClient">用于调用 OpenAI 兼容服务的 HTTP 客户端。</param>
    public OpenAiLlmNode(
        Guid id,
        OpenAiLlmNodeConfig config,
        ISecretStore secretStore,
        HttpClient httpClient)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(secretStore);
        ArgumentNullException.ThrowIfNull(httpClient);

        Id = id;
        _config = config;
        _client = new ChatCompletionClient("OpenAI", secretStore, httpClient);
        PromptInput = new NodePort<string>("prompt", "提示词");
        ResponseOutput = new NodePort<string>("response", "回答");
        Inputs = NodePortList.Create(PromptInput);
        Outputs = NodePortList.Create(ResponseOutput);
    }

    /// <summary>
    /// 获取跨会话保持稳定的节点标识。
    /// </summary>
    public Guid Id { get; }

    /// <summary>
    /// 获取 OpenAI 节点的稳定类型标识。
    /// </summary>
    public string TypeId => "core.llm.openai";

    /// <summary>
    /// 获取仅包含提示词输入端口的不可变集合。
    /// </summary>
    public IReadOnlyList<IPort> Inputs { get; }

    /// <summary>
    /// 获取仅包含回答输出端口的不可变集合。
    /// </summary>
    public IReadOnlyList<IPort> Outputs { get; }

    /// <summary>
    /// 获取提示词输入端口。
    /// </summary>
    public IPort<string> PromptInput { get; }

    /// <summary>
    /// 获取模型回答输出端口。
    /// </summary>
    public IPort<string> ResponseOutput { get; }

    /// <summary>
    /// 获取或设置 OpenAI 节点配置。
    /// </summary>
    public INodeConfig Config
    {
        get => _config;
        set => _config = value as OpenAiLlmNodeConfig
            ?? throw new ArgumentException($"配置必须是 {nameof(OpenAiLlmNodeConfig)}。", nameof(value));
    }

    /// <summary>
    /// 读取提示词和 API Key，调用 Chat Completions 接口后写入回答。
    /// </summary>
    /// <param name="ctx">当前节点的执行上下文。</param>
    /// <param name="ct">用于取消读取、网络调用和输出写入的令牌。</param>
    /// <returns>表示节点执行过程的异步结果。</returns>
    public async ValueTask ExecuteAsync(IExecutionContext ctx, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        ct.ThrowIfCancellationRequested();

        var config = _config;
        var prompt = await ctx.ReadAsync(PromptInput, ct).ConfigureAwait(false);
        var content = await _client.CompleteAsync(
            GetChatCompletionsEndpoint(config.BaseUrl),
            config.Model,
            config.Temperature,
            config.ApiKeySecretId,
            prompt ?? string.Empty,
            ct).ConfigureAwait(false);
        await ctx.WriteAsync(ResponseOutput, content, ct).ConfigureAwait(false);
    }

    private static Uri GetChatCompletionsEndpoint(string baseUrl)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var address)
            || (address.Scheme != Uri.UriSchemeHttps && address.Scheme != Uri.UriSchemeHttp))
        {
            throw new ArgumentException("OpenAI 服务基础地址必须是 HTTP 或 HTTPS 绝对地址。", nameof(baseUrl));
        }

        return new UriBuilder(address)
        {
            Path = address.AbsolutePath.TrimEnd('/') + "/chat/completions",
        }.Uri;
    }
}
