using FlowForge.App.Controls;
using FlowForge.App.ViewModels;
using Avalonia;
using FluentAssertions;
using Avalonia.Input;
using Avalonia.Media;

namespace FlowForge.App.Tests;

[Collection("AvaloniaControl")]
public sealed class NodeCanvasTests
{
    [Fact]
    public void FitToContent_EmptyAndDistantNodes_CentersOnlyRealContent()
    {
        var model = new CanvasViewModel();
        using var canvas = new NodeCanvas { Canvas = model };
        canvas.Viewport.ViewSize = new Size(650, 400);
        canvas.Viewport.PanBy(new Vector(80, 40));
        canvas.FitToContent();
        canvas.Viewport.Transform.Pan.Should().Be(default(Vector));
        canvas.RetainedVisuals.Should().BeEmpty();

        model.Nodes.Add(new NodeViewModel(Guid.NewGuid(), "source", "源", -250, 120));
        model.Nodes.Add(new NodeViewModel(Guid.NewGuid(), "sink", "目标", 640, -100));
        canvas.FitToContent();
        canvas.Viewport.WorldBounds.Contains(new Point(-250, 120)).Should().BeTrue();
        canvas.Viewport.WorldBounds.Contains(new Point(860, -4)).Should().BeTrue();
        canvas.Viewport.Transform.Zoom.Should().BeLessThan(1);
    }

    [Fact]
    public void CanvasAndToolbox_WhenAssigned_AreStoredAsControlProperties()
    {
        var canvasViewModel = new CanvasViewModel();
        var toolboxViewModel = new ToolboxViewModel();

        var canvas = new NodeCanvas
        {
            Canvas = canvasViewModel,
            Toolbox = toolboxViewModel,
        };

        canvas.Canvas.Should().BeSameAs(canvasViewModel);
        canvas.Toolbox.Should().BeSameAs(toolboxViewModel);
    }

    [Fact]
    public void ShouldUseAddNodeShortcut_CtrlClickOnNode_ReturnsFalse()
    {
        var shouldAddNode = NodeCanvas.ShouldUseAddNodeShortcut(
            KeyModifiers.Control,
            hasHitNode: true,
            hasHitPort: false,
            hasToolbox: true);

        shouldAddNode.Should().BeFalse();
    }

    [Fact]
    public void ShouldUseAddNodeShortcut_CtrlClickOnEmptyCanvas_ReturnsTrue()
    {
        var shouldAddNode = NodeCanvas.ShouldUseAddNodeShortcut(
            KeyModifiers.Control,
            hasHitNode: false,
            hasHitPort: false,
            hasToolbox: true);

        shouldAddNode.Should().BeTrue();
    }

    [Fact]
    public void ResolveSelectionGesture_PressSelectedNodeWithoutModifiers_PreservesCurrentSelection()
    {
        var gesture = NodeCanvas.ResolveSelectionGesture(KeyModifiers.None, isNodeAlreadySelected: true);

        gesture.Should().Be(SelectionGesture.Add);
    }

    [Fact]
    public void ResolveSelectionGesture_PressUnselectedNodeWithoutModifiers_ReplacesCurrentSelection()
    {
        var gesture = NodeCanvas.ResolveSelectionGesture(KeyModifiers.None, isNodeAlreadySelected: false);

        gesture.Should().Be(SelectionGesture.Replace);
    }

    [Theory]
    [InlineData(NodeExecutionVisualState.Idle, "#B8C9D7")]
    [InlineData(NodeExecutionVisualState.Running, "#D97706")]
    [InlineData(NodeExecutionVisualState.Success, "#087D60")]
    [InlineData(NodeExecutionVisualState.Failed, "#C63440")]
    public void ResolveNodeBorderColor_DifferentExecutionStates_ReturnExpectedColor(
        NodeExecutionVisualState state,
        string expectedColor)
    {
        var color = NodeCanvas.ResolveNodeBorderColor(state);

        color.Should().Be(Color.Parse(expectedColor));
    }

    [Fact]
    public void Canvas_NodeExecutionStateChanges_TriggersRenderInvalidation()
    {
        var canvasViewModel = new CanvasViewModel();
        var node = new NodeViewModel(Guid.NewGuid(), "core.datasource.csv", "CSV 读取", 10, 20);
        canvasViewModel.Nodes.Add(node);

        var canvas = new NodeCanvas
        {
            Canvas = canvasViewModel,
        };

        var versionBefore = canvas.RenderInvalidationVersion;

        node.ExecutionState = NodeExecutionVisualState.Running;

        canvas.RenderInvalidationVersion.Should().BeGreaterThan(versionBefore);
    }

