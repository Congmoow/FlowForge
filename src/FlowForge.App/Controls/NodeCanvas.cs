using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using FlowForge.App.Canvas;
using FlowForge.App.ViewModels;

namespace FlowForge.App.Controls;

/// <summary>
/// 节点画布控件，负责自绘网格和节点。
/// </summary>
public sealed class NodeCanvas : Panel, IDisposable
{
    private const double PortHitRadius = 10;
    private const double EdgeStrokeWidth = 2;

    private static readonly IBrush CanvasBackground = new SolidColorBrush(Color.Parse("#F4F7FA"));
    private static readonly IBrush GridDots = new SolidColorBrush(Color.Parse("#C7D3DE"));
    private static readonly IDashStyle DotSpacing = new DashStyle([0.05, 13.95], 0);
    private static readonly Pen EdgePen = new(new SolidColorBrush(Color.Parse("#087D70")), EdgeStrokeWidth);
    private static readonly Pen CompatibleStroke = new(new SolidColorBrush(Color.Parse("#087D70")), 2);

    private static readonly IBrush IncompatibleFill = new SolidColorBrush(Color.Parse("#C63440"));
    private static readonly Pen IncompatibleStroke = new(new SolidColorBrush(Color.Parse("#FFFFFF")), 1.5);
    private Guid? draggingNodeId;
    private bool isDraggingSelection;
    private Dictionary<NodeViewModel, Point>? dragStartPositions;
    private Point lastPointerPosition;
    private bool isDraggingEdge;
    private bool isPanning;
    private bool isSpacePressed;
    private CanvasViewModel? observedCanvas;
    private readonly HashSet<NodeViewModel> subscribedNodes = [];
    private readonly HashSet<EdgeViewModel> subscribedEdges = [];
    private RetainedCanvasScene retainedScene = new();
    private readonly Dictionary<Guid, RetainedOperationVisual> nodeVisuals = [];
    private readonly Dictionary<Guid, RetainedOperationVisual> edgeVisuals = [];
    private readonly HashSet<Guid> visibleIds = [];
    private readonly List<Guid> removedIds = [];
    private readonly MatrixTransform sceneTransform = new();
    private readonly CanvasBackgroundVisual backgroundVisual;
    private readonly Avalonia.Controls.Canvas sceneLayer;
    private readonly IDisposable canvasSubscription;
    private bool disposed;
    private long renderFrameCount;
    private long sceneOperationRenderCount;

    /// <summary>
    /// 画布 ViewModel 属性。
    /// </summary>
    public static readonly StyledProperty<CanvasViewModel?> CanvasProperty =
        AvaloniaProperty.Register<NodeCanvas, CanvasViewModel?>(nameof(Canvas));

    /// <summary>
    /// 节点库 ViewModel 属性。
    /// </summary>
    public static readonly StyledProperty<ToolboxViewModel?> ToolboxProperty =
        AvaloniaProperty.Register<NodeCanvas, ToolboxViewModel?>(nameof(Toolbox));

