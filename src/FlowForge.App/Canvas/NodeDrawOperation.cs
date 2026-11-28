using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Rendering.SceneGraph;
using FlowForge.App.ViewModels;

namespace FlowForge.App.Canvas;

/// <summary>
/// 节点 retained 绘制操作，持有不可变快照和缓存资源。
/// </summary>
public sealed class NodeDrawOperation : ICustomDrawOperation
{
    private const double CornerRadius = 10;
    private const double HeaderHeight = 34;
    private const double PortHaloRadius = 6.5;
    private const double PortRingRadius = 4.6;
    private const double PortCoreRadius = 1.8;

    private static readonly Typeface TitleTypeface = new(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);
    private static readonly Typeface BodyTypeface = new(FontFamily.Default, FontStyle.Normal, FontWeight.Normal);
    private static readonly IImmutableBrush RunningHaloBrush = new ImmutableSolidColorBrush(Color.Parse("#38D97706"));
    private static readonly IImmutableBrush SuccessHaloBrush = new ImmutableSolidColorBrush(Color.Parse("#3016A34A"));
    private static readonly IImmutableBrush FailedHaloBrush = new ImmutableSolidColorBrush(Color.Parse("#38DC2626"));
    private static readonly IImmutableBrush RunningDotBrush = new ImmutableSolidColorBrush(Color.Parse("#D97706"));
    private static readonly IImmutableBrush SuccessDotBrush = new ImmutableSolidColorBrush(Color.Parse("#16A34A"));
    private static readonly IImmutableBrush FailedDotBrush = new ImmutableSolidColorBrush(Color.Parse("#DC2626"));
    private static readonly IImmutableBrush IdleLightDotBrush = new ImmutableSolidColorBrush(Color.Parse("#CBD5E1"));
    private static readonly IImmutableBrush IdleDarkDotBrush = new ImmutableSolidColorBrush(Color.Parse("#475569"));
    private static readonly IImmutableBrush BadgeLightBgBrush = new ImmutableSolidColorBrush(Color.Parse("#F1F5F9"));
    private static readonly IImmutableBrush BadgeDarkBgBrush = new ImmutableSolidColorBrush(Color.Parse("#1E293B"));

    private readonly CanvasVisualTheme theme;
    private readonly NodeCategoryVisualDescriptor category;
    private readonly ImmutablePen borderPen;
    private readonly ImmutablePen selectedBorderPen;
    private FormattedText? titleText;
    private FormattedText? bodyText;
    private bool disposed;

    /// <summary>初始化节点绘制操作。</summary>
    /// <param name="snapshot">不可变绘制快照。</param>
    public NodeDrawOperation(NodeDrawSnapshot snapshot)
    {
        Snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
        theme = CanvasVisualTheme.ForTheme(snapshot.IsDarkTheme);
        category = NodeCategoryVisuals.Get(snapshot.Body);

        var idleBorderColor = snapshot.ExecutionState == NodeExecutionVisualState.Idle
            ? theme.NodeIdleBorderColor
            : snapshot.BorderColor;
        borderPen = CreatePen(idleBorderColor, snapshot.ExecutionState == NodeExecutionVisualState.Idle ? 1.25 : 1.75);
        selectedBorderPen = CreatePen(snapshot.BorderColor, 2.25);
    }

    /// <summary>不可变节点绘制快照。</summary>
    public NodeDrawSnapshot Snapshot { get; }

    /// <summary>缓存的节点标题文本。</summary>
    public FormattedText TitleText => titleText ??= CreateFormattedText(
        Snapshot.Title,
        13.5,
        TitleTypeface,
        theme.NodeTitleBrush,
        maxWidth: 168);

    /// <summary>缓存的节点正文文本。</summary>
    public FormattedText BodyText => bodyText ??= CreateFormattedText(
        Snapshot.Body,
        11.5,
        BodyTypeface,
        theme.NodeSubtitleBrush,
        maxWidth: 184);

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

        var shadow = Snapshot.IsSelected ? theme.SelectedShadow : theme.CardShadow;
        var cardPen = Snapshot.IsSelected ? selectedBorderPen : borderPen;

        // 1. 卡片主体与阴影
        context.DrawRectangle(
            theme.NodeFill,
            cardPen,
            Bounds,
            CornerRadius,
            CornerRadius,
            shadow);

        // 2. 内缩式分类着色标题栏（顶部圆角 + 底部平直，不遮盖外框圆角）
        var headerTint = category.GetHeaderTintBrush(theme.IsDark);
        var headerTopRect = new Rect(Bounds.X + 1, Bounds.Y + 1, Bounds.Width - 2, HeaderHeight - 1);
        var headerBottomRect = new Rect(Bounds.X + 1, Bounds.Y + HeaderHeight - 10, Bounds.Width - 2, 10);
        context.DrawRectangle(headerTint, null, headerTopRect, CornerRadius - 1, CornerRadius - 1);
        context.DrawRectangle(headerTint, null, headerBottomRect);

