using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Avalonia;

namespace FlowForge.App.Diagnostics;

/// <summary>
/// 描述冷启动耗时探针（<c>--startup-probe</c>）的命令行参数。
/// </summary>
public sealed record StartupProbeOptions
{
    /// <summary>冷启动性能预算（毫秒），对应 ADR-0006（&lt; 1.5 s）。</summary>
    public const double DefaultBudgetMilliseconds = 1500;

    /// <summary>被测代码提交标识；为空时回退读取 FLOWFORGE_PERF_COMMIT。</summary>
    public string? Commit { get; init; }

    /// <summary>探针 JSON 输出路径；为空时写入默认路径。</summary>
    public string? OutputPath { get; init; }

    /// <summary>
    /// 从应用命令行参数解析冷启动探针选项。
    /// </summary>
    /// <param name="args">命令行参数。</param>
    /// <param name="options">解析后的探针选项。</param>
    /// <returns>包含 <c>--startup-probe</c> 时返回 <see langword="true"/>。</returns>
    public static bool TryParse(IReadOnlyList<string> args, out StartupProbeOptions options)
    {
        ArgumentNullException.ThrowIfNull(args);

        var enabled = false;
        string? commit = null;
        string? outputPath = null;

        for (var index = 0; index < args.Count; index++)
        {
            var argument = args[index];
            if (string.Equals(argument, "--startup-probe", StringComparison.OrdinalIgnoreCase))
            {
                enabled = true;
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

        options = new StartupProbeOptions
        {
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
}

/// <summary>
/// 表示一次真实桌面窗口冷启动的耗时测量结果。
/// </summary>
/// <param name="Timestamp">采样完成时间（UTC）。</param>
/// <param name="FrameworkInitializationMs">从进程入口到 <c>App.OnFrameworkInitializationCompleted</c> 结束的耗时（ms）。</param>
/// <param name="WindowOpenedMs">从进程入口到主窗口 <c>Opened</c> 可交互的耗时（ms）。</param>
/// <param name="BudgetMs">冷启动预算上限（ms）。</param>
/// <param name="WorkingSetBytes">窗口打开时的进程 WorkingSet64。</param>
/// <param name="Metadata">运行环境与提交元数据。</param>
public sealed record StartupProbeResult(
    DateTimeOffset Timestamp,
    double FrameworkInitializationMs,
    double WindowOpenedMs,
    double BudgetMs,
    long WorkingSetBytes,
    PerfRunMetadata Metadata)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>是否满足冷启动预算。</summary>
    public bool Passed => WindowOpenedMs < BudgetMs;

    /// <summary>序列化为格式化的 UTF-8 JSON 文本。</summary>
    public string ToJson()
    {
        return JsonSerializer.Serialize(this, JsonOptions);
    }

    /// <summary>将冷启动结果异步写入 JSON 文件（UTF-8 无 BOM）。</summary>
    /// <param name="outputPath">目标文件路径。</param>
    /// <param name="cancellationToken">取消令牌。</param>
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
}

/// <summary>
/// 记录应用启动阶段高精度计时器状态。
/// </summary>
public static class StartupDiagnostics
{
    private static long startTimestamp;

    /// <summary>最近一次记录的冷启动结果（如存在）。</summary>
    public static StartupProbeResult? LastResult { get; private set; }

    /// <summary>
    /// 在进程入口处启动冷启动计时器。
    /// </summary>
    public static void MarkProcessStart()
    {
        Interlocked.CompareExchange(ref startTimestamp, Stopwatch.GetTimestamp(), 0);
    }

    /// <summary>
    /// 返回自启动标记以来的经过时间（毫秒）；未显式标记时从首次调用开始计时。
    /// </summary>
    public static double ElapsedMilliseconds()
    {
        MarkProcessStart();
        var started = Volatile.Read(ref startTimestamp);
        return Stopwatch.GetElapsedTime(started).TotalMilliseconds;
    }

    /// <summary>
    /// 创建并缓存一次冷启动结果。
    /// </summary>
    public static StartupProbeResult Record(
        double frameworkInitializationMs,
        double windowOpenedMs,
        Size windowSize,
        string? commit = null)
    {
        var result = new StartupProbeResult(
            DateTimeOffset.UtcNow,
            frameworkInitializationMs,
            windowOpenedMs,
            StartupProbeOptions.DefaultBudgetMilliseconds,
            Process.GetCurrentProcess().WorkingSet64,
            PerfRunMetadata.Capture(commit, windowSize));
        LastResult = result;
        return result;
    }
}
