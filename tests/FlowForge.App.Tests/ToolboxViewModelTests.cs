using FlowForge.App.ViewModels;
using FlowForge.Core.Abstractions;
using FlowForge.Core.Serialization;
using FluentAssertions;

namespace FlowForge.App.Tests;

public sealed class ToolboxViewModelTests
{
    [Fact]
    public void Constructor_DefaultTemplates_IncludesCoreNodeTemplates()
    {
        var viewModel = new ToolboxViewModel();

        viewModel.Templates.Should().Contain(template => template.TypeId == "core.datasource.csv");
        viewModel.Templates.Should().Contain(template => template.TypeId == "core.sink.console");
    }

    [Fact]
    public void Constructor_CsvTemplate_UsesCoreRowsPortType()
    {
        var viewModel = new ToolboxViewModel();

        var csv = viewModel.Templates.Single(template => template.TypeId == "core.datasource.csv");

        csv.Outputs.Should().ContainSingle();
        csv.Outputs[0].DataType.Should().Be(typeof(IEnumerable<Dictionary<string, string>>));
    }

    [Fact]
    public void Constructor_DefaultState_SelectsFirstTemplate()
    {
        var viewModel = new ToolboxViewModel();

        viewModel.SelectedTemplate.Should().BeSameAs(viewModel.Templates[0]);
        viewModel.SelectedCategory.Should().Be(ToolboxViewModel.AllCategory);
        viewModel.FilteredTemplates.Should().HaveCount(viewModel.Templates.Count);
        viewModel.Categories.Should().Contain([ToolboxViewModel.AllCategory, "数据源", "转换", "LLM", "输出"]);
    }

    [Fact]
    public void SelectedCategory_WhenChanged_FiltersTemplatesByCategory()
    {
        var viewModel = new ToolboxViewModel();

        viewModel.SelectedCategory = "LLM";

        viewModel.FilteredTemplates.Should().NotBeEmpty();
        viewModel.FilteredTemplates.Should().OnlyContain(template => template.TypeId.StartsWith("core.llm.", StringComparison.Ordinal));
    }

    [Fact]
    public void SearchQuery_MatchesTitleTypeIdAndCategory_CaseInsensitively()
    {
        var viewModel = new ToolboxViewModel();

        viewModel.SearchQuery = "openai";
        viewModel.FilteredTemplates.Should().ContainSingle(template => template.TypeId == "core.llm.openai");

        viewModel.SearchQuery = "CSV";
        viewModel.FilteredTemplates.Should().ContainSingle(template => template.TypeId == "core.datasource.csv");

        viewModel.SearchQuery = "输出";
        viewModel.FilteredTemplates.Should().Contain(template => template.TypeId == "core.sink.console");

        viewModel.SearchQuery = "   ";
        viewModel.FilteredTemplates.Should().HaveCount(viewModel.Templates.Count);
    }

    [Fact]
    public void Refresh_WhenSelectedCategoryNoLongerExists_ResetsToAllCategory()
    {
        var registry = NodeRegistry.CreateDefault();
        var viewModel = new ToolboxViewModel(registry);
        viewModel.SelectedCategory = "不存在的分类";

        viewModel.Refresh();

        viewModel.SelectedCategory.Should().Be(ToolboxViewModel.AllCategory);
        viewModel.FilteredTemplates.Should().HaveCount(viewModel.Templates.Count);
    }

    [Fact]
    public void Refresh_WithPluginNode_AddsPluginCategoryAndFiltersCorrectly()
    {
        var registry = NodeRegistry.CreateDefault();
        registry.Register("plugin.demo.echo", static (id, _) => new DummyPluginNode(id));
        var viewModel = new ToolboxViewModel(registry);

        viewModel.Categories.Should().Contain("扩展");
        viewModel.SelectedCategory = "扩展";

        viewModel.FilteredTemplates.Should().ContainSingle(template => template.TypeId == "plugin.demo.echo");
    }

    private sealed class DummyPluginNode(Guid id) : INode
    {
        public Guid Id { get; } = id;

        public string TypeId => "plugin.demo.echo";

        public IReadOnlyList<IPort> Inputs => [];

        public IReadOnlyList<IPort> Outputs => [];

        public INodeConfig Config { get; set; } = new DummyConfig();

        public ValueTask ExecuteAsync(IExecutionContext ctx, CancellationToken ct) => ValueTask.CompletedTask;
    }

    private sealed record DummyConfig : INodeConfig;
}
