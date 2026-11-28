using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace FlowForge.App.Canvas;

/// <summary>
/// 自绘画布、节点与连线使用的不可变主题配色板。
/// </summary>
public sealed class CanvasVisualTheme
{
    private CanvasVisualTheme(
        bool isDark,
        Color canvasBackground,
        Color gridMinorColor,
        Color gridMajorColor,
        Color nodeFillColor,
        Color nodeIdleBorderColor,
        Color nodeHeaderDividerColor,
        Color nodeTitleColor,
        Color nodeSubtitleColor,
        Color portHaloColor,
        Color portCoreColor,
        Color edgeColor,
        Color edgeHaloColor,
        Color draftEdgeColor,
        Color compatibleColor,
        Color incompatibleColor,
        Color selectionGlowColor,
        BoxShadows cardShadow,
        BoxShadows selectedShadow)
    {
        IsDark = isDark;
        CanvasBackground = new ImmutableSolidColorBrush(canvasBackground);
        GridMinorColor = gridMinorColor;
        GridMajorColor = gridMajorColor;
        NodeFill = new ImmutableSolidColorBrush(nodeFillColor);
        NodeIdleBorderColor = nodeIdleBorderColor;
        NodeHeaderDividerPen = CanvasPenCache.Get(nodeHeaderDividerColor, 1);
        NodeTitleBrush = new ImmutableSolidColorBrush(nodeTitleColor);
        NodeSubtitleBrush = new ImmutableSolidColorBrush(nodeSubtitleColor);
        PortHaloBrush = new ImmutableSolidColorBrush(portHaloColor);
        PortCoreBrush = new ImmutableSolidColorBrush(portCoreColor);
        EdgeColor = edgeColor;
        EdgeHaloColor = edgeHaloColor;
        DraftEdgeColor = draftEdgeColor;
        CompatibleColor = compatibleColor;
        IncompatibleColor = incompatibleColor;
        SelectionGlowColor = selectionGlowColor;
        CardShadow = cardShadow;
        SelectedShadow = selectedShadow;
    }

    /// <summary>浅色工作台画布主题。</summary>
    public static CanvasVisualTheme Light { get; } = new(
        isDark: false,
        canvasBackground: Color.Parse("#F5F7FB"),
        gridMinorColor: Color.Parse("#DCE3EE"),
        gridMajorColor: Color.Parse("#BCC7DA"),
        nodeFillColor: Color.Parse("#FFFFFF"),
        nodeIdleBorderColor: Color.Parse("#D5DCE8"),
        nodeHeaderDividerColor: Color.Parse("#E9EEF5"),
        nodeTitleColor: Color.Parse("#0F172A"),
        nodeSubtitleColor: Color.Parse("#64748B"),
        portHaloColor: Color.Parse("#FFFFFF"),
        portCoreColor: Color.Parse("#FFFFFF"),
        edgeColor: Color.Parse("#64748B"),
        edgeHaloColor: Color.Parse("#2464748B"),
        draftEdgeColor: Color.Parse("#2563EB"),
        compatibleColor: Color.Parse("#16A34A"),
        incompatibleColor: Color.Parse("#DC2626"),
        selectionGlowColor: Color.Parse("#332563EB"),
        cardShadow: new BoxShadows(new BoxShadow
        {
            OffsetX = 0,
            OffsetY = 2,
            Blur = 8,
            Spread = 0,
            Color = Color.Parse("#160F172A"),
        }),
        selectedShadow: new BoxShadows(
            new BoxShadow
            {
                OffsetX = 0,
                OffsetY = 0,
                Blur = 0,
                Spread = 3,
                Color = Color.Parse("#2E2563EB"),
            },
            [
                new BoxShadow
                {
                    OffsetX = 0,
                    OffsetY = 6,
                    Blur = 16,
                    Spread = 0,
                    Color = Color.Parse("#1F2563EB"),
                },
            ]));

