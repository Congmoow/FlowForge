using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using FlowForge.Core.Nodes.DataSource;
using FlowForge.Core.Nodes.Sink;
using FlowForge.Core.Nodes.Transform;
using FlowForge.Core.Serialization;

namespace FlowForge.App.Diagnostics;

/// <summary>
/// 描述 100 节点工作流加载探针（<c>--load-probe</c>）的命令行参数。
/// </summary>
public sealed record WorkflowLoadProbeOptions
{
    /// <summary>100 节点工作流加载性能预算（毫秒），对应 ADR-0006（&lt; 200 ms）。</summary>
    public const double DefaultBudgetMilliseconds = 200;

    /// <summary>要生成并加载的节点数量。</summary>
    public int NodeCount { get; init; } = 100;

    /// <summary>确定性场景种子。</summary>
    public int Seed { get; init; } = PerfSamplingOptions.DefaultSeed;

    /// <summary>重复加载采样次数。</summary>
    public int Iterations { get; init; } = 5;

    /// <summary>被测提交标识。</summary>
    public string? Commit { get; init; }

    /// <summary>JSON 输出路径。</summary>
    public string? OutputPath { get; init; }

    /// <summary>
    /// 从命令行参数解析工作流加载探针选项。
    /// </summary>
    public static bool TryParse(IReadOnlyList<string> args, out WorkflowLoadProbeOptions options)
    {
        ArgumentNullException.ThrowIfNull(args);

        var enabled = false;
        var nodeCount = 100;
        var seed = PerfSamplingOptions.DefaultSeed;
        var iterations = 5;
        string? commit = null;
        string? outputPath = null;

        for (var index = 0; index < args.Count; index++)
        {
            var argument = args[index];
            if (string.Equals(argument, "--load-probe", StringComparison.OrdinalIgnoreCase))
            {
                enabled = true;
                continue;
            }

            if (TryReadOption(argument, "--nodes", args, ref index, out var nodesValue))
            {
                nodeCount = ParsePositiveInt(nodesValue, "nodes");
                continue;
            }

            if (TryReadOption(argument, "--seed", args, ref index, out var seedValue))
            {
                seed = ParseInt(seedValue, "seed");
                continue;
            }

            if (TryReadOption(argument, "--iterations", args, ref index, out var iterValue))
            {
                iterations = ParsePositiveInt(iterValue, "iterations");
                continue;
            }

            if (TryReadOption(argument, "--commit", args, ref index, out var commitValue))
            {
                commit = commitValue;
                continue;
            }

            if (TryReadOption(argument, "--output", args, ref index, out var outputValue))
            {
                outputPath = outputValue;
            }
        }

        options = new WorkflowLoadProbeOptions
        {
            NodeCount = nodeCount,
            Seed = seed,
            Iterations = iterations,
            Commit = commit,
            OutputPath = outputPath,
        };
        return enabled;
    }

    private static bool TryReadOption(
        string argument,
        string optionName,
        IReadOnlyList<string> args,
        ref int index,
        out string value)
    {
        if (argument.StartsWith(optionName + "=", StringComparison.OrdinalIgnoreCase))
        {
            value = argument[(optionName.Length + 1)..];
            return true;
        }

        if (!string.Equals(argument, optionName, StringComparison.OrdinalIgnoreCase))
        {
            value = string.Empty;
            return false;
        }

        if (++index >= args.Count || string.IsNullOrWhiteSpace(args[index]))
        {
            throw new FormatException($"命令行参数 {optionName} 缺少值。");
        }

        value = args[index];
        return true;
    }

    private static int ParsePositiveInt(string value, string name)
    {
        var parsed = ParseInt(value, name);
        if (parsed <= 0)
        {
            throw new ArgumentOutOfRangeException(name, $"命令行参数 --{name} 必须为正整数。");
        }

        return parsed;
    }

    private static int ParseInt(string value, string name)
    {
        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            throw new FormatException($"命令行参数 --{name} 不是有效整数：{value}。");
        }

        return parsed;
    }
}