        // 3. 标题栏底部分割细线
        context.DrawLine(
            theme.NodeHeaderDividerPen,
            new Point(Bounds.X + 1, Bounds.Y + HeaderHeight),
            new Point(Bounds.Right - 1, Bounds.Y + HeaderHeight));

        // 4. 左侧分类强调色竖条
        var accentBar = new Rect(Bounds.X + 11, Bounds.Y + 9, 4, 16);
        context.DrawRectangle(category.GetAccentBrush(theme.IsDark), null, accentBar, 2, 2);

        // 5. 右上角执行状态指示圆点与光晕
        var statusCenter = new Point(Bounds.Right - 16, Bounds.Y + HeaderHeight / 2);
        DrawExecutionStatusDot(context, statusCenter);

        // 6. 底部精致细进度/状态装饰条
        var footerBar = new Rect(Bounds.X + 14, Bounds.Bottom - 16, Bounds.Width - 28, 4);
        context.DrawRectangle(theme.IsDark ? BadgeDarkBgBrush : BadgeLightBgBrush, null, footerBar, 2, 2);
        var progressWidth = Snapshot.ExecutionState switch
        {
            NodeExecutionVisualState.Running => (Bounds.Width - 28) * 0.58,
            NodeExecutionVisualState.Success => Bounds.Width - 28,
            NodeExecutionVisualState.Failed => Bounds.Width - 28,
            _ => 36,
        };
        var accentStrip = new Rect(Bounds.X + 14, Bounds.Bottom - 16, progressWidth, 4);
        var stripBrush = Snapshot.ExecutionState switch
        {
            NodeExecutionVisualState.Running => RunningDotBrush,
            NodeExecutionVisualState.Success => SuccessDotBrush,
            NodeExecutionVisualState.Failed => FailedDotBrush,
            _ => category.GetAccentBrush(theme.IsDark),
        };
        context.DrawRectangle(stripBrush, null, accentStrip, 2, 2);

        // 7. 精致双层端口插座（留白环 + 分类强调环 + 中心点）
        var portAccent = category.GetAccentBrush(theme.IsDark);
        foreach (var point in Snapshot.PortPoints)
        {
            context.DrawEllipse(theme.PortHaloBrush, null, point, PortHaloRadius, PortHaloRadius);
            context.DrawEllipse(portAccent, null, point, PortRingRadius, PortRingRadius);
            context.DrawEllipse(theme.PortCoreBrush, null, point, PortCoreRadius, PortCoreRadius);
        }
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
            && Snapshot.IsSelected == operation.Snapshot.IsSelected
            && Snapshot.IsDarkTheme == operation.Snapshot.IsDarkTheme
            && Snapshot.ExecutionState == operation.Snapshot.ExecutionState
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
        hash.Add(Snapshot.IsSelected);
        hash.Add(Snapshot.IsDarkTheme);
        hash.Add(Snapshot.ExecutionState);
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

    private void DrawExecutionStatusDot(ImmediateDrawingContext context, Point center)
    {
        switch (Snapshot.ExecutionState)
        {
            case NodeExecutionVisualState.Running:
                context.DrawEllipse(RunningHaloBrush, null, center, 6.5, 6.5);
                context.DrawEllipse(RunningDotBrush, null, center, 3.5, 3.5);
                break;
            case NodeExecutionVisualState.Success:
                context.DrawEllipse(SuccessHaloBrush, null, center, 6, 6);
                context.DrawEllipse(SuccessDotBrush, null, center, 3.5, 3.5);
                break;
            case NodeExecutionVisualState.Failed:
                context.DrawEllipse(FailedHaloBrush, null, center, 6.5, 6.5);
                context.DrawEllipse(FailedDotBrush, null, center, 3.5, 3.5);
                break;
            default:
                context.DrawEllipse(theme.IsDark ? IdleDarkDotBrush : IdleLightDotBrush, null, center, 3.2, 3.2);
                break;
        }
    }

    private static ImmutablePen CreatePen(Color color, double thickness)
    {
        return CanvasPenCache.Get(color, thickness);
    }

    private static FormattedText CreateFormattedText(
        string text,
        double fontSize,
        Typeface typeface,
        IBrush brush,
        double maxWidth)
    {
        var formatted = new FormattedText(
            text,
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            typeface,
            fontSize,
            brush)
        {
            MaxTextWidth = maxWidth,
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis,
        };
        return formatted;
    }
}
