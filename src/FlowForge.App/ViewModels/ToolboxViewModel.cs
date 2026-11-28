using System.Collections.ObjectModel;
using FlowForge.App.Canvas;
using FlowForge.Core.Abstractions;
using FlowForge.Core.Serialization;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;

namespace FlowForge.App.ViewModels;

/// <summary>
/// 左侧节点库 ViewModel。
/// </summary>
public sealed class ToolboxViewModel : ReactiveObject
{
    /// <summary>表示不按分类过滤的默认标签。</summary>
    public const string AllCategory = "全部";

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
        FilteredTemplates = [];
        Categories = [];
        SelectedCategory = AllCategory;
        SearchQuery = string.Empty;
        Refresh();

        this.WhenAnyValue(viewModel => viewModel.SearchQuery, viewModel => viewModel.SelectedCategory)
            .Subscribe(_ => ApplyFilter());
    }

    private NodeRegistry Registry { get; }

    /// <summary>
    /// 可创建的全部节点模板。
    /// </summary>
    public ObservableCollection<NodeTemplateViewModel> Templates { get; }

    /// <summary>
    /// 按当前搜索关键词和分类筛选后的节点模板。
    /// </summary>
    public ObservableCollection<NodeTemplateViewModel> FilteredTemplates { get; }

    /// <summary>
    /// 可供筛选的节点分类标签集合。
    /// </summary>
    public ObservableCollection<string> Categories { get; }

    /// <summary>
    /// 当前选中的节点模板。
    /// </summary>
    [Reactive]
    public NodeTemplateViewModel SelectedTemplate { get; set; } = null!;

    /// <summary>
    /// 节点库搜索关键词。
    /// </summary>
    [Reactive]
    public string SearchQuery { get; set; }

    /// <summary>
    /// 当前选中的节点分类标签。
    /// </summary>
    [Reactive]
    public string SelectedCategory { get; set; }

    /// <summary>
    /// 从共享节点目录刷新模板，保留仍然存在的当前选择。
    /// </summary>
    public void Refresh()
    {
        var selectedTypeId = SelectedTemplate?.TypeId;
        var templates = Registry.Definitions.Select(ToTemplate).ToArray();
        if (templates.Length == 0)
        {
            throw new InvalidOperationException("节点目录不能为空。");
        }

        Templates.Clear();
        foreach (var template in templates)
        {
            Templates.Add(template);
        }

        RebuildCategories(templates);
        SelectedTemplate = Templates.FirstOrDefault(template => template.TypeId == selectedTypeId)
            ?? Templates[0];
        ApplyFilter();
    }

    private void RebuildCategories(IReadOnlyList<NodeTemplateViewModel> templates)
    {
        var nextCategories = new List<string> { AllCategory };
        foreach (var template in templates)
        {
            var label = NodeCategoryVisuals.Get(template.TypeId).Label;
            if (!nextCategories.Contains(label, StringComparer.Ordinal))
            {
                nextCategories.Add(label);
            }
        }

        Categories.Clear();
        foreach (var category in nextCategories)
        {
            Categories.Add(category);
        }

        if (!Categories.Contains(SelectedCategory, StringComparer.Ordinal))
        {
            SelectedCategory = AllCategory;
        }
    }

    private void ApplyFilter()
    {
        var query = SearchQuery?.Trim() ?? string.Empty;
        var category = string.IsNullOrWhiteSpace(SelectedCategory) ? AllCategory : SelectedCategory;

        FilteredTemplates.Clear();
        foreach (var template in Templates)
        {
            var templateCategory = NodeCategoryVisuals.Get(template.TypeId).Label;
            if (!string.Equals(category, AllCategory, StringComparison.Ordinal)
                && !string.Equals(templateCategory, category, StringComparison.Ordinal))
            {
                continue;
            }

            if (query.Length > 0
                && !template.Title.Contains(query, StringComparison.OrdinalIgnoreCase)
                && !template.TypeId.Contains(query, StringComparison.OrdinalIgnoreCase)
                && !templateCategory.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            FilteredTemplates.Add(template);
        }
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