/// <summary>
/// 表示工作流完整加载路径（文件读取 + 迁移 + NodeRegistry 创建 + 边校验）的耗时测量结果。
/// </summary>
public sealed record WorkflowLoadProbeResult(
    int NodeCount,
    int EdgeCount,
    int Seed,
    DateTimeOffset Timestamp,
    double ColdLoadMs,
    IReadOnlyList<double> SamplesMs,
    double BudgetMs,
    PerfRunMetadata Metadata)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>所有重复加载样本的算术平均耗时（ms）。</summary>
    public double AverageLoadMs => SamplesMs.Count == 0 ? 0 : SamplesMs.Average();

    /// <summary>所有重复加载样本的中位耗时（ms）。</summary>
    public double MedianLoadMs => CalculateMedian(SamplesMs);

    /// <summary>所有重复加载样本的最大耗时（ms）。</summary>
    public double MaxLoadMs => SamplesMs.Count == 0 ? 0 : SamplesMs.Max();

    /// <summary>中位加载耗时是否满足预算（&lt; 200 ms）。</summary>
    public bool Passed => MedianLoadMs < BudgetMs;

    /// <summary>序列化为格式化的 UTF-8 JSON 文本。</summary>
    public string ToJson()
    {
        return JsonSerializer.Serialize(this, JsonOptions);
    }

    /// <summary>异步写入 JSON 文件（UTF-8 无 BOM）。</summary>
    public async Task WriteJsonAsync(string outputPath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        var fullPath = Path.GetFullPath(outputPath);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await File.WriteAllTextAsync(
            fullPath,
            ToJson(),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            cancellationToken).ConfigureAwait(false);
    }

    private static double CalculateMedian(IReadOnlyList<double> values)
    {
        if (values.Count == 0)
        {
            return 0;
        }

        var sorted = values.OrderBy(value => value).ToArray();
        var middle = sorted.Length / 2;
        return sorted.Length % 2 == 1
            ? sorted[middle]
            : (sorted[middle - 1] + sorted[middle]) / 2.0;
    }
}

/// <summary>
/// 测量 100 节点工作流从磁盘 .ffw 文件到已校验领域图的端到端加载耗时。
/// </summary>
public static class WorkflowLoadProbe
{
    /// <summary>
    /// 生成确定性且端口强类型连通的 N 节点工作流文档。
    /// </summary>
    /// <param name="nodeCount">节点数量（至少为 2）。</param>
    /// <param name="seed">确定性种子。</param>
    /// <returns>满足 schema v1 的工作流文档。</returns>
    public static WorkflowDocument CreateDeterministicDocument(
        int nodeCount = 100,
        int seed = PerfSamplingOptions.DefaultSeed)
    {
        if (nodeCount < 2)
        {
            throw new ArgumentOutOfRangeException(nameof(nodeCount), "工作流加载探针至少需要 2 个节点。");
        }

        var random = new Random(seed);
        var nodes = new List<WorkflowNodeDocument>(nodeCount);
        var edges = new List<WorkflowEdgeDocument>(nodeCount - 1);

        var sourceId = CreateDeterministicGuid(random);
        nodes.Add(new WorkflowNodeDocument(
            sourceId,
            "core.datasource.text",
            new WorkflowNodePosition(0, 0),
            JsonSerializer.SerializeToElement(
                new TextDataSourceConfig("samples/data/stage3-people.csv", "utf-8"),
                WorkflowJsonSerializerOptions.Default)));

        var previousNodeId = sourceId;
        var previousOutputPort = "content";
        var previousOutputsString = true;

        // 交替连接 RegexExtract (string -> string[]) 与 TextConcat (string[] -> string)，
        // 保持全链路端口严格类型兼容，最后由 ConsoleSink (object) 收尾。
        for (var index = 1; index < nodeCount - 1; index++)
        {
            var nodeId = CreateDeterministicGuid(random);
            var column = index % 10;
            var row = index / 10;
            var position = new WorkflowNodePosition(column * 280, row * 140);

            if (previousOutputsString)
            {
                nodes.Add(new WorkflowNodeDocument(
                    nodeId,
                    "core.transform.regex-extract",
                    position,
                    JsonSerializer.SerializeToElement(
                        new RegexExtractNodeConfig("\\w+", 0),
                        WorkflowJsonSerializerOptions.Default)));
                edges.Add(new WorkflowEdgeDocument(
                    CreateDeterministicGuid(random),
                    previousNodeId,
                    previousOutputPort,
                    nodeId,
                    "text"));
                previousOutputPort = "matches";
                previousOutputsString = false;
            }
            else
            {
                nodes.Add(new WorkflowNodeDocument(
                    nodeId,
                    "core.transform.text-concat",
                    position,
                    JsonSerializer.SerializeToElement(
                        new TextConcatNodeConfig(","),
                        WorkflowJsonSerializerOptions.Default)));
                edges.Add(new WorkflowEdgeDocument(
                    CreateDeterministicGuid(random),
                    previousNodeId,
                    previousOutputPort,
                    nodeId,
                    "parts"));
                previousOutputPort = "result";
                previousOutputsString = true;
            }

            previousNodeId = nodeId;
        }

        var sinkId = CreateDeterministicGuid(random);
        nodes.Add(new WorkflowNodeDocument(
            sinkId,
            "core.sink.console",
            new WorkflowNodePosition((nodeCount - 1) % 10 * 280, (nodeCount - 1) / 10 * 140),
            JsonSerializer.SerializeToElement(
                new ConsoleSinkNodeConfig(),
                WorkflowJsonSerializerOptions.Default)));
        edges.Add(new WorkflowEdgeDocument(
            CreateDeterministicGuid(random),
            previousNodeId,
            previousOutputPort,
            sinkId,
            "value"));

        var metadata = new WorkflowMetadata(
            $"LoadProbe-{nodeCount}",
            DateTimeOffset.Parse("2026-08-05T00:00:00Z", CultureInfo.InvariantCulture),
            "0.1.0");
        return new WorkflowDocument(metadata, nodes, edges);
    }

