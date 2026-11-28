using System.Collections;
using System.Text.Json;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using FlowForge.App.Canvas;
using FlowForge.App.ViewModels;

namespace FlowForge.App.Converters;

/// <summary>
/// 提供界面层只读视觉呈现所需的纯值转换器。
/// </summary>
public static class UiVisualConverters
{
    private static readonly IImmutableBrush IdleStateBrush = new ImmutableSolidColorBrush(Color.Parse("#64748B"));
    private static readonly IImmutableBrush RunningStateBrush = new ImmutableSolidColorBrush(Color.Parse("#D97706"));
    private static readonly IImmutableBrush SuccessStateBrush = new ImmutableSolidColorBrush(Color.Parse("#16A34A"));
    private static readonly IImmutableBrush FailedStateBrush = new ImmutableSolidColorBrush(Color.Parse("#DC2626"));

    private static readonly IImmutableBrush IdleStateSoftBrush = new ImmutableSolidColorBrush(Color.Parse("#1A64748B"));
    private static readonly IImmutableBrush RunningStateSoftBrush = new ImmutableSolidColorBrush(Color.Parse("#22F59E0B"));
    private static readonly IImmutableBrush SuccessStateSoftBrush = new ImmutableSolidColorBrush(Color.Parse("#1F16A34A"));
    private static readonly IImmutableBrush FailedStateSoftBrush = new ImmutableSolidColorBrush(Color.Parse("#22DC2626"));

    /// <summary>将节点 TypeId 映射为中文分类短标签。</summary>
    public static IValueConverter CategoryLabel { get; } =
        new FuncValueConverter<string?, string>(typeId => NodeCategoryVisuals.Get(typeId).Label);

    /// <summary>将节点 TypeId 映射为分类强调色画刷。</summary>
    public static IValueConverter CategoryAccentBrush { get; } =
        new FuncValueConverter<string?, IBrush>(typeId => NodeCategoryVisuals.Get(typeId).LightAccentBrush);

    /// <summary>将节点 TypeId 映射为跨主题柔和徽章底色画刷。</summary>
    public static IValueConverter CategorySoftBrush { get; } =
        new FuncValueConverter<string?, IBrush>(typeId => NodeCategoryVisuals.Get(typeId).SoftTintBrush);

    /// <summary>将节点 TypeId 映射为矢量图标几何。</summary>
    public static IValueConverter CategoryIconGeometry { get; } =
        new FuncValueConverter<string?, Geometry>(typeId => NodeCategoryVisuals.Get(typeId).IconGeometry);

    /// <summary>将节点模板映射为输入/输出端口摘要文本。</summary>
    public static IValueConverter TemplatePortSummary { get; } =
        new FuncValueConverter<NodeTemplateViewModel?, string>(template =>
            template is null
                ? string.Empty
                : $"{template.Inputs.Count} 入 · {template.Outputs.Count} 出");

    /// <summary>将节点执行状态映射为中文标签。</summary>
    public static IValueConverter ExecutionStateLabel { get; } =
        new FuncValueConverter<NodeExecutionVisualState, string>(state => state switch
        {
            NodeExecutionVisualState.Running => "运行中",
            NodeExecutionVisualState.Success => "执行成功",
            NodeExecutionVisualState.Failed => "执行失败",
            _ => "就绪",
        });

    /// <summary>将节点执行状态映射为语义强调画刷。</summary>
    public static IValueConverter ExecutionStateBrush { get; } =
        new FuncValueConverter<NodeExecutionVisualState, IBrush>(state => state switch
        {
            NodeExecutionVisualState.Running => RunningStateBrush,
            NodeExecutionVisualState.Success => SuccessStateBrush,
            NodeExecutionVisualState.Failed => FailedStateBrush,
            _ => IdleStateBrush,
        });

    /// <summary>将节点执行状态映射为语义徽章柔和底色画刷。</summary>
    public static IValueConverter ExecutionStateSoftBrush { get; } =
        new FuncValueConverter<NodeExecutionVisualState, IBrush>(state => state switch
        {
            NodeExecutionVisualState.Running => RunningStateSoftBrush,
            NodeExecutionVisualState.Success => SuccessStateSoftBrush,
            NodeExecutionVisualState.Failed => FailedStateSoftBrush,
            _ => IdleStateSoftBrush,
        });

    /// <summary>将当前工作流文件路径映射为文件名或默认标题。</summary>
    public static IValueConverter FileNameOrUntitled { get; } =
        new FuncValueConverter<string?, string>(path =>
            string.IsNullOrWhiteSpace(path)
                ? "未命名工作流"
                : Path.GetFileName(path));

    /// <summary>将端口数据类型映射为简短易读的类型标签。</summary>
    public static IValueConverter PortTypeLabel { get; } =
        new FuncValueConverter<Type?, string>(FormatPortType);

    /// <summary>将布尔状态映射为状态栏指示圆点颜色。</summary>
    public static IValueConverter RunningStatusDotBrush { get; } =
        new FuncValueConverter<bool, IBrush>(isRunning => isRunning ? RunningStateBrush : SuccessStateBrush);

    /// <summary>判断集合计数是否为零。</summary>
    public static IValueConverter IsZero { get; } =
        new FuncValueConverter<int, bool>(count => count == 0);

    /// <summary>判断集合计数是否大于零。</summary>
    public static IValueConverter IsPositive { get; } =
        new FuncValueConverter<int, bool>(count => count > 0);

    /// <summary>判断字符串是否非空且非纯空白。</summary>
    public static IValueConverter HasText { get; } =
        new FuncValueConverter<string?, bool>(text => !string.IsNullOrWhiteSpace(text));

    /// <summary>
    /// 将 CLR 端口类型格式化为紧凑可读的界面标签。
    /// </summary>
    /// <param name="dataType">端口数据类型。</param>
    /// <returns>简洁类型名。</returns>
    public static string FormatPortType(Type? dataType)
    {
        if (dataType is null)
        {
            return "any";
        }

        if (dataType == typeof(string))
        {
            return "string";
        }

        if (dataType == typeof(string[]))
        {
            return "string[]";
        }

        if (dataType == typeof(object))
        {
            return "any";
        }

        if (dataType == typeof(JsonElement))
        {
            return "json";
        }

        if (dataType == typeof(IEnumerable<Dictionary<string, string>>))
        {
            return "rows";
        }

        if (dataType == typeof(IEnumerable))
        {
            return "list";
        }

        return dataType.Name;
    }
}
