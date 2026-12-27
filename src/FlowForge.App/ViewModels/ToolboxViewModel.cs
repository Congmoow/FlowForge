using System.Collections.ObjectModel;
using FlowForge.Core.Abstractions;
using FlowForge.Core.Serialization;
using ReactiveUI;
using ReactiveUI.SourceGenerators;

namespace FlowForge.App.ViewModels;

/// <summary>
/// 左侧节点库 ViewModel。
/// </summary>
public sealed partial class ToolboxViewModel : ReactiveObject
{
    private NodeTemplateViewModel[] catalog = [];

    /// <summary>
    /// 初始化节点库 ViewModel。
    /// </summary>
    public ToolboxViewModel()
        : this(NodeRegistry.CreateDefault())
    {
    }

    /// <summary>
    /// 使用节点目录初始化节点库 ViewModel。
    /// </summary>
    /// <param name="registry">提供节点定义的目录。</param>
    public ToolboxViewModel(NodeRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        Registry = registry;
        Templates = [];
        PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(SearchText))
            {
                Filter();
            }
        };
        Refresh();
    }

    private NodeRegistry Registry { get; }

    /// <summary>
    /// 可创建的节点模板。
    /// </summary>
    public ObservableCollection<NodeTemplateViewModel> Templates { get; }

    /// <summary>
    /// 当前选中的节点模板。
    /// </summary>
    [Reactive]
    public partial NodeTemplateViewModel? SelectedTemplate { get; set; }

    /// <summary>按名称、类别或稳定类型标识过滤节点。</summary>
    [Reactive]
    public partial string? SearchText { get; set; }

    /// <summary>当前搜索是否没有匹配项。</summary>
    [Reactive]
    public partial bool NoMatches { get; private set; }

    /// <summary>
    /// 从共享节点目录刷新模板，保留仍然存在的当前选择。
    /// </summary>
    public void Refresh()
    {
        catalog = Registry.Definitions.Select(ToTemplate).ToArray();
        if (catalog.Length == 0)
        {
            throw new InvalidOperationException("节点目录不能为空。");
        }

        Filter();
    }

    private void Filter()
    {
        var selectedTypeId = SelectedTemplate?.TypeId;
        var query = SearchText?.Trim() ?? string.Empty;
        var groups = catalog.Where(item =>
                item.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                item.TypeId.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                item.Category.Contains(query, StringComparison.OrdinalIgnoreCase))
            .GroupBy(item => item.Category);
        Templates.Clear();
        foreach (var group in groups)
        {
            var first = true;
            foreach (var template in group)
            {
                Templates.Add(template with { StartsGroup = first });
                first = false;
            }
        }

        NoMatches = Templates.Count == 0;
        SelectedTemplate = Templates.FirstOrDefault(template => template.TypeId == selectedTypeId)
            ?? Templates.FirstOrDefault();
    }

    private static NodeTemplateViewModel ToTemplate(NodeDefinition definition)
    {
        return new NodeTemplateViewModel(
            definition.TypeId,
            definition.Title,
            definition.Inputs.Select(port => new PortTemplateViewModel(
                port.Id,
                port.Name,
                PortDirection.Input,
                port.DataType)).ToArray(),
            definition.Outputs.Select(port => new PortTemplateViewModel(
                port.Id,
                port.Name,
                PortDirection.Output,
                port.DataType)).ToArray());
    }
}
