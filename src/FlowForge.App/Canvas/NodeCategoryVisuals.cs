using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace FlowForge.App.Canvas;

/// <summary>
/// 节点视觉分类，用于统一节点库、画布卡片与属性面板的配色与图标语义。
/// </summary>
public enum NodeVisualCategory
{
    /// <summary>数据源节点（如 CSV、文本读取）。</summary>
    DataSource,

    /// <summary>数据转换与流程控制节点（如 JSON 解析、文本拼接、正则、遍历）。</summary>
    Transform,

    /// <summary>大语言模型节点（如 OpenAI、DeepSeek）。</summary>
    Llm,

    /// <summary>输出汇聚节点（如写文件、控制台输出）。</summary>
    Sink,

    /// <summary>插件或自定义扩展节点。</summary>
    Plugin,
}

/// <summary>
/// 节点分类对应的不可变配色、标签与矢量图标元数据。
/// </summary>
/// <param name="Category">视觉分类。</param>
/// <param name="Label">中文分类短标签。</param>
/// <param name="LightAccentColor">浅色主题主色。</param>
/// <param name="DarkAccentColor">深色主题主色。</param>
/// <param name="LightHeaderTint">浅色主题节点标题栏底色。</param>
/// <param name="DarkHeaderTint">深色主题节点标题栏底色。</param>
/// <param name="SoftTintColor">跨主题自适应半透明徽章底色。</param>
/// <param name="IconData">24×24 矢量图标路径。</param>
public sealed record NodeCategoryVisualDescriptor(
    NodeVisualCategory Category,
    string Label,
    Color LightAccentColor,
    Color DarkAccentColor,
    Color LightHeaderTint,
    Color DarkHeaderTint,
    Color SoftTintColor,
    string IconData)
{
    private Geometry? cachedIcon;

    /// <summary>浅色主题主色不可变画刷。</summary>
    public IImmutableBrush LightAccentBrush { get; } = new ImmutableSolidColorBrush(LightAccentColor);

    /// <summary>深色主题主色不可变画刷。</summary>
    public IImmutableBrush DarkAccentBrush { get; } = new ImmutableSolidColorBrush(DarkAccentColor);

    /// <summary>浅色主题标题栏不可变画刷。</summary>
    public IImmutableBrush LightHeaderTintBrush { get; } = new ImmutableSolidColorBrush(LightHeaderTint);

    /// <summary>深色主题标题栏不可变画刷。</summary>
    public IImmutableBrush DarkHeaderTintBrush { get; } = new ImmutableSolidColorBrush(DarkHeaderTint);

    /// <summary>跨主题半透明徽章底色不可变画刷。</summary>
    public IImmutableBrush SoftTintBrush { get; } = new ImmutableSolidColorBrush(SoftTintColor);

    /// <summary>缓存的矢量图标几何。</summary>
    public Geometry IconGeometry => cachedIcon ??= StreamGeometry.Parse(IconData);

    /// <summary>按当前主题返回主色画刷。</summary>
    /// <param name="isDarkTheme">是否为深色主题。</param>
    /// <returns>不可变主色画刷。</returns>
    public IImmutableBrush GetAccentBrush(bool isDarkTheme) => isDarkTheme ? DarkAccentBrush : LightAccentBrush;

    /// <summary>按当前主题返回主色值。</summary>
    /// <param name="isDarkTheme">是否为深色主题。</param>
    /// <returns>主色值。</returns>
    public Color GetAccentColor(bool isDarkTheme) => isDarkTheme ? DarkAccentColor : LightAccentColor;

    /// <summary>按当前主题返回节点标题栏底色画刷。</summary>
    /// <param name="isDarkTheme">是否为深色主题。</param>
    /// <returns>不可变标题栏画刷。</returns>
    public IImmutableBrush GetHeaderTintBrush(bool isDarkTheme) => isDarkTheme ? DarkHeaderTintBrush : LightHeaderTintBrush;
}

/// <summary>
/// 根据节点 <c>TypeId</c> 解析统一视觉分类与配色体系。
/// </summary>
public static class NodeCategoryVisuals
{
    private static readonly NodeCategoryVisualDescriptor DataSourceDescriptor = new(
        NodeVisualCategory.DataSource,
        "数据源",
        Color.Parse("#059669"),
        Color.Parse("#34D399"),
        Color.Parse("#F0FDF8"),
        Color.Parse("#0F2922"),
        Color.Parse("#1F10B981"),
        "M12,3C7.58,3 4,4.79 4,7C4,9.21 7.58,11 12,11C16.42,11 20,9.21 20,7C20,4.79 16.42,3 12,3M4,9V12C4,14.21 7.58,16 12,16C16.42,16 20,14.21 20,12V9C20,11.21 16.42,13 12,13C7.58,13 4,11.21 4,9M4,14V17C4,19.21 7.58,21 12,21C16.42,21 20,19.21 20,17V14C20,16.21 16.42,18 12,18C7.58,18 4,16.21 4,14Z");