    [Fact]
    public void Canvas_EdgeCollectionChanges_TriggersRenderInvalidation()
    {
        var canvasViewModel = new CanvasViewModel();
        var sourceNode = new NodeViewModel(Guid.NewGuid(), "source", "源", 10, 20);
        var targetNode = new NodeViewModel(Guid.NewGuid(), "target", "目标", 300, 20);
        var source = new PortViewModel(sourceNode, "out", "输出", PortDirection.Output, typeof(string), 0);
        var target = new PortViewModel(targetNode, "in", "输入", PortDirection.Input, typeof(string), 0);
        sourceNode.Outputs.Add(source);
        targetNode.Inputs.Add(target);
        canvasViewModel.Nodes.Add(sourceNode);
        canvasViewModel.Nodes.Add(targetNode);
        var canvas = new NodeCanvas { Canvas = canvasViewModel };
        var versionBefore = canvas.RenderInvalidationVersion;

        canvasViewModel.Edges.Add(new EdgeViewModel(Guid.NewGuid(), source, target));

        canvas.RenderInvalidationVersion.Should().BeGreaterThan(versionBefore);
    }

    [Fact]
    public void Canvas_ControlSize_UpdatesViewportBeforeRenderPass()
    {
        var canvas = new NodeCanvas();

        canvas.Measure(new Size(400, 200));
        canvas.Arrange(new Rect(0, 0, 400, 200));

        canvas.Viewport.ViewSize.Should().Be(new Size(400, 200));
    }

    [Fact]
    public void Canvas_NodeChangedAfterCollectionReset_DoesNotResurrectRetainedNode()
    {
        var canvasViewModel = new CanvasViewModel();
        var node = new NodeViewModel(Guid.NewGuid(), "core.datasource.csv", "CSV 读取", 10, 20);
        canvasViewModel.Nodes.Add(node);
        var canvas = new NodeCanvas { Canvas = canvasViewModel };
        canvas.RetainedScene.NodeOperations.Should().ContainSingle();

        canvasViewModel.Nodes.Clear();
        var versionAfterClear = canvas.RenderInvalidationVersion;
        node.Position = new Point(500, 600);
        node.ExecutionState = NodeExecutionVisualState.Running;

        canvas.RetainedScene.NodeOperations.Should().BeEmpty();
        canvas.RenderInvalidationVersion.Should().Be(versionAfterClear);
    }

    [Fact]
    public void Canvas_NodeReAddedAfterReset_ResumesRetainedUpdates()
    {
        var canvasViewModel = new CanvasViewModel();
        var node = new NodeViewModel(Guid.NewGuid(), "core.datasource.csv", "CSV 读取", 10, 20);
        canvasViewModel.Nodes.Add(node);
        var canvas = new NodeCanvas { Canvas = canvasViewModel };
        canvasViewModel.Nodes.Clear();

        canvasViewModel.Nodes.Add(node);
        node.Position = new Point(40, 50);

        canvas.RetainedScene.NodeOperations.Should().ContainSingle()
            .Which.Snapshot.Bounds.Position.Should().Be(new Point(40, 50));
    }

    [Theory]
    [InlineData(Key.Delete)]
    [InlineData(Key.Back)]
    public void HandleKeyDown_DeleteOrBackspaceWithSelectedNode_DeletesNodeAndSupportsUndo(Key deleteKey)
    {
        var canvasViewModel = new CanvasViewModel();
        var node = new NodeViewModel(Guid.NewGuid(), "core.datasource.csv", "CSV 读取", 10, 20);
        canvasViewModel.Nodes.Add(node);
        canvasViewModel.SelectNodeCommand.Execute(new SelectNodeRequest(node.Id, SelectionGesture.Replace));
        using var canvas = new NodeCanvas { Canvas = canvasViewModel };

        canvas.HandleKeyDown(deleteKey).Should().BeTrue();
        canvasViewModel.Nodes.Should().BeEmpty();
        canvas.RetainedScene.NodeOperations.Should().BeEmpty();

        canvasViewModel.CommandHistory.Undo().Should().BeTrue();
        canvasViewModel.Nodes.Should().ContainSingle().Which.Should().BeSameAs(node);
    }

