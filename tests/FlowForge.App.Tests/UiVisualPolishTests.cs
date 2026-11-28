using System.Collections;
using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using FlowForge.App.Canvas;
using FlowForge.App.Controls;
using FlowForge.App.Converters;
using FlowForge.App.ViewModels;
using FlowForge.Core.Nodes.DataSource;
using FlowForge.Core.Nodes.Llm;
using FlowForge.Core.Serialization;
using FluentAssertions;

namespace FlowForge.App.Tests;

[Collection("AvaloniaControl")]
public sealed class UiVisualPolishTests
{
    [Theory]
    [InlineData("core.datasource.csv", NodeVisualCategory.DataSource, "数据源")]
    [InlineData("core.transform.regex-extract", NodeVisualCategory.Transform, "转换")]
    [InlineData("core.llm.openai", NodeVisualCategory.Llm, "LLM")]
    [InlineData("core.sink.file-writer", NodeVisualCategory.Sink, "输出")]
    [InlineData("plugin.custom.node", NodeVisualCategory.Plugin, "扩展")]
    [InlineData("", NodeVisualCategory.Plugin, "扩展")]
    [InlineData(null, NodeVisualCategory.Plugin, "扩展")]
    public void NodeCategoryVisuals_ResolvesExpectedCategoryAndMetadata(
        string? typeId,
        NodeVisualCategory expectedCategory,
        string expectedLabel)
    {
        NodeCategoryVisuals.ResolveCategory(typeId).Should().Be(expectedCategory);

        var descriptor = NodeCategoryVisuals.Get(typeId);
        descriptor.Label.Should().Be(expectedLabel);
        descriptor.GetAccentColor(isDarkTheme: false).Should().NotBe(descriptor.GetAccentColor(isDarkTheme: true));
        descriptor.GetHeaderTintBrush(isDarkTheme: false).Should().NotBeSameAs(descriptor.GetHeaderTintBrush(isDarkTheme: true));
        descriptor.IconData.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void CanvasVisualTheme_LightAndDark_ExposeDistinctPalettes()
    {
        var light = CanvasVisualTheme.ForTheme(isDarkTheme: false);
        var dark = CanvasVisualTheme.ForTheme(isDarkTheme: true);

        light.IsDark.Should().BeFalse();
        dark.IsDark.Should().BeTrue();
        light.CanvasBackground.Should().NotBeSameAs(dark.CanvasBackground);
        light.EdgeColor.Should().NotBe(dark.EdgeColor);
    }

    [Fact]
    public void UiVisualConverters_FormatLabelsStatesAndPathsConsistently()
    {
        UiVisualConverters.CategoryLabel.Convert("core.llm.deepseek", typeof(string), null, CultureInfo.InvariantCulture)
            .Should().Be("LLM");
        UiVisualConverters.CategoryAccentBrush.Convert("core.datasource.csv", typeof(object), null, CultureInfo.InvariantCulture)
            .Should().NotBeNull();
        UiVisualConverters.CategorySoftBrush.Convert("core.transform.foreach", typeof(object), null, CultureInfo.InvariantCulture)
            .Should().NotBeNull();
        UiVisualConverters.CategoryIconGeometry.Should().NotBeNull();

        var template = new NodeTemplateViewModel(
            "core.llm.openai",
            "OpenAI 调用",
            [new PortTemplateViewModel("prompt", "提示词", PortDirection.Input, typeof(string))],
            [new PortTemplateViewModel("response", "回答", PortDirection.Output, typeof(string))]);
        UiVisualConverters.TemplatePortSummary.Convert(template, typeof(string), null, CultureInfo.InvariantCulture)
            .Should().Be("1 入 · 1 出");

        UiVisualConverters.ExecutionStateLabel.Convert(NodeExecutionVisualState.Idle, typeof(string), null, CultureInfo.InvariantCulture)
            .Should().Be("就绪");
        UiVisualConverters.ExecutionStateLabel.Convert(NodeExecutionVisualState.Running, typeof(string), null, CultureInfo.InvariantCulture)
            .Should().Be("运行中");
        UiVisualConverters.ExecutionStateLabel.Convert(NodeExecutionVisualState.Success, typeof(string), null, CultureInfo.InvariantCulture)
            .Should().Be("执行成功");
        UiVisualConverters.ExecutionStateLabel.Convert(NodeExecutionVisualState.Failed, typeof(string), null, CultureInfo.InvariantCulture)
            .Should().Be("执行失败");
        UiVisualConverters.ExecutionStateBrush.Convert(NodeExecutionVisualState.Success, typeof(object), null, CultureInfo.InvariantCulture)
            .Should().NotBeNull();
        UiVisualConverters.ExecutionStateSoftBrush.Convert(NodeExecutionVisualState.Failed, typeof(object), null, CultureInfo.InvariantCulture)
            .Should().NotBeNull();

        UiVisualConverters.FileNameOrUntitled.Convert(null, typeof(string), null, CultureInfo.InvariantCulture)
            .Should().Be("未命名工作流");
        UiVisualConverters.FileNameOrUntitled.Convert(@"C:\workflows\demo.ffw", typeof(string), null, CultureInfo.InvariantCulture)
            .Should().Be("demo.ffw");

        UiVisualConverters.FormatPortType(null).Should().Be("any");
        UiVisualConverters.FormatPortType(typeof(string)).Should().Be("string");
        UiVisualConverters.FormatPortType(typeof(string[])).Should().Be("string[]");
        UiVisualConverters.FormatPortType(typeof(object)).Should().Be("any");
        UiVisualConverters.FormatPortType(typeof(JsonElement)).Should().Be("json");
        UiVisualConverters.FormatPortType(typeof(IEnumerable<Dictionary<string, string>>)).Should().Be("rows");
        UiVisualConverters.FormatPortType(typeof(IEnumerable)).Should().Be("list");
        UiVisualConverters.FormatPortType(typeof(int)).Should().Be("Int32");

        UiVisualConverters.IsZero.Convert(0, typeof(bool), null, CultureInfo.InvariantCulture).Should().Be(true);
        UiVisualConverters.IsPositive.Convert(2, typeof(bool), null, CultureInfo.InvariantCulture).Should().Be(true);
        UiVisualConverters.HasText.Convert("错误", typeof(bool), null, CultureInfo.InvariantCulture).Should().Be(true);
        UiVisualConverters.HasText.Convert("   ", typeof(bool), null, CultureInfo.InvariantCulture).Should().Be(false);
        UiVisualConverters.RunningStatusDotBrush.Convert(true, typeof(object), null, CultureInfo.InvariantCulture).Should().NotBeNull();
    }

    [Fact]
    public void NodeCanvas_ZoomHelpers_AdjustAndResetViewportZoom()
    {
        using var canvas = new NodeCanvas();
        canvas.Measure(new Size(800, 600));
        canvas.Arrange(new Rect(0, 0, 800, 600));

        canvas.ZoomIn();
        canvas.Viewport.Transform.Zoom.Should().BeGreaterThan(1);

        canvas.ZoomOut();
        canvas.Viewport.Transform.Zoom.Should().BeApproximately(1, 0.001);

        canvas.ZoomOut();
        canvas.Viewport.Transform.Zoom.Should().BeLessThan(1);

        canvas.ResetView();
        canvas.Viewport.Transform.Zoom.Should().Be(1);
    }

    [Fact]
    public void RetainedCanvasScene_ThemeChange_UpdatesNodeAndEdgeSnapshots()
    {
        var registry = NodeRegistry.CreateDefault();
        var sourceDef = registry.GetDefinition("core.datasource.text");
        var targetDef = registry.GetDefinition("core.sink.console");
        var source = new NodeViewModel(sourceDef.Create(Guid.NewGuid()), sourceDef, new Point(10, 20));
        var target = new NodeViewModel(targetDef.Create(Guid.NewGuid()), targetDef, new Point(320, 20));
        var edge = new EdgeViewModel(
            Guid.NewGuid(),
            source.Outputs.Single(),
            target.Inputs.Single());

        using var scene = new RetainedCanvasScene();
        scene.Rebuild([source, target], [edge]);
        scene.NodeOperations.Should().OnlyContain(op => !op.Snapshot.IsDarkTheme);
        scene.EdgeOperations.Should().OnlyContain(op => !op.Snapshot.IsDarkTheme);

        scene.IsDarkTheme = true;
        scene.Rebuild([source, target], [edge]);

        scene.NodeOperations.Should().OnlyContain(op => op.Snapshot.IsDarkTheme);
        scene.EdgeOperations.Should().OnlyContain(op => op.Snapshot.IsDarkTheme);
    }

    [Fact]
    public void FilePickerEditor_UsesStretchGridAndSynchronizesUndoRedoValue()
    {
        var registry = NodeRegistry.CreateDefault();
        var node = registry.GetDefinition("core.datasource.text")
            .Create(Guid.NewGuid(), new TextDataSourceConfig("first.txt"));
        var canvas = new CanvasViewModel(registry);
        var viewModel = new NodeViewModel(node, registry.GetDefinition(node.TypeId), new Point(0, 0));
        canvas.Nodes.Add(viewModel);
        var panel = new PropertyPanelViewModel(canvas);
        panel.SetSelectedNode(viewModel);
        var field = panel.Fields.Single(item => item.PropertyName == nameof(TextDataSourceConfig.FilePath));

        var editor = new ConfigFieldEditor { Field = field };
        var grid = editor.Content.Should().BeOfType<Grid>().Subject;
        var textBox = grid.Children[0].Should().BeOfType<TextBox>().Subject;
        textBox.Text.Should().Be("first.txt");

        panel.EditProperty(nameof(TextDataSourceConfig.FilePath), "second.txt").Should().BeTrue();
        textBox.Text.Should().Be("second.txt");

        canvas.CommandHistory.Undo();
        textBox.Text.Should().Be("first.txt");
    }

    [Fact]
    public void NodeCanvas_SetDarkTheme_RebuildsRetainedSceneForTheme()
    {
        var canvasViewModel = new CanvasViewModel();
        canvasViewModel.Nodes.Add(new NodeViewModel(Guid.NewGuid(), "core.llm.openai", "OpenAI 调用", 40, 40));
        using var canvas = new NodeCanvas { Canvas = canvasViewModel };

        canvas.SetDarkTheme(isDarkTheme: true);

        canvas.RetainedScene.IsDarkTheme.Should().BeTrue();
        canvas.RetainedScene.NodeOperations.Should().ContainSingle().Which.Snapshot.IsDarkTheme.Should().BeTrue();

        canvas.SetDarkTheme(isDarkTheme: false);

        canvas.RetainedScene.IsDarkTheme.Should().BeFalse();
        canvas.RetainedScene.NodeOperations.Should().ContainSingle().Which.Snapshot.IsDarkTheme.Should().BeFalse();
    }

    [Fact]
    public void ToolboxListBox_UsesListBoxStyleKey_SoControlThemeRendersItems()
    {
        var listBox = new ToolboxListBox();

        listBox.StyleKey.Should().Be(typeof(ListBox));
    }

    [Fact]
    public void PasswordEditor_UsesStretchGridWithClearSecretButton()
    {
        var registry = NodeRegistry.CreateDefault();
        var node = registry.GetDefinition("core.llm.openai")
            .Create(Guid.NewGuid(), new OpenAiLlmNodeConfig());
        var canvas = new CanvasViewModel(registry);
        var viewModel = new NodeViewModel(node, registry.GetDefinition(node.TypeId), new Point(0, 0));
        canvas.Nodes.Add(viewModel);
        var panel = new PropertyPanelViewModel(canvas);
        panel.SetSelectedNode(viewModel);
        var passwordField = panel.Fields.Single(field => field.IsPassword);

        var editor = new ConfigFieldEditor { Field = passwordField };

        var grid = editor.Content.Should().BeOfType<Grid>().Subject;
        grid.Children[0].Should().BeOfType<TextBox>();
        grid.Children[1].Should().BeOfType<Button>().Which.Content.Should().Be("清除");
    }

    [Fact]
    public void EdgeDrawOperation_SelectedEdge_ExpandsStrokeAndUpdatesThemeSnapshot()
    {
        var edgeId = Guid.NewGuid();
        using var unselected = new EdgeDrawOperation(new EdgeDrawSnapshot(
            edgeId,
            new Point(0, 0),
            new Point(120, 40),
            2,
            IsSelected: false,
            IsDarkTheme: false));
        using var selectedDark = new EdgeDrawOperation(new EdgeDrawSnapshot(
            edgeId,
            new Point(0, 0),
            new Point(120, 40),
            2,
            IsSelected: true,
            IsDarkTheme: true));

        selectedDark.Snapshot.IsSelected.Should().BeTrue();
        selectedDark.Snapshot.IsDarkTheme.Should().BeTrue();
        selectedDark.Equals(unselected).Should().BeFalse();
        selectedDark.Bounds.Width.Should().BeGreaterThanOrEqualTo(unselected.Bounds.Width);
    }
}