    private static readonly NodeCategoryVisualDescriptor TransformDescriptor = new(
        NodeVisualCategory.Transform,
        "转换",
        Color.Parse("#2563EB"),
        Color.Parse("#60A5FA"),
        Color.Parse("#F2F7FF"),
        Color.Parse("#12223D"),
        Color.Parse("#1F3B82F6"),
        "M3,17V19H9V17H3M3,5V7H13V5H3M13,21V19H21V17H13V15H11V21H13M7,9V11H3V13H7V15H9V9H7M21,13V11H11V13H21M15,9H17V7H21V5H17V3H15V9Z");

    private static readonly NodeCategoryVisualDescriptor LlmDescriptor = new(
        NodeVisualCategory.Llm,
        "LLM",
        Color.Parse("#7C3AED"),
        Color.Parse("#A78BFA"),
        Color.Parse("#F7F3FF"),
        Color.Parse("#22173D"),
        Color.Parse("#248B5CF6"),
        "M19,9L20.25,6.25L23,5L20.25,3.75L19,1L17.75,3.75L15,5L17.75,6.25L19,9M11.5,9.5L9,4L6.5,9.5L1,12L6.5,14.5L9,20L11.5,14.5L17,12L11.5,9.5M19,15L17.75,17.75L15,19L17.75,20.25L19,23L20.25,20.25L23,19L20.25,17.75L19,15Z");

    private static readonly NodeCategoryVisualDescriptor SinkDescriptor = new(
        NodeVisualCategory.Sink,
        "输出",
        Color.Parse("#D97706"),
        Color.Parse("#FBBF24"),
        Color.Parse("#FFFBF0"),
        Color.Parse("#2E210C"),
        Color.Parse("#24F59E0B"),
        "M14,12L10,8V11H2V13H10V16M20,18V6C20,4.89 19.1,4 18,4H6A2,2 0 0,0 4,6V9H6V6H18V18H6V15H4V18A2,2 0 0,0 6,20H18A2,2 0 0,0 20,18Z");

    private static readonly NodeCategoryVisualDescriptor PluginDescriptor = new(
        NodeVisualCategory.Plugin,
        "扩展",
        Color.Parse("#0891B2"),
        Color.Parse("#22D3EE"),
        Color.Parse("#F0FCFF"),
        Color.Parse("#0E2936"),
        Color.Parse("#1F06B6D4"),
        "M20.5,11H19V7C19,5.89 18.1,5 17,5H13V3.5A2.5,2.5 0 0,0 10.5,1A2.5,2.5 0 0,0 8,3.5V5H4A2,2 0 0,0 2,7V10.8H3.5C5,10.8 6.2,12 6.2,13.5C6.2,15 5,16.2 3.5,16.2H2V20A2,2 0 0,0 4,22H7.8V20.5C7.8,19 9,17.8 10.5,17.8C12,17.8 13.2,19 13.2,20.5V22H17A2,2 0 0,0 19,20V16H20.5A2.5,2.5 0 0,0 23,13.5A2.5,2.5 0 0,0 20.5,11Z");

    /// <summary>
    /// 根据节点类型标识解析视觉分类。
    /// </summary>
    /// <param name="typeId">节点类型标识。</param>
    /// <returns>匹配的视觉分类。</returns>
    public static NodeVisualCategory ResolveCategory(string? typeId)
    {
        if (string.IsNullOrWhiteSpace(typeId))
        {
            return NodeVisualCategory.Plugin;
        }

        if (typeId.StartsWith("core.datasource.", StringComparison.OrdinalIgnoreCase))
        {
            return NodeVisualCategory.DataSource;
        }

        if (typeId.StartsWith("core.transform.", StringComparison.OrdinalIgnoreCase))
        {
            return NodeVisualCategory.Transform;
        }

        if (typeId.StartsWith("core.llm.", StringComparison.OrdinalIgnoreCase))
        {
            return NodeVisualCategory.Llm;
        }

        if (typeId.StartsWith("core.sink.", StringComparison.OrdinalIgnoreCase))
        {
            return NodeVisualCategory.Sink;
        }

        return NodeVisualCategory.Plugin;
    }

    /// <summary>
    /// 根据节点类型标识获取视觉元数据。
    /// </summary>
    /// <param name="typeId">节点类型标识。</param>
    /// <returns>不可变分类视觉描述符。</returns>
    public static NodeCategoryVisualDescriptor Get(string? typeId)
    {
        return Get(ResolveCategory(typeId));
    }

    /// <summary>
    /// 根据视觉分类枚举获取视觉元数据。
    /// </summary>
    /// <param name="category">视觉分类。</param>
    /// <returns>不可变分类视觉描述符。</returns>
    public static NodeCategoryVisualDescriptor Get(NodeVisualCategory category)
    {
        return category switch
        {
            NodeVisualCategory.DataSource => DataSourceDescriptor,
            NodeVisualCategory.Transform => TransformDescriptor,
            NodeVisualCategory.Llm => LlmDescriptor,
            NodeVisualCategory.Sink => SinkDescriptor,
            _ => PluginDescriptor,
        };
    }
}