    [Fact]
    public void HandleKeyDown_DeleteWithoutSelection_ReturnsFalse()
    {
        var canvasViewModel = new CanvasViewModel();
        canvasViewModel.Nodes.Add(new NodeViewModel(Guid.NewGuid(), "core.datasource.csv", "CSV 读取", 10, 20));
        using var canvas = new NodeCanvas { Canvas = canvasViewModel };

        canvas.HandleKeyDown(Key.Delete).Should().BeFalse();
        canvasViewModel.Nodes.Should().ContainSingle();
    }

    [Fact]
    public void BuildContextMenu_OnNodeAndEdge_ProvidesExecutableUndoableDeleteActions()
    {
        var source = new NodeViewModel(Guid.NewGuid(), "core.datasource.text", "文本读取", 0, 0);
        var target = new NodeViewModel(Guid.NewGuid(), "core.sink.console", "控制台输出", 400, 0);
        var output = new PortViewModel(source, "content", "内容", PortDirection.Output, typeof(string), 0);
        var input = new PortViewModel(target, "value", "值", PortDirection.Input, typeof(object), 0);
        source.Outputs.Add(output);
        target.Inputs.Add(input);
        var edge = new EdgeViewModel(Guid.NewGuid(), output, input);
        var canvasViewModel = new CanvasViewModel();
        canvasViewModel.Nodes.Add(source);
        canvasViewModel.Nodes.Add(target);
        canvasViewModel.Edges.Add(edge);
        using var canvas = new NodeCanvas { Canvas = canvasViewModel };

        var edgeMidpoint = new Point((output.AnchorPoint.X + input.AnchorPoint.X) / 2, output.AnchorPoint.Y);
        var edgeMenu = canvas.BuildContextMenu(edgeMidpoint);
        edgeMenu.Should().NotBeNull();
        var deleteEdgeItem = edgeMenu!.ItemsSource!.OfType<Avalonia.Controls.MenuItem>()
            .Single(item => Equals(item.Header, "删除连线"));
        deleteEdgeItem.Command!.Execute(deleteEdgeItem.CommandParameter);
        canvasViewModel.Edges.Should().BeEmpty();

        canvasViewModel.CommandHistory.Undo().Should().BeTrue();
        canvasViewModel.Edges.Should().ContainSingle();

        var nodeMenu = canvas.BuildContextMenu(new Point(40, 40));
        nodeMenu.Should().NotBeNull();
        var deleteNodeItem = nodeMenu!.ItemsSource!.OfType<Avalonia.Controls.MenuItem>()
            .Single(item => Equals(item.Header, "删除节点"));
        deleteNodeItem.Command!.Execute(deleteNodeItem.CommandParameter);
        canvasViewModel.Nodes.Should().ContainSingle().Which.Should().BeSameAs(target);
        canvasViewModel.Edges.Should().BeEmpty();

        canvasViewModel.CommandHistory.Undo().Should().BeTrue();
        canvasViewModel.Nodes.Should().HaveCount(2);
        canvasViewModel.Edges.Should().ContainSingle();
    }

    [Fact]
    public void EdgeSelectionChange_UpdatesRetainedEdgeSnapshot()
    {
        var source = new NodeViewModel(Guid.NewGuid(), "core.datasource.text", "文本读取", 0, 0);
        var target = new NodeViewModel(Guid.NewGuid(), "core.sink.console", "控制台输出", 400, 0);
        var output = new PortViewModel(source, "content", "内容", PortDirection.Output, typeof(string), 0);
        var input = new PortViewModel(target, "value", "值", PortDirection.Input, typeof(object), 0);
        source.Outputs.Add(output);
        target.Inputs.Add(input);
        var edge = new EdgeViewModel(Guid.NewGuid(), output, input);
        var canvasViewModel = new CanvasViewModel();
        canvasViewModel.Nodes.Add(source);
        canvasViewModel.Nodes.Add(target);
        canvasViewModel.Edges.Add(edge);
        using var canvas = new NodeCanvas { Canvas = canvasViewModel };

        canvasViewModel.SelectEdgeCommand.Execute(edge.Id);

        canvas.RetainedScene.EdgeOperations.Should().ContainSingle()
            .Which.Snapshot.IsSelected.Should().BeTrue();
    }
}
