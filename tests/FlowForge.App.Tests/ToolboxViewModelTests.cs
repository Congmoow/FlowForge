using FlowForge.App.ViewModels;
using FluentAssertions;

namespace FlowForge.App.Tests;

public sealed class ToolboxViewModelTests
{
    [Fact]
    public void SearchText_FilterAndClear_UpdatesGroupsSelectionAndEmptyState()
    {
        var toolbox = new ToolboxViewModel();
        var all = toolbox.Templates.Count;

        toolbox.SearchText = "  JsOn  ";
        toolbox.Templates.Should().ContainSingle(item => item.StartsGroup && item.Title == "JSON 解析");
        toolbox.SelectedTemplate.Should().BeSameAs(toolbox.Templates[0]);
        toolbox.SearchText = "数据处理";
        toolbox.Templates.Should().HaveCount(4);
        toolbox.Templates.Count(item => item.StartsGroup).Should().Be(1);
        toolbox.SearchText = "no.such.type";
        toolbox.NoMatches.Should().BeTrue();
        toolbox.SelectedTemplate.Should().BeNull();
        toolbox.SearchText = null;
        toolbox.NoMatches.Should().BeFalse();
        toolbox.Templates.Should().HaveCount(all);
        toolbox.SearchText = "core.llm";
        toolbox.Refresh();
        toolbox.Templates.Should().HaveCount(2);
        toolbox.SelectedTemplate.Should().BeSameAs(toolbox.Templates.First());
    }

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
        csv.Outputs[0].DataType.Should().Be<IEnumerable<Dictionary<string, string>>>();
    }

    [Fact]
    public void Constructor_DefaultState_SelectsFirstTemplate()
    {
        var viewModel = new ToolboxViewModel();

        viewModel.SelectedTemplate.Should().BeSameAs(viewModel.Templates[0]);
    }
}