    /// <summary>
    /// 初始化节点画布控件。
    /// </summary>
    public NodeCanvas()
    {
        // 两个绘制子层不接收输入，透明背景让画布本身成为整个编辑区域的命中目标。
        Background = Brushes.Transparent;
        Focusable = true;
        ClipToBounds = true;
        backgroundVisual = new CanvasBackgroundVisual(this)
        {
            IsHitTestVisible = false,
            ZIndex = -1,
        };
        sceneLayer = new Avalonia.Controls.Canvas
        {
            ClipToBounds = false,
            IsHitTestVisible = false,
            RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Absolute),
        };
        Children.Add(backgroundVisual);
        Children.Add(sceneLayer);
        sceneLayer.RenderTransform = sceneTransform;
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DropEvent, OnDrop);
        canvasSubscription = this.GetObservable(CanvasProperty).Subscribe(ObserveCanvas);
        Viewport.Changed += OnViewportChanged;
    }

    /// <summary>
    /// 画布 ViewModel。
    /// </summary>
    public CanvasViewModel? Canvas
    {
        get => GetValue(CanvasProperty);
        set => SetValue(CanvasProperty, value);
    }

    /// <summary>
    /// 节点库 ViewModel。
    /// </summary>
    public ToolboxViewModel? Toolbox
    {
        get => GetValue(ToolboxProperty);
        set => SetValue(ToolboxProperty, value);
    }

    /// <summary>
    /// 当前画布视口。节点位置和连线端点保存在 world 坐标中。
    /// </summary>
    public CanvasViewport Viewport { get; } = new();

    /// <summary>
    /// 当前画布的 retained 绘制场景。
    /// </summary>
    public RetainedCanvasScene RetainedScene => retainedScene;

    /// <summary>
    /// 当前已进入 visual tree 的可见 retained operation 子 visual。
    /// </summary>
    public IReadOnlyCollection<RetainedOperationVisual> RetainedVisuals =>
        nodeVisuals.Values.Concat(edgeVisuals.Values).ToArray();

    /// <summary>
    /// 获取因 ViewModel 状态变化触发的渲染失效次数。
    /// </summary>
    public int RenderInvalidationVersion { get; private set; }

    /// <summary>
    /// 获取控件背景层实际进入 Render 的累计次数，用于性能采样而不参与数据绑定。
    /// </summary>
    public long RenderFrameCount => Interlocked.Read(ref renderFrameCount);

    /// <summary>
    /// 获取节点与连线 retained <see cref="Avalonia.Rendering.SceneGraph.ICustomDrawOperation.Render"/> 实际执行累计次数。
    /// </summary>
    public long SceneOperationRenderCount => Interlocked.Read(ref sceneOperationRenderCount);

    /// <summary>
    /// 返回执行状态对应的节点边框颜色。
    /// </summary>
    /// <param name="state">节点执行状态。</param>
    /// <returns>节点边框颜色。</returns>
    public static Color ResolveNodeBorderColor(NodeExecutionVisualState state)
    {
        return state switch
        {
            NodeExecutionVisualState.Idle => Color.Parse("#B8C9D7"),
            NodeExecutionVisualState.Running => Color.Parse("#D97706"),
            NodeExecutionVisualState.Success => Color.Parse("#087D60"),
            NodeExecutionVisualState.Failed => Color.Parse("#C63440"),
            _ => Color.Parse("#B8C9D7"),
        };
    }

    /// <inheritdoc />
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        Viewport.ViewSize = e.NewSize;
        base.OnSizeChanged(e);
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var child in Children)
        {
            child.Measure(availableSize);
        }

        return new Size(
            double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width,
            double.IsInfinity(availableSize.Height) ? 0 : availableSize.Height);
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var child in Children)
        {
            child.Arrange(new Rect(finalSize));
        }

        return finalSize;
    }

    private void RenderCanvasBackground(DrawingContext context)
    {
        Interlocked.Increment(ref renderFrameCount);

        var bounds = new Rect(backgroundVisual.Bounds.Size);
        context.FillRectangle(CanvasBackground, bounds);
        using (context.PushTransform(Viewport.Transform.WorldToViewMatrix))
        {
            DrawGrid(context, Viewport.WorldBounds, Viewport.Transform.Zoom);

            if (Canvas is { Nodes.Count: > 0 } canvas)
            {
                if (canvas.DraftEdge is not null)
                {
                    DrawEdge(context, canvas.DraftEdge);
                }

                DrawConnectionPreview(context, canvas);
            }
        }
    }

    private static void DrawEdge(DrawingContext context, EdgeViewModel edge)
    {
        var geometry = BezierEdgeShape.CreateGeometry(edge.StartPoint, edge.EndPoint);
        context.DrawGeometry(null, EdgePen, geometry);
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        var point = e.GetCurrentPoint(this);
        var position = e.GetPosition(this);
        if (point.Properties.PointerUpdateKind == PointerUpdateKind.MiddleButtonPressed
            || (point.Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed && isSpacePressed))
        {
            isPanning = true;
            lastPointerPosition = position;
            Focus();
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }

        if (point.Properties.PointerUpdateKind == PointerUpdateKind.RightButtonPressed
            && Canvas is { } contextCanvas)
        {
            Focus();
            var worldPosition = Viewport.Transform.ViewToWorld(position);
            var hitNode = FindNodeAt(contextCanvas, worldPosition);
            if (hitNode is not null)
            {
                if (!hitNode.IsSelected)
                {
                    contextCanvas.SelectNodeCommand.Execute(new SelectNodeRequest(hitNode.Id, SelectionGesture.Replace));
                }
            }
            else if (FindEdgeAt(contextCanvas, worldPosition) is { } hitEdge)
            {
                contextCanvas.SelectEdgeCommand.Execute(hitEdge.Id);
            }

            ContextMenu = BuildContextMenu(worldPosition);
            return;
        }

        if (!point.Properties.IsLeftButtonPressed || Canvas is not { } canvas)
        {
            return;
        }

        Focus();
        var pressInView = position;
        position = Viewport.Transform.ViewToWorld(pressInView);
        var port = FindPortAt(canvas, position);
        var node = FindNodeAt(canvas, position);
        if (ShouldUseAddNodeShortcut(e.KeyModifiers, node is not null, port is not null, Toolbox?.SelectedTemplate is not null))
        {
            canvas.AddNodeFromTemplateCommand.Execute(new AddNodeFromTemplateRequest(Toolbox!.SelectedTemplate!, position));
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (port is { Direction: PortDirection.Output })
        {
            isDraggingEdge = true;
            canvas.BeginEdgeDragCommand.Execute(new BeginEdgeDragRequest(port, position));
            e.Pointer.Capture(this);
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        if (node is null)
        {
            if (FindEdgeAt(canvas, position) is { } hitEdge)
            {
                canvas.SelectEdgeCommand.Execute(hitEdge.Id);
            }
            else
            {
                canvas.ClearSelectionCommand.Execute(null);
            }

            InvalidateVisual();
            e.Handled = true;
            return;
        }

        canvas.SelectNodeCommand.Execute(new SelectNodeRequest(node.Id, ResolveSelectionGesture(e.KeyModifiers, node.IsSelected)));
        draggingNodeId = node.Id;
        isDraggingSelection = node.IsSelected && canvas.Nodes.Count(candidate => candidate.IsSelected) > 1;
        dragStartPositions = (isDraggingSelection ? canvas.Nodes.Where(candidate => candidate.IsSelected) : [node])
            .ToDictionary(candidate => candidate, candidate => candidate.Position);
        // 首次与后续移动都以视口坐标求差，再按缩放比例换算一次。
        lastPointerPosition = pressInView;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        if (isDraggingEdge && Canvas is { } edgeCanvas)
        {
            var position = Viewport.Transform.ViewToWorld(e.GetPosition(this));
            edgeCanvas.UpdateEdgeDragCommand.Execute(position);
            edgeCanvas.PreviewEdgeTargetCommand.Execute(FindPortAt(edgeCanvas, position));
            InvalidateCanvas();
            e.Handled = true;
            return;
        }

        if (isPanning)
        {
            var panPosition = e.GetPosition(this);
            var panDelta = panPosition - lastPointerPosition;
            Viewport.PanBy(panDelta);
            lastPointerPosition = panPosition;
            e.Handled = true;
            return;
        }

        if (draggingNodeId is not { } nodeId || Canvas is not { } canvas)
        {
            return;
        }

        var point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed)
        {
            StopDragging(e.Pointer);
            return;
        }

        var currentPosition = e.GetPosition(this);
        var delta = currentPosition - lastPointerPosition;
        if (delta == default)
        {
            return;
        }

        if (isDraggingSelection)
        {
            canvas.MoveSelectedNodesCommand.Execute(ToWorldVector(delta));
        }
        else
        {
            canvas.MoveNodeCommand.Execute(new MoveNodeRequest(nodeId, ToWorldVector(delta)));
        }
        lastPointerPosition = currentPosition;
        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);

        if (isPanning)
        {
            isPanning = false;
            e.Pointer.Capture(null);
            e.Handled = true;
            return;
        }

        if (isDraggingEdge && Canvas is { } canvas)
        {
            var targetPort = FindPortAt(canvas, Viewport.Transform.ViewToWorld(e.GetPosition(this)));
            if (targetPort is { Direction: PortDirection.Input })
            {
                canvas.CompleteEdgeDragCommand.Execute(targetPort);
            }
            else
            {
                canvas.CancelEdgeDragCommand.Execute(null);
            }

            isDraggingEdge = false;
            e.Pointer.Capture(null);
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        StopDragging(e.Pointer);
        e.Handled = true;
    }

    private static void DrawGrid(DrawingContext context, Rect bounds, double zoom)
    {
        var step = CanvasViewport.GridStepForZoom(zoom);
        var pen = new Pen(GridDots, step / 14, DotSpacing, PenLineCap.Round);
        var x = Math.Floor(bounds.Left / step) * step;
        var firstY = Math.Floor(bounds.Top / step) * step;
        for (var y = firstY; y <= bounds.Bottom; y += step)
        {
            context.DrawLine(pen, new Point(x, y), new Point(bounds.Right, y));
        }
    }

    /// <summary>显示全部节点，空画布恢复到原点。</summary>
    public void FitToContent()
    {
        if (Canvas is not { Nodes.Count: > 0 } canvas)
        {
            Viewport.Reset();
            return;
        }

        var bounds = CanvasCulling.NodeBounds(canvas.Nodes[0].Position);
        foreach (var node in canvas.Nodes)
        {
            bounds = bounds.Union(CanvasCulling.NodeBounds(node.Position));
        }

        Viewport.Fit(bounds);
    }

    private static void DrawConnectionPreview(DrawingContext context, CanvasViewModel canvas)
    {
        if (canvas.PreviewTargetPort is not { } target)
        {
            return;
        }

        if (canvas.ConnectionPreviewState == ConnectionPreviewState.Compatible)
        {
            context.DrawEllipse(null, CompatibleStroke, target.AnchorPoint, 10, 10);
            return;
        }

        if (canvas.ConnectionPreviewState != ConnectionPreviewState.Incompatible)
        {
            return;
        }

        var center = target.AnchorPoint + new Vector(-18, -18);
        context.DrawEllipse(IncompatibleFill, IncompatibleStroke, center, 8, 8);
        context.DrawLine(IncompatibleStroke, center + new Vector(-4, -4), center + new Vector(4, 4));
    }

    private static NodeViewModel? FindNodeAt(CanvasViewModel canvas, Point position)
    {
        foreach (var node in canvas.Nodes.Reverse())
        {
            var bounds = CanvasCulling.NodeBounds(node.Position);
            if (bounds.Contains(position))
            {
                return node;
            }
        }

        return null;
    }

    private static PortViewModel? FindPortAt(CanvasViewModel canvas, Point position)
    {
        foreach (var node in canvas.Nodes.Reverse())
        {
            foreach (var port in node.Inputs.Concat(node.Outputs))
            {
                if (Distance(port.AnchorPoint, position) <= PortHitRadius)
                {
                    return port;
                }
            }
        }

        return null;
    }

    private EdgeViewModel? FindEdgeAt(CanvasViewModel canvas, Point position)
    {
        var operationsById = retainedScene.EdgeOperations.ToDictionary(operation => operation.Snapshot.Id);
        foreach (var edge in canvas.Edges.Reverse())
        {
            if (operationsById.TryGetValue(edge.Id, out var operation))
            {
                if (operation.HitTest(position))
                {
                    return edge;
                }

                continue;
            }

            using var fallback = new EdgeDrawOperation(
                new EdgeDrawSnapshot(edge.Id, edge.StartPoint, edge.EndPoint, EdgeStrokeWidth, edge.IsSelected));
            if (fallback.HitTest(position))
            {
                return edge;
            }
        }

        return null;
    }

    private static double Distance(Point first, Point second)
    {
        var delta = first - second;
        return Math.Sqrt(delta.X * delta.X + delta.Y * delta.Y);
    }

    private Vector ToWorldVector(Vector viewVector)
    {
        return new Vector(
            viewVector.X / Viewport.Transform.Zoom,
            viewVector.Y / Viewport.Transform.Zoom);
    }

    /// <inheritdoc />
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            return;
        }

        var factor = Math.Pow(1.1, e.Delta.Y);
        Viewport.ZoomAt(e.GetPosition(this), Viewport.Transform.Zoom * factor);
        e.Handled = true;
    }

    /// <summary>
    /// 按画布 world 坐标生成右键上下文菜单；命中节点/连线时提供可撤销删除入口。
    /// </summary>
    /// <param name="worldPosition">右键点击处的 world 坐标。</param>
    /// <returns>画布已绑定时返回菜单，否则返回 <see langword="null"/>。</returns>
    public ContextMenu? BuildContextMenu(Point worldPosition)
    {
        if (Canvas is not { } canvas)
        {
            return null;
        }

        var items = new List<object>();
        var hitNode = FindNodeAt(canvas, worldPosition);
        if (hitNode is not null)
        {
            var selectedNodeCount = canvas.Nodes.Count(candidate => candidate.IsSelected);
            if (hitNode.IsSelected && selectedNodeCount > 1)
            {
                items.Add(new MenuItem
                {
                    Header = $"删除所选节点 ({selectedNodeCount})",
                    Command = canvas.DeleteSelectionCommand,
                });
            }
            else
            {
                items.Add(new MenuItem
                {
                    Header = "删除节点",
                    Command = canvas.DeleteNodeCommand,
                    CommandParameter = hitNode.Id,
                });
            }
        }
        else if (FindEdgeAt(canvas, worldPosition) is { } hitEdge)
        {
            items.Add(new MenuItem
            {
                Header = "删除连线",
                Command = canvas.DeleteEdgeCommand,
                CommandParameter = hitEdge.Id,
            });
        }
        else
        {
            if (Toolbox is { SelectedTemplate: { } template })
            {
                items.Add(new MenuItem
                {
                    Header = $"在此添加 {template.Title}",
                    Command = canvas.AddNodeFromTemplateCommand,
                    CommandParameter = new AddNodeFromTemplateRequest(template, worldPosition),
                });
            }

            if (canvas.HasSelection)
            {
                items.Add(new MenuItem
                {
                    Header = "删除所选",
                    Command = canvas.DeleteSelectionCommand,
                });
            }
        }

        if (items.Count > 0)
        {
            items.Add(new Separator());
        }

        var undoItem = new MenuItem
        {
            Header = "撤销",
            IsEnabled = canvas.CommandHistory.CanUndo,
        };
        undoItem.Click += (_, _) => canvas.CommandHistory.Undo();
        items.Add(undoItem);

        var redoItem = new MenuItem
        {
            Header = "重做",
            IsEnabled = canvas.CommandHistory.CanRedo,
        };
        redoItem.Click += (_, _) => canvas.CommandHistory.Redo();
        items.Add(redoItem);

        return new ContextMenu { ItemsSource = items };
    }

    /// <summary>
    /// 处理画布键盘按键（Space 平移修饰键、Delete/Backspace 删除选中项）。
    /// </summary>
    /// <param name="key">按下的按键。</param>
    /// <returns>画布消费该按键时返回 <see langword="true"/>。</returns>
    public bool HandleKeyDown(Key key)
    {
        if (key == Key.Space)
        {
            isSpacePressed = true;
            return true;
        }

        if (key is Key.Delete or Key.Back && Canvas is { HasSelection: true } canvas)
        {
            canvas.DeleteSelectionCommand.Execute(null);
            return true;
        }

        return false;
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (HandleKeyDown(e.Key))
        {
            e.Handled = true;
        }
    }

    /// <inheritdoc />
    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.Key == Key.Space)
        {
            isSpacePressed = false;
            e.Handled = true;
        }
    }

    /// <inheritdoc />
    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        isSpacePressed = false;
        base.OnLostFocus(e);
    }

    /// <inheritdoc />
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        isPanning = false;
        if (isDraggingEdge)
        {
            isDraggingEdge = false;
            Canvas?.CancelEdgeDragCommand.Execute(null);
        }

        if (dragStartPositions is { } positions && Canvas is { } canvas)
        {
            dragStartPositions = null;
            draggingNodeId = null;
            isDraggingSelection = false;
            canvas.CommitNodeMove(positions);
        }

        base.OnPointerCaptureLost(e);
    }

    private void ObserveCanvas(CanvasViewModel? canvas)
    {
        retainedScene.Dispose();
        retainedScene = new RetainedCanvasScene();

        if (observedCanvas is not null)
        {
            observedCanvas.Nodes.CollectionChanged -= OnNodesChanged;
            observedCanvas.Edges.CollectionChanged -= OnEdgesChanged;
            observedCanvas.PropertyChanged -= OnCanvasPropertyChanged;
        }

        UnsubscribeAllNodes();
        UnsubscribeAllEdges();
        observedCanvas = canvas;
        if (observedCanvas is not null)
        {
            observedCanvas.Nodes.CollectionChanged += OnNodesChanged;
            observedCanvas.Edges.CollectionChanged += OnEdgesChanged;
            observedCanvas.PropertyChanged += OnCanvasPropertyChanged;
            SyncNodeSubscriptions();
            SyncEdgeSubscriptions();
        }

        SyncRetainedScene();
        SyncRetainedVisuals(arrangeChildren: true);
        InvalidateCanvas();
    }

    private void OnNodesChanged(object? sender, NotifyCollectionChangedEventArgs eventArgs)
    {
        // Reset（例如 ObservableCollection.Clear）不携带 OldItems，按差集对账，
        // 确保已离开集合的节点不再驱动 retained scene，避免撤销旧命令时出现幽灵节点。
        SyncNodeSubscriptions();
        SyncRetainedScene();
        SyncRetainedVisuals(arrangeChildren: true);
        InvalidateCanvas();
    }

    private void SyncNodeSubscriptions()
    {
        var currentNodes = observedCanvas is null
            ? new HashSet<NodeViewModel>()
            : new HashSet<NodeViewModel>(observedCanvas.Nodes);
        foreach (var node in subscribedNodes.Where(node => !currentNodes.Contains(node)).ToArray())
        {
            node.PropertyChanged -= OnNodePropertyChanged;
            subscribedNodes.Remove(node);
        }

        foreach (var node in currentNodes)
        {
            if (subscribedNodes.Add(node))
            {
                node.PropertyChanged += OnNodePropertyChanged;
            }
        }
    }

    private void UnsubscribeAllNodes()
    {
        foreach (var node in subscribedNodes)
        {
            node.PropertyChanged -= OnNodePropertyChanged;
        }

        subscribedNodes.Clear();
    }

    private void OnCanvasPropertyChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        InvalidateCanvas();
    }

    private void OnNodePropertyChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (sender is not NodeViewModel node
            || !subscribedNodes.Contains(node)
            || !AffectsNodeVisual(eventArgs.PropertyName))
        {
            return;
        }

        if (retainedScene.UpdateNode(node) is null)
        {
            return;
        }

        if (observedCanvas is not null && eventArgs.PropertyName is null or nameof(NodeViewModel.Position))
        {
            foreach (var edge in observedCanvas.Edges.Where(edge =>
                edge.Source.Node.Id == node.Id || edge.Target?.Node.Id == node.Id))
            {
                retainedScene.UpdateEdge(edge);
            }
        }

        SyncRetainedVisuals(arrangeChildren: true);
        RenderInvalidationVersion++;
    }

    private static bool AffectsNodeVisual(string? propertyName)
    {
        return propertyName is null
            or nameof(NodeViewModel.Position)
            or nameof(NodeViewModel.IsSelected)
            or nameof(NodeViewModel.Config)
            or nameof(NodeViewModel.ElapsedText)
            or nameof(NodeViewModel.ExecutionState);
    }

    private void OnEdgesChanged(object? sender, NotifyCollectionChangedEventArgs eventArgs)
    {
        SyncEdgeSubscriptions();
        SyncRetainedScene();
        SyncRetainedVisuals(arrangeChildren: true);
        InvalidateCanvas();
    }

    private void SyncEdgeSubscriptions()
    {
        var currentEdges = observedCanvas is null
            ? new HashSet<EdgeViewModel>()
            : new HashSet<EdgeViewModel>(observedCanvas.Edges);
        foreach (var edge in subscribedEdges.Where(edge => !currentEdges.Contains(edge)).ToArray())
        {
            edge.PropertyChanged -= OnEdgePropertyChanged;
            subscribedEdges.Remove(edge);
        }

        foreach (var edge in currentEdges)
        {
            if (subscribedEdges.Add(edge))
            {
                edge.PropertyChanged += OnEdgePropertyChanged;
            }
        }
    }

    private void UnsubscribeAllEdges()
    {
        foreach (var edge in subscribedEdges)
        {
            edge.PropertyChanged -= OnEdgePropertyChanged;
        }

        subscribedEdges.Clear();
    }

    private void OnEdgePropertyChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (sender is not EdgeViewModel edge
            || !subscribedEdges.Contains(edge)
            || eventArgs.PropertyName is not (null or nameof(EdgeViewModel.IsSelected) or nameof(EdgeViewModel.EndPoint)))
        {
            return;
        }

        retainedScene.UpdateEdge(edge);
        SyncRetainedVisuals(arrangeChildren: true);
        RenderInvalidationVersion++;
    }

    private void OnViewportChanged(object? sender, EventArgs eventArgs)
    {
        SyncRetainedVisuals(arrangeChildren: false);
        InvalidateCanvas();
    }

    private void InvalidateCanvas()
    {
        RenderInvalidationVersion++;
        backgroundVisual.InvalidateVisual();
        InvalidateVisual();
    }

    private void SyncRetainedScene()
    {
        if (observedCanvas is null)
        {
            retainedScene.Rebuild(Array.Empty<NodeViewModel>(), Array.Empty<EdgeViewModel>());
            return;
        }

        retainedScene.Rebuild(observedCanvas.Nodes, observedCanvas.Edges);
    }

    private void SyncRetainedVisuals(bool arrangeChildren)
    {
        var bounds = Viewport.WorldBounds;
        SyncVisualMap(nodeVisuals, retainedScene.NodeOperations, bounds);
        SyncVisualMap(edgeVisuals, retainedScene.EdgeOperations, bounds);
        sceneTransform.Matrix = Viewport.Transform.WorldToViewMatrix;
        if (arrangeChildren)
        {
            sceneLayer.InvalidateMeasure();
        }
    }

    private void SyncVisualMap<T>(
        Dictionary<Guid, RetainedOperationVisual> visuals,
        IReadOnlyCollection<T> operations,
        Rect viewport)
        where T : ICustomDrawOperation
    {
        visibleIds.Clear();
        foreach (var operation in operations)
        {
            if (!CanvasCulling.IntersectsIncludingBoundary(operation.Bounds, viewport))
            {
                continue;
            }

            var operationId = operation switch
            {
                NodeDrawOperation node => node.Snapshot.Id,
                EdgeDrawOperation edge => edge.Snapshot.Id,
                _ => throw new InvalidOperationException("未知 retained operation 类型。"),
            };

            visibleIds.Add(operationId);
            if (visuals.TryGetValue(operationId, out var visual))
            {
                var previous = visual.WorldBounds;
                visual.Update(operation, Viewport.Transform);
                if (previous == visual.WorldBounds)
                {
                    continue;
                }
            }
            else
            {
                visual = new RetainedOperationVisual(operation, Viewport.Transform, RecordSceneOperationRender)
                {
                    ZIndex = operation is EdgeDrawOperation ? 0 : 1,
                };
                visuals.Add(operationId, visual);
                sceneLayer.Children.Add(visual);
            }

            Avalonia.Controls.Canvas.SetLeft(visual, visual.WorldBounds.Left);
            Avalonia.Controls.Canvas.SetTop(visual, visual.WorldBounds.Top);
        }

        removedIds.Clear();
        foreach (var id in visuals.Keys)
        {
            if (!visibleIds.Contains(id))
            {
                removedIds.Add(id);
            }
        }

        foreach (var removed in removedIds)
        {
            var visual = visuals[removed];
            visuals.Remove(removed);
            sceneLayer.Children.Remove(visual);
            visual.Dispose();
        }
    }

    /// <summary>
    /// 根据修饰键和节点当前选择状态解析选择手势。
    /// </summary>
    /// <param name="modifiers">当前键盘修饰键。</param>
    /// <param name="isNodeAlreadySelected">节点按下前是否已经选中。</param>
    /// <returns>应发送给画布 ViewModel 的选择手势。</returns>
    public static SelectionGesture ResolveSelectionGesture(KeyModifiers modifiers, bool isNodeAlreadySelected)
    {
        if (modifiers.HasFlag(KeyModifiers.Control))
        {
            return SelectionGesture.Toggle;
        }

        if (modifiers.HasFlag(KeyModifiers.Shift) || isNodeAlreadySelected)
        {
            return SelectionGesture.Add;
        }

        return SelectionGesture.Replace;
    }

    /// <summary>
    /// 判断当前点击是否应该使用从节点库快速添加节点的快捷入口。
    /// </summary>
    /// <param name="modifiers">当前键盘修饰键。</param>
    /// <param name="hasHitNode">是否命中了已有节点。</param>
    /// <param name="hasHitPort">是否命中了已有端口。</param>
    /// <param name="hasToolbox">是否绑定了节点库。</param>
    /// <returns>如果应在当前位置添加节点则返回 true。</returns>
    public static bool ShouldUseAddNodeShortcut(KeyModifiers modifiers, bool hasHitNode, bool hasHitPort, bool hasToolbox)
    {
        return hasToolbox
            && modifiers.HasFlag(KeyModifiers.Control)
            && !hasHitNode
            && !hasHitPort;
    }

    private void StopDragging(IPointer pointer)
    {
        if (draggingNodeId is null)
        {
            return;
        }

        Canvas?.CommitNodeMove(dragStartPositions ?? new Dictionary<NodeViewModel, Point>());
        dragStartPositions = null;
        draggingNodeId = null;
        isDraggingSelection = false;
        pointer.Capture(null);
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        if (Canvas is not { } canvas ||
            e.DataTransfer.TryGetValue(ToolboxListBox.DragNodeTemplateFormat) is not { } template)
        {
            return;
        }

        canvas.AddNodeFromTemplateCommand.Execute(new AddNodeFromTemplateRequest(
            template,
            Viewport.Transform.ViewToWorld(e.GetPosition(this))));
        InvalidateVisual();
        e.Handled = true;
    }

    /// <summary>
    /// 释放 retained 绘制场景及 ViewModel 事件订阅。
    /// </summary>
    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        canvasSubscription.Dispose();
        if (observedCanvas is not null)
        {
            observedCanvas.Nodes.CollectionChanged -= OnNodesChanged;
            observedCanvas.Edges.CollectionChanged -= OnEdgesChanged;
            observedCanvas.PropertyChanged -= OnCanvasPropertyChanged;
        }

        UnsubscribeAllNodes();
        UnsubscribeAllEdges();

        foreach (var visual in nodeVisuals.Values.Concat(edgeVisuals.Values).ToArray())
        {
            sceneLayer.Children.Remove(visual);
            visual.Dispose();
        }

        nodeVisuals.Clear();
        edgeVisuals.Clear();
        Children.Remove(backgroundVisual);
        Children.Remove(sceneLayer);
        Viewport.Changed -= OnViewportChanged;
        retainedScene.Dispose();
    }

    /// <summary>
    /// 将性能采样用的背景帧计数与节点/连线绘制操作计数清零。
    /// </summary>
    public void ResetRenderFrameCount()
    {
        Interlocked.Exchange(ref renderFrameCount, 0);
        Interlocked.Exchange(ref sceneOperationRenderCount, 0);
    }

    internal void RecordSceneOperationRender()
    {
        Interlocked.Increment(ref sceneOperationRenderCount);
    }

    private sealed class CanvasBackgroundVisual : Control
    {
        private readonly NodeCanvas owner;

        public CanvasBackgroundVisual(NodeCanvas owner)
        {
            this.owner = owner;
        }

        public override void Render(DrawingContext context)
        {
            owner.RenderCanvasBackground(context);
        }
    }
}
