using System.Collections.Concurrent;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace FlowForge.App.Canvas;

/// <summary>
/// 缓存画布中重复使用的 immutable 描边资源。
/// </summary>
internal static class CanvasPenCache
{
    private static readonly ImmutableDashStyle SolidDashStyle = new([], 0);
    private static readonly ConcurrentDictionary<PenKey, ImmutablePen> Pens = new();
    private static readonly ConcurrentDictionary<DashedPenKey, ImmutablePen> DashedPens = new();

    /// <summary>
    /// 获取指定颜色和线宽的共享实线描边。
    /// </summary>
    /// <param name="color">描边颜色。</param>
    /// <param name="thickness">描边线宽。</param>
    /// <returns>可安全共享的 immutable 描边。</returns>
    public static ImmutablePen Get(Color color, double thickness)
    {
        return Pens.GetOrAdd(
            new PenKey(color, thickness),
            static key => new ImmutablePen(
                new ImmutableSolidColorBrush(key.Color),
                key.Thickness,
                SolidDashStyle,
                PenLineCap.Round,
                PenLineJoin.Round,
                10));
    }

    /// <summary>
    /// 获取指定颜色、线宽与虚线周期的共享虚线/点阵描边。
    /// </summary>
    /// <param name="color">描边颜色。</param>
    /// <param name="thickness">描边线宽。</param>
    /// <param name="dashLength">实线段相对线宽的倍率。</param>
    /// <param name="gapLength">空白段相对线宽的倍率。</param>
    /// <returns>可安全共享的 immutable 虚线描边。</returns>
    public static ImmutablePen GetDashed(Color color, double thickness, double dashLength, double gapLength)
    {
        var quantizedThickness = Math.Round(thickness, 3);
        return DashedPens.GetOrAdd(
            new DashedPenKey(color, quantizedThickness, dashLength, gapLength),
            static key => new ImmutablePen(
                new ImmutableSolidColorBrush(key.Color),
                key.Thickness,
                new ImmutableDashStyle([key.DashLength, key.GapLength], 0),
                PenLineCap.Round,
                PenLineJoin.Round,
                10));
    }

    private readonly record struct PenKey(Color Color, double Thickness);

    private readonly record struct DashedPenKey(Color Color, double Thickness, double DashLength, double GapLength);
}
