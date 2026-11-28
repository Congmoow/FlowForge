using System.Collections.Immutable;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Rendering.SceneGraph;
using FlowForge.App.Controls;

namespace FlowForge.App.Canvas;

/// <summary>
/// 连线 retained 绘制操作，缓存贝塞尔几何、柔和描边、选中高亮和流向箭头。
/// </summary>
public sealed class EdgeDrawOperation : ICustomDrawOperation
{
    private const int CurveSegments = 32;
    private static readonly Color SelectedLightColor = Color.Parse("#2563EB");
    private static readonly Color SelectedDarkColor = Color.Parse("#60A5FA");
    private static readonly Color SelectedLightHaloColor = Color.Parse("#362563EB");
    private static readonly Color SelectedDarkHaloColor = Color.Parse("#4560A5FA");

    private readonly ImmutablePen pen;
    private readonly ImmutablePen haloPen;
    private readonly (Point First, Point Second) controlPoints;
    private readonly ImmutableArray<Point> renderPoints;
    private readonly (Point Tip, Point LeftWing, Point RightWing)? arrowHead;
    private PathGeometry? geometry;
    private bool disposed;

    /// <summary>初始化连线绘制操作。</summary>
    /// <param name="snapshot">不可变绘制快照。</param>
    public EdgeDrawOperation(EdgeDrawSnapshot snapshot)
    {
        Snapshot = snapshot;
        var theme = CanvasVisualTheme.ForTheme(snapshot.IsDarkTheme);
        controlPoints = BezierEdgeShape.CalculateControlPoints(snapshot.StartPoint, snapshot.EndPoint);
        var strokeWidth = snapshot.IsSelected ? snapshot.StrokeWidth + 1 : snapshot.StrokeWidth;
        Bounds = BezierBounds.GetBounds(
            snapshot.StartPoint,
            snapshot.EndPoint,
            strokeWidth);
        renderPoints = CreateRenderPoints(snapshot.StartPoint, snapshot.EndPoint, controlPoints);
        var strokeColor = snapshot.IsSelected
            ? (snapshot.IsDarkTheme ? SelectedDarkColor : SelectedLightColor)
            : theme.EdgeColor;
        var haloColor = snapshot.IsSelected
            ? (snapshot.IsDarkTheme ? SelectedDarkHaloColor : SelectedLightHaloColor)
            : theme.EdgeHaloColor;
        pen = CanvasPenCache.Get(strokeColor, strokeWidth);
        haloPen = CanvasPenCache.Get(haloColor, strokeWidth + 3);
        arrowHead = CreateArrowHead(renderPoints);
    }

    /// <summary>不可变连线绘制快照。</summary>
    public EdgeDrawSnapshot Snapshot { get; }

    /// <summary>按需创建并缓存的贝塞尔几何。</summary>
    public PathGeometry Geometry => geometry ??= BezierEdgeShape.CreateGeometry(
        Snapshot.StartPoint,
        Snapshot.EndPoint);

    /// <summary>缓存的连线 world bounds。</summary>
    public Rect Bounds { get; }

    /// <summary>操作是否已经释放。</summary>
    public bool IsDisposed => disposed;

    /// <inheritdoc />
    public bool HitTest(Point p)
    {
        if (disposed)
        {
            return false;
        }

        var previous = renderPoints[0];
        var tolerance = Math.Max(4, Snapshot.StrokeWidth / 2 + 2);
        for (var index = 1; index < renderPoints.Length; index++)
        {
            var current = renderPoints[index];
            if (DistanceToSegment(p, previous, current) <= tolerance)
            {
                return true;
            }

            previous = current;
        }

        return false;
    }

    /// <inheritdoc />
    public void Render(ImmediateDrawingContext context)
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        for (var index = 1; index < renderPoints.Length; index++)
        {
            context.DrawLine(haloPen, renderPoints[index - 1], renderPoints[index]);
        }

        for (var index = 1; index < renderPoints.Length; index++)
        {
            context.DrawLine(pen, renderPoints[index - 1], renderPoints[index]);
        }

        if (arrowHead is { } arrow)
        {
            context.DrawLine(pen, arrow.LeftWing, arrow.Tip);
            context.DrawLine(pen, arrow.RightWing, arrow.Tip);
        }
    }

    /// <inheritdoc />
    public bool Equals(ICustomDrawOperation? other)
    {
        return other is EdgeDrawOperation operation
            && Snapshot.Equals(operation.Snapshot);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return Equals(obj as ICustomDrawOperation);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        return Snapshot.GetHashCode();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        disposed = true;
    }

    private static ImmutableArray<Point> CreateRenderPoints(
        Point startPoint,
        Point endPoint,
        (Point First, Point Second) controls)
    {
        var points = ImmutableArray.CreateBuilder<Point>(CurveSegments + 1);
        points.Add(startPoint);
        for (var index = 1; index <= CurveSegments; index++)
        {
            var t = index / (double)CurveSegments;
            var inverse = 1 - t;
            points.Add(new Point(
                inverse * inverse * inverse * startPoint.X
                    + 3 * inverse * inverse * t * controls.First.X
                    + 3 * inverse * t * t * controls.Second.X
                    + t * t * t * endPoint.X,
                inverse * inverse * inverse * startPoint.Y
                    + 3 * inverse * inverse * t * controls.First.Y
                    + 3 * inverse * t * t * controls.Second.Y
                    + t * t * t * endPoint.Y));
        }

        return points.MoveToImmutable();
    }

    private static (Point Tip, Point LeftWing, Point RightWing)? CreateArrowHead(ImmutableArray<Point> points)
    {
        if (points.Length < 2)
        {
            return null;
        }

        var end = points[^1];
        var previous = points[^2];
        var tangent = end - previous;
        var length = Math.Sqrt(tangent.X * tangent.X + tangent.Y * tangent.Y);
        if (length <= double.Epsilon)
        {
            return null;
        }

        var dir = new Vector(tangent.X / length, tangent.Y / length);
        var perp = new Vector(-dir.Y, dir.X);
        var tip = end - dir * 6.5;
        var wingBack = tip - dir * 6.5;
        return (tip, wingBack + perp * 3.5, wingBack - perp * 3.5);
    }

    private static double DistanceToSegment(Point point, Point start, Point end)
    {
        var segment = end - start;
        var lengthSquared = segment.X * segment.X + segment.Y * segment.Y;
        if (lengthSquared <= double.Epsilon)
        {
            var distance = point - start;
            return Math.Sqrt(distance.X * distance.X + distance.Y * distance.Y);
        }

        var offset = point - start;
        var projection = Math.Clamp(
            (offset.X * segment.X + offset.Y * segment.Y) / lengthSquared,
            0,
            1);
        var closest = start + segment * projection;
        var difference = point - closest;
        return Math.Sqrt(difference.X * difference.X + difference.Y * difference.Y);
    }
}
