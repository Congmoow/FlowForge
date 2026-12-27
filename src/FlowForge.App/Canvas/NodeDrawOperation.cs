using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Rendering.SceneGraph;
using FlowForge.App.Controls;
using FlowForge.App.ViewModels;

namespace FlowForge.App.Canvas;

/// <summary>
/// 节点 retained 绘制操作，持有不可变快照和缓存资源。
/// </summary>
public sealed class NodeDrawOperation : ICustomDrawOperation
{
    private static readonly IImmutableBrush Fill = new ImmutableSolidColorBrush(Color.Parse("#FFFFFF"));
    private static readonly FontFamily TextFont = new("Inter, Microsoft YaHei UI, PingFang SC, Noto Sans CJK SC");
    private static readonly IImmutableBrush PortFill = new ImmutableSolidColorBrush(Color.Parse("#108371"));
    private static readonly IImmutableBrush TextFill = new ImmutableSolidColorBrush(Color.Parse("#162839"));
    private static readonly IImmutableBrush Muted = new ImmutableSolidColorBrush(Color.Parse("#53697B"));
    private static readonly ImmutablePen PortPen = CreatePen(Color.Parse("#FFFFFF"), 2);
    private static readonly ImmutablePen Divider = CreatePen(Color.Parse("#E7EDF2"), 1);
    private static readonly ImmutablePen Selected = CreatePen(Color.Parse("#087D70"), 2.5);
    private static BoxShadows EmptyBoxShadows => default;
    private readonly ImmutablePen borderPen;
    private readonly IImmutableBrush stateBrush;
    private FormattedText? titleText;
    private FormattedText? bodyText;
    private FormattedText? statusText;
    private FormattedText? portText;
    private bool disposed;

    /// <summary>初始化节点绘制操作。</summary>
    /// <param name="snapshot">不可变绘制快照。</param>
    public NodeDrawOperation(NodeDrawSnapshot snapshot)
    {
        Snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
        borderPen = CreatePen(snapshot.BorderColor, snapshot.State == NodeExecutionVisualState.Idle ? 1.2 : 1.8);
        stateBrush = snapshot.State == NodeExecutionVisualState.Idle ? Muted : new ImmutableSolidColorBrush(snapshot.BorderColor);
    }

    /// <summary>不可变节点绘制快照。</summary>
    public NodeDrawSnapshot Snapshot { get; }

    /// <summary>缓存的节点标题文本。</summary>
    public FormattedText TitleText => titleText ??= CreateFormattedText(Snapshot.Title, 15, TextFill, 146, FontWeight.SemiBold);

    /// <summary>缓存的节点正文文本。</summary>
    public FormattedText BodyText => bodyText ??= CreateFormattedText(Snapshot.Summary ?? Snapshot.Body, 12, Muted, 146);

    internal FormattedText StatusText => statusText ??= CreateFormattedText(Snapshot.State switch
    {
        NodeExecutionVisualState.Success => $"成功  {Snapshot.Elapsed}",
        NodeExecutionVisualState.Running => "运行中",
        NodeExecutionVisualState.Failed => "失败",
        _ => "待运行",
    }, 11, stateBrush, 100);

    internal FormattedText PortText => portText ??= CreateFormattedText(Snapshot.Ports, 11, Muted, 88);

    /// <summary>操作是否已经释放。</summary>
    public bool IsDisposed => disposed;

    /// <inheritdoc />
    public Rect Bounds => Snapshot.Bounds;

    /// <inheritdoc />
    public bool HitTest(Point p)
    {
        return !disposed && Bounds.Contains(p);
    }

    /// <inheritdoc />
    public void Render(ImmediateDrawingContext context)
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        var pen = Snapshot.IsSelected && Snapshot.State != NodeExecutionVisualState.Failed ? Selected : borderPen;
        context.DrawRectangle(Fill, pen, Bounds, 12, 12, EmptyBoxShadows);
        context.DrawLine(Divider, new Point(Bounds.X + 1, Bounds.Y + 61), new Point(Bounds.Right - 1, Bounds.Y + 61));
        foreach (var point in Snapshot.PortPoints)
        {
            context.DrawEllipse(PortFill, PortPen, point, 6, 6);
        }
    }

    internal void DrawContent(DrawingContext context)
    {
        NodeGlyph.Draw(context, Snapshot.Body, new Point(15, 14), 33);
        context.DrawText(TitleText, new Point(58, 10));
        context.DrawText(BodyText, new Point(58, 33));
        context.DrawEllipse(stateBrush, null, new Point(18, 78), 3, 3);
        context.DrawText(StatusText, new Point(27, 70));
        context.DrawText(PortText, new Point(205 - PortText.Width, 70));
    }

    /// <inheritdoc />
    public bool Equals(ICustomDrawOperation? other)
    {
        return other is NodeDrawOperation operation
            && Snapshot.Id == operation.Snapshot.Id
            && Snapshot.Bounds == operation.Snapshot.Bounds
            && string.Equals(Snapshot.Title, operation.Snapshot.Title, StringComparison.Ordinal)
            && string.Equals(Snapshot.Body, operation.Snapshot.Body, StringComparison.Ordinal)
            && Snapshot.BorderColor == operation.Snapshot.BorderColor
            && Snapshot.Summary == operation.Snapshot.Summary
            && Snapshot.State == operation.Snapshot.State
            && Snapshot.Elapsed == operation.Snapshot.Elapsed
            && Snapshot.Ports == operation.Snapshot.Ports
            && Snapshot.IsSelected == operation.Snapshot.IsSelected
            && Snapshot.PortPoints.SequenceEqual(operation.Snapshot.PortPoints);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return Equals(obj as ICustomDrawOperation);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Snapshot.Id);
        hash.Add(Snapshot.Bounds);
        hash.Add(Snapshot.Title, StringComparer.Ordinal);
        hash.Add(Snapshot.Body, StringComparer.Ordinal);
        hash.Add(Snapshot.BorderColor);
        hash.Add(Snapshot.Summary);
        hash.Add(Snapshot.State);
        hash.Add(Snapshot.Elapsed);
        hash.Add(Snapshot.Ports);
        hash.Add(Snapshot.IsSelected);
        foreach (var point in Snapshot.PortPoints)
        {
            hash.Add(point);
        }

        return hash.ToHashCode();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        disposed = true;
    }

    private static ImmutablePen CreatePen(Color color, double thickness)
    {
        return CanvasPenCache.Get(color, thickness);
    }

    private static FormattedText CreateFormattedText(
        string text, double fontSize, IBrush brush, double width, FontWeight weight = FontWeight.Normal)
    {
        return new FormattedText(
            text,
            System.Globalization.CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface(TextFont, FontStyle.Normal, weight),
            fontSize,
            brush)
        {
            MaxTextWidth = width,
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis,
        };
    }
}