    /// <summary>
    /// 从真实磁盘 .ffw 文件测量完整加载链路耗时（文件读取 + 迁移 + 节点创建 + 边校验）。
    /// </summary>
    public static async Task<WorkflowLoadProbeResult> MeasureFromFileAsync(
        string filePath,
        NodeRegistry registry,
        int iterations = 5,
        int seed = PerfSamplingOptions.DefaultSeed,
        string? commit = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(registry);
        if (iterations <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(iterations), "采样次数必须为正整数。");
        }

        var cold = await LoadOnceAsync(filePath, registry, cancellationToken).ConfigureAwait(false);
        var samples = new List<double>(iterations);
        for (var index = 0; index < iterations; index++)
        {
            var run = await LoadOnceAsync(filePath, registry, cancellationToken).ConfigureAwait(false);
            samples.Add(run.ElapsedMs);
        }

        return new WorkflowLoadProbeResult(
            cold.NodeCount,
            cold.EdgeCount,
            seed,
            DateTimeOffset.UtcNow,
            cold.ElapsedMs,
            samples,
            WorkflowLoadProbeOptions.DefaultBudgetMilliseconds,
            PerfRunMetadata.Capture(commit, windowSize: default));
    }

    /// <summary>
    /// 在临时目录写出确定性 .ffw 文件并运行完整加载探针。
    /// </summary>
    public static async Task<WorkflowLoadProbeResult> RunAsync(
        WorkflowLoadProbeOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        var document = CreateDeterministicDocument(options.NodeCount, options.Seed);
        var tempFile = Path.Combine(
            Path.GetTempPath(),
            $"flowforge-load-probe-{options.NodeCount}-{Guid.NewGuid():N}.ffw");
        try
        {
            await using (var writeStream = File.Create(tempFile))
            {
                await WorkflowSerializer.SaveAsync(document, writeStream, cancellationToken).ConfigureAwait(false);
            }

            var result = await MeasureFromFileAsync(
                tempFile,
                NodeRegistry.CreateDefault(),
                options.Iterations,
                options.Seed,
                options.Commit,
                cancellationToken).ConfigureAwait(false);

            if (!string.IsNullOrWhiteSpace(options.OutputPath))
            {
                await result.WriteJsonAsync(options.OutputPath, cancellationToken).ConfigureAwait(false);
            }

            return result;
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    private static async Task<(double ElapsedMs, int NodeCount, int EdgeCount)> LoadOnceAsync(
        string filePath,
        NodeRegistry registry,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        await using var stream = File.OpenRead(filePath);
        var document = await WorkflowSerializer.LoadAsync(stream, cancellationToken).ConfigureAwait(false);
        var workflow = WorkflowSerializer.CreateWorkflow(document, registry);
        stopwatch.Stop();
        return (stopwatch.Elapsed.TotalMilliseconds, workflow.Nodes.Count, workflow.Edges.Count);
    }

    private static Guid CreateDeterministicGuid(Random random)
    {
        Span<byte> bytes = stackalloc byte[16];
        random.NextBytes(bytes);
        return new Guid(bytes);
    }
}