    /// <summary>深色工作室画布主题。</summary>
    public static CanvasVisualTheme Dark { get; } = new(
        isDark: true,
        canvasBackground: Color.Parse("#0D1321"),
        gridMinorColor: Color.Parse("#26344B"),
        gridMajorColor: Color.Parse("#3E5272"),
        nodeFillColor: Color.Parse("#162032"),
        nodeIdleBorderColor: Color.Parse("#2D3B52"),
        nodeHeaderDividerColor: Color.Parse("#243248"),
        nodeTitleColor: Color.Parse("#F1F5F9"),
        nodeSubtitleColor: Color.Parse("#94A3B8"),
        portHaloColor: Color.Parse("#162032"),
        portCoreColor: Color.Parse("#0D1321"),
        edgeColor: Color.Parse("#7C90AD"),
        edgeHaloColor: Color.Parse("#2E60A5FA"),
        draftEdgeColor: Color.Parse("#60A5FA"),
        compatibleColor: Color.Parse("#4ADE80"),
        incompatibleColor: Color.Parse("#F87171"),
        selectionGlowColor: Color.Parse("#4560A5FA"),
        cardShadow: new BoxShadows(new BoxShadow
        {
            OffsetX = 0,
            OffsetY = 4,
            Blur = 12,
            Spread = 0,
            Color = Color.Parse("#59000000"),
        }),
        selectedShadow: new BoxShadows(
            new BoxShadow
            {
                OffsetX = 0,
                OffsetY = 0,
                Blur = 0,
                Spread = 3,
                Color = Color.Parse("#4060A5FA"),
            },
            [
                new BoxShadow
                {
                    OffsetX = 0,
                    OffsetY = 8,
                    Blur = 20,
                    Spread = 0,
                    Color = Color.Parse("#66000000"),
                },
            ]));

    /// <summary>根据主题模式获取对应的画布配色板。</summary>
    /// <param name="isDarkTheme">是否为深色主题。</param>
    /// <returns>不可变画布主题实例。</returns>
    public static CanvasVisualTheme ForTheme(bool isDarkTheme) => isDarkTheme ? Dark : Light;

    /// <summary>是否为深色主题。</summary>
    public bool IsDark { get; }

    /// <summary>画布背景画刷。</summary>
    public IImmutableBrush CanvasBackground { get; }

    /// <summary>次网格颜色。</summary>
    public Color GridMinorColor { get; }

    /// <summary>主网格强调颜色。</summary>
    public Color GridMajorColor { get; }

    /// <summary>节点主体底色。</summary>
    public IImmutableBrush NodeFill { get; }

    /// <summary>空闲未选中节点的默认边框色。</summary>
    public Color NodeIdleBorderColor { get; }

    /// <summary>节点标题栏底部分割线描边。</summary>
    public ImmutablePen NodeHeaderDividerPen { get; }

    /// <summary>节点主标题画刷。</summary>
    public IImmutableBrush NodeTitleBrush { get; }

    /// <summary>节点副标题画刷。</summary>
    public IImmutableBrush NodeSubtitleBrush { get; }

    /// <summary>端口外圈留白环画刷。</summary>
    public IImmutableBrush PortHaloBrush { get; }

    /// <summary>端口中心高光点画刷。</summary>
    public IImmutableBrush PortCoreBrush { get; }

    /// <summary>默认连线颜色。</summary>
    public Color EdgeColor { get; }

    /// <summary>连线柔和外光晕颜色。</summary>
    public Color EdgeHaloColor { get; }

    /// <summary>拖拽草稿连线颜色。</summary>
    public Color DraftEdgeColor { get; }

    /// <summary>兼容连接提示颜色。</summary>
    public Color CompatibleColor { get; }

    /// <summary>不兼容连接提示颜色。</summary>
    public Color IncompatibleColor { get; }

    /// <summary>节点选中高亮光晕颜色。</summary>
    public Color SelectionGlowColor { get; }

    /// <summary>默认节点投影。</summary>
    public BoxShadows CardShadow { get; }

    /// <summary>选中节点投影与光晕。</summary>
    public BoxShadows SelectedShadow { get; }
}
