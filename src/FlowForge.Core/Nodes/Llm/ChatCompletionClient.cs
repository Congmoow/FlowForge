using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using FlowForge.Core.Abstractions;
using Polly;
using Polly.Retry;
using Polly.Timeout;

namespace FlowForge.Core.Nodes.Llm;

/// <summary>复用非流式 Chat Completions 协议，服务商节点只负责各自的端口、配置和地址。</summary>
internal sealed class ChatCompletionClient(string provider, ISecretStore secretStore, HttpClient httpClient)
{
    private static readonly ResiliencePipeline<HttpResponseMessage> Pipeline = CreatePipeline();

    internal async ValueTask<string> CompleteAsync(
        Uri endpoint,
        string model,
        double temperature,
        string secretId,
        string prompt,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(secretId))
        {
            throw new SecretStoreException($"{provider} 节点未配置 API Key 密钥引用。");
        }

        var key = await secretStore.GetSecretAsync(secretId, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new SecretStoreException($"未找到 {provider} 节点引用的 API Key。");
        }

        var body = new ChatRequest(model, temperature, [new Message("user", prompt)]);
        using var response = await Pipeline.ExecuteAsync(async token =>
        {
            // HttpRequestMessage 不能重复发送。密钥限于当前请求，不写入共享客户端的默认请求头。
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = JsonContent.Create(body, options: JsonSerializerOptions.Web),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            // 非流式请求在超时范围内读完响应体，避免只收到响应头后一直等待。
            return await httpClient.SendAsync(request, HttpCompletionOption.ResponseContentRead, token).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);

        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<ChatResponse>(JsonSerializerOptions.Web, cancellationToken)
            .ConfigureAwait(false);
        return result?.Choices?.FirstOrDefault()?.Message?.Content
            ?? throw new InvalidOperationException($"{provider} 响应不包含可用的回答内容。");
    }

    private static ResiliencePipeline<HttpResponseMessage> CreatePipeline()
    {
        return new ResiliencePipelineBuilder<HttpResponseMessage>()
            .AddRetry(new RetryStrategyOptions<HttpResponseMessage>
            {
                MaxRetryAttempts = 2,
                Delay = TimeSpan.FromMilliseconds(100),
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = false,
                ShouldHandle = new PredicateBuilder<HttpResponseMessage>()
                    .Handle<HttpRequestException>()
                    .HandleResult(static response =>
                        response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout
                        || (int)response.StatusCode >= 500),
                OnRetry = static arguments =>
                {
                    arguments.Outcome.Result?.Dispose();
                    return default;
                },
            })
            .AddTimeout(new TimeoutStrategyOptions { Timeout = TimeSpan.FromSeconds(30) })
            .Build();
    }

    private sealed record ChatRequest(string Model, double Temperature, Message[] Messages);
    private sealed record Message(string Role, string? Content);
    private sealed record ChatResponse(Choice?[]? Choices);
    private sealed record Choice(Message? Message);
}
