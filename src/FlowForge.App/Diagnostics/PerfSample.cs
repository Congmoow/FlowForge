using System.Text.Json;

namespace FlowForge.App.Diagnostics;

/// <summary>
/// 表示一个实际渲染采样窗口的性能数据。
/// </summary>
/// <param name="NodeCount">场景节点数量。</param>
/// <param name="Seed">场景确定性种子。</param>
/// <param name="Timestamp">采样窗口结束时间。</param>
/// <param name="Interval">采样窗口时长。</param>
/// <param name="RenderedFrames">窗口内背景层实际调用画布 Render 的次数。</param>
/// <param name="FramesPerSecond">按窗口时长折算的实际 FPS。</param>
/// <param name="WorkingSetBytes">采样时进程 WorkingSet64。</param>
/// <param name="RenderedSceneOperations">窗口内节点与连线 retained <c>ICustomDrawOperation.Render</c> 实际执行总次数。</param>
public sealed record PerfSample(
    int NodeCount,
    int Seed,
    DateTimeOffset Timestamp,
    TimeSpan Interval,
    long RenderedFrames,
    double FramesPerSecond,
    long WorkingSetBytes,
    long RenderedSceneOperations = 0);

/// <summary>
/// 表示一次完整性能采样运行及其聚合指标。
/// </summary>
public sealed record PerfRunResult(
    int NodeCount,
    int Seed,
    DateTimeOffset StartedAt,
    TimeSpan Warmup,
    TimeSpan Duration,
    IReadOnlyList<PerfSample> Samples)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>获取性能数据的来源和运行环境。</summary>
    public PerfRunMetadata Metadata { get; init; } =
        PerfRunMetadata.Capture(commit: null, windowSize: default);

    /// <summary>所有采样窗口 FPS 的算术平均值。</summary>
    public double AverageFramesPerSecond => Samples.Count == 0
        ? 0
        : Samples.Average(sample => sample.FramesPerSecond);

    /// <summary>所有采样窗口 FPS 的中位数（P50）。</summary>
    public double MedianFramesPerSecond => CalculatePercentile(0.50);

    /// <summary>所有采样窗口 FPS 的 95 分位数（P95）。</summary>
    public double P95FramesPerSecond => CalculatePercentile(0.95);

    /// <summary>最低 1% 采样窗口的平均 FPS（1% low），用于暴露尾延迟与卡顿。</summary>
    public double OnePercentLowFramesPerSecond => CalculateOnePercentLow();

    /// <summary>所有采样窗口中的最低 FPS。</summary>
    public double MinFramesPerSecond => Samples.Count == 0
        ? 0
        : Samples.Min(sample => sample.FramesPerSecond);

    /// <summary>所有采样窗口中的最高 FPS。</summary>
    public double MaxFramesPerSecond => Samples.Count == 0
        ? 0
        : Samples.Max(sample => sample.FramesPerSecond);

    /// <summary>所有采样窗口 FPS 的总体标准差。</summary>
    public double StandardDeviationFramesPerSecond => CalculateStandardDeviation();

    /// <summary>所有采样窗口内节点与连线绘制操作累计执行次数。</summary>
    public long TotalRenderedSceneOperations => Samples.Sum(sample => sample.RenderedSceneOperations);

    /// <summary>采样期间每秒实际执行的节点/连线绘制操作均速。</summary>
    public double AverageSceneOperationsPerSecond
    {
        get
        {
            var totalSeconds = Samples.Sum(sample => sample.Interval.TotalSeconds);
            return totalSeconds <= double.Epsilon
                ? 0
                : TotalRenderedSceneOperations / totalSeconds;
        }
    }

    /// <summary>所有采样窗口中的最高 WorkingSet64。</summary>
    public long PeakWorkingSetBytes => Samples.Count == 0
        ? 0
        : Samples.Max(sample => sample.WorkingSetBytes);

    /// <summary>没有任何画布绘制的时间段。保留原始样本，避免将后台暂停误判为有效采样。</summary>
    public int IntervalsWithoutFrames => Samples.Count(sample => sample.RenderedFrames == 0);

    /// <summary>每个采样区间都有实际绘制，且千节点场景满足 ADR-0006 的帧率和内存预算。</summary>
    public bool Passed => Samples.Count > 0 && IntervalsWithoutFrames == 0 && TotalRenderedSceneOperations > 0 &&
        (NodeCount != 1000 || (AverageFramesPerSecond >= 55 && PeakWorkingSetBytes < 300_000_000));

    /// <summary>
    /// 序列化为供无人值守采样使用的 JSON 文档。
    /// </summary>
    /// <returns>格式化的 UTF-8 兼容 JSON 文本。</returns>
    public string ToJson()
    {
        return JsonSerializer.Serialize(this, JsonOptions);
    }

    private double CalculatePercentile(double percentile)
    {
        if (Samples.Count == 0)
        {
            return 0;
        }

        var sorted = Samples.Select(sample => sample.FramesPerSecond).OrderBy(value => value).ToArray();
        if (sorted.Length == 1)
        {
            return sorted[0];
        }

        var position = percentile * (sorted.Length - 1);
        var lowerIndex = (int)Math.Floor(position);
        var upperIndex = (int)Math.Ceiling(position);
        if (lowerIndex == upperIndex)
        {
            return sorted[lowerIndex];
        }

        var fraction = position - lowerIndex;
        return sorted[lowerIndex] + (sorted[upperIndex] - sorted[lowerIndex]) * fraction;
    }

    private double CalculateOnePercentLow()
    {
        if (Samples.Count == 0)
        {
            return 0;
        }

        var sorted = Samples.Select(sample => sample.FramesPerSecond).OrderBy(value => value).ToArray();
        var count = Math.Max(1, (int)Math.Ceiling(sorted.Length * 0.01));
        return sorted.Take(count).Average();
    }

    private double CalculateStandardDeviation()
    {
        if (Samples.Count == 0)
        {
            return 0;
        }

        var mean = AverageFramesPerSecond;
        var variance = Samples.Average(sample =>
        {
            var delta = sample.FramesPerSecond - mean;
            return delta * delta;
        });
        return Math.Sqrt(variance);
    }
}
