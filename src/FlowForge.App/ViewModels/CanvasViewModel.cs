using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Input;
using Avalonia;
using AddEdgeCommand = FlowForge.App.Commands.AddEdgeCommand;
using AddNodeCommand = FlowForge.App.Commands.AddNodeCommand;
using CommandHistory = FlowForge.App.Commands.CommandHistory;
using CompositeCommand = FlowForge.App.Commands.CompositeCommand;
using MoveNodeEditCommand = FlowForge.App.Commands.MoveNodeEditCommand;
using RemoveEdgeCommand = FlowForge.App.Commands.RemoveEdgeCommand;
using RemoveNodeCommand = FlowForge.App.Commands.RemoveNodeCommand;
using FlowForge.Core.Serialization;
using ReactiveUI;
using ReactiveUI.SourceGenerators;

namespace FlowForge.App.ViewModels;

/// <summary>
/// 画布 ViewModel，管理节点集合与画布级命令。
/// </summary>
public sealed partial class CanvasViewModel : ReactiveObject
{
    private readonly CommandHistory _commandHistory;
    private readonly NodeRegistry _registry;
    private readonly CanvasItems<NodeViewModel> nodes = [];
    private readonly CanvasItems<EdgeViewModel> edges = [];

    /// <summary>
    /// 初始化画布 ViewModel。
    /// </summary>
    public CanvasViewModel(CommandHistory? commandHistory = null, NodeRegistry? registry = null)
    {
        _commandHistory = commandHistory ?? new CommandHistory();
        _registry = registry ?? NodeRegistry.CreateDefault();
        MoveNodeCommand = ReactiveCommand.Create<MoveNodeRequest>(MoveNode);
        MoveSelectedNodesCommand = ReactiveCommand.Create<Vector>(MoveSelectedNodes);
        SelectNodeCommand = ReactiveCommand.Create<SelectNodeRequest>(SelectNode);
        SelectEdgeCommand = ReactiveCommand.Create<Guid>(SelectEdge);
        ClearSelectionCommand = ReactiveCommand.Create(ClearSelection);
        AddNodeFromTemplateCommand = ReactiveCommand.Create<AddNodeFromTemplateRequest>(AddNodeFromTemplate);
        DeleteNodeCommand = ReactiveCommand.Create<Guid>(DeleteNode);
        DeleteEdgeCommand = ReactiveCommand.Create<Guid>(DeleteEdge);
        DeleteSelectionCommand = ReactiveCommand.Create(DeleteSelection);
        BeginEdgeDragCommand = ReactiveCommand.Create<BeginEdgeDragRequest>(BeginEdgeDrag);
        UpdateEdgeDragCommand = ReactiveCommand.Create<Point>(UpdateEdgeDrag);
        PreviewEdgeTargetCommand = ReactiveCommand.Create<PortViewModel?>(PreviewEdgeTarget);
        CompleteEdgeDragCommand = ReactiveCommand.Create<PortViewModel>(CompleteEdgeDrag);
        CancelEdgeDragCommand = ReactiveCommand.Create(CancelEdgeDrag);
    }

    /// <summary>
    /// 使用指定节点目录初始化画布 ViewModel。
    /// </summary>
    /// <param name="registry">提供节点创建能力的目录。</param>
    /// <param name="commandHistory">可选的共享命令历史。</param>
    public CanvasViewModel(NodeRegistry registry, CommandHistory? commandHistory = null)
        : this(commandHistory, registry)
    {
    }

    /// <summary>
    /// 当前画布上的节点集合。
    /// </summary>
    public ObservableCollection<NodeViewModel> Nodes => nodes;

    /// <summary>
    /// 当前画布上的连线集合。
    /// </summary>
    public ObservableCollection<EdgeViewModel> Edges => edges;

    /// <summary>
    /// 当前属性面板使用的主选中节点。
    /// </summary>
    [Reactive]
    public partial NodeViewModel? SelectedNode { get; private set; }

    /// <summary>
    /// 当前选中的连线。
    /// </summary>
    [Reactive]
    public partial EdgeViewModel? SelectedEdge { get; private set; }

    /// <summary>
    /// 当前是否存在已选中的节点或连线。
    /// </summary>
    public bool HasSelection => Nodes.Any(candidate => candidate.IsSelected)
        || Edges.Any(candidate => candidate.IsSelected);

    /// <summary>
    /// 当前拖拽中的草稿连线。
    /// </summary>
    [Reactive]
    public partial EdgeViewModel? DraftEdge { get; private set; }

    /// <summary>
    /// 当前预览的目标端口。
    /// </summary>
    [Reactive]
    public partial PortViewModel? PreviewTargetPort { get; private set; }

    /// <summary>
    /// 当前连线目标兼容状态。
    /// </summary>
    [Reactive]
    public partial ConnectionPreviewState ConnectionPreviewState { get; private set; }

    /// <summary>
    /// 按位移移动节点的命令。
    /// </summary>
    public ICommand MoveNodeCommand { get; }

    /// <summary>
    /// 移动所有已选节点的命令。
    /// </summary>
    public ICommand MoveSelectedNodesCommand { get; }

    /// <summary>
    /// 选择节点的命令。
    /// </summary>
    public ICommand SelectNodeCommand { get; }

    /// <summary>
    /// 选择连线的命令。
    /// </summary>
    public ICommand SelectEdgeCommand { get; }

    /// <summary>
    /// 清空节点和连线选择的命令。
    /// </summary>
    public ICommand ClearSelectionCommand { get; }

    /// <summary>
    /// 从节点模板创建节点的命令。
    /// </summary>
    public ICommand AddNodeFromTemplateCommand { get; }

    /// <summary>
    /// 删除指定节点及其关联连线的命令。
    /// </summary>
    public ICommand DeleteNodeCommand { get; }

    /// <summary>
    /// 删除指定连线的命令。
    /// </summary>
    public ICommand DeleteEdgeCommand { get; }

    /// <summary>
    /// 删除当前选中节点和连线的命令。
    /// </summary>
    public ICommand DeleteSelectionCommand { get; }

    /// <summary>
    /// 开始从输出端口拖拽连线的命令。
    /// </summary>
    public ICommand BeginEdgeDragCommand { get; }

    /// <summary>
    /// 更新草稿连线终点的命令。
    /// </summary>
    public ICommand UpdateEdgeDragCommand { get; }

    /// <summary>
    /// 预览当前悬停端口兼容性的命令。
    /// </summary>
    public ICommand PreviewEdgeTargetCommand { get; }

    /// <summary>
    /// 完成端口连线拖拽的命令。
    /// </summary>
    public ICommand CompleteEdgeDragCommand { get; }

    /// <summary>
    /// 取消端口连线拖拽的命令。
    /// </summary>
    public ICommand CancelEdgeDragCommand { get; }

    /// <summary>获取画布编辑命令历史。</summary>
    public CommandHistory CommandHistory => _commandHistory;

    /// <summary>
    /// 原子替换画布中的节点和连线集合。
    /// </summary>
    /// <param name="nodes">已经完成校验的新节点集合。</param>
    /// <param name="edges">已经完成校验的新连线集合。</param>
    public void ReplaceContents(IEnumerable<NodeViewModel> nodes, IEnumerable<EdgeViewModel> edges)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(edges);

        var nodeSnapshot = nodes.ToArray();
        var edgeSnapshot = edges.ToArray();
        CancelEdgeDrag();
        SelectedNode = null;
        SelectedEdge = null;
        this.nodes.ReplaceAll(nodeSnapshot);
        this.edges.ReplaceAll(edgeSnapshot);
        this.RaisePropertyChanged(nameof(HasSelection));
    }

    private sealed class CanvasItems<T> : ObservableCollection<T>
    {
        // 批量打开文档只通知一次 Reset，避免每添加一个节点都重建整张图。
        internal void ReplaceAll(T[] items)
        {
            CheckReentrancy();
            Items.Clear();
            foreach (var item in items)
            {
                Items.Add(item);
            }

            OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
            OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        }
    }

    /// <summary>
    /// 将已完成的一次节点拖动写入命令历史。
    /// </summary>
    /// <param name="originalPositions">拖动开始时按节点记录的位置。</param>
    public void CommitNodeMove(IReadOnlyDictionary<NodeViewModel, Point> originalPositions)
    {
        ArgumentNullException.ThrowIfNull(originalPositions);
        var commands = originalPositions
            .Where(pair => pair.Key.Position != pair.Value)
            .Select(pair => (FlowForge.App.Commands.ICommand)new MoveNodeEditCommand(pair.Key, pair.Value, pair.Key.Position))
            .ToArray();
        if (commands.Length == 1)
        {
            _commandHistory.Execute(commands[0]);
        }
        else if (commands.Length > 1)
        {
            _commandHistory.Execute(new CompositeCommand(commands));
        }
    }

    private void MoveNode(MoveNodeRequest request)
    {
        var node = Nodes.FirstOrDefault(candidate => candidate.Id == request.NodeId);
        if (node is null)
        {
            return;
        }

        node.Position += request.Delta;
    }

    private void MoveSelectedNodes(Vector delta)
    {
        foreach (var node in Nodes.Where(candidate => candidate.IsSelected))
        {
            node.Position += delta;
        }
    }

    private void SelectNode(SelectNodeRequest request)
    {
        var node = Nodes.FirstOrDefault(candidate => candidate.Id == request.NodeId);
        if (node is null)
        {
            return;
        }

        ClearEdgeSelection();
        switch (request.Gesture)
        {
            case SelectionGesture.Replace:
                ClearNodeSelection();
                node.IsSelected = true;
                break;
            case SelectionGesture.Add:
                node.IsSelected = true;
                break;
            case SelectionGesture.Toggle:
                node.IsSelected = !node.IsSelected;
                break;
        }

        SyncSelection();
    }

    private void SelectEdge(Guid edgeId)
    {
        var edge = Edges.FirstOrDefault(candidate => candidate.Id == edgeId);
        if (edge is null)
        {
            return;
        }

        ClearNodeSelection();
        ClearEdgeSelection();
        edge.IsSelected = true;
        SyncSelection();
    }

    private void ClearSelection()
    {
        ClearNodeSelection();
        ClearEdgeSelection();
        SyncSelection();
    }

    internal void SyncSelection()
    {
        SelectedNode = Nodes.FirstOrDefault(candidate => candidate.IsSelected);
        SelectedEdge = Edges.FirstOrDefault(candidate => candidate.IsSelected);
        this.RaisePropertyChanged(nameof(HasSelection));
    }

    private void ClearNodeSelection()
    {
        foreach (var node in Nodes)
        {
            node.IsSelected = false;
        }
    }

    private void ClearEdgeSelection()
    {
        foreach (var edge in Edges)
        {
            edge.IsSelected = false;
        }
    }

    private void AddNodeFromTemplate(AddNodeFromTemplateRequest request)
    {
        NodeViewModel node;
        if (_registry.TryGetDefinition(request.Template.TypeId, out var definition)
            && definition is not null)
        {
            var model = definition.Create(Guid.NewGuid());
            node = new NodeViewModel(model, definition, request.Position.X, request.Position.Y);
        }
        else
        {
            node = new NodeViewModel(
                Guid.NewGuid(),
                request.Template.TypeId,
                request.Template.Title,
                request.Position.X,
                request.Position.Y);

            for (var index = 0; index < request.Template.Inputs.Count; index++)
            {
                var input = request.Template.Inputs[index];
                node.Inputs.Add(new PortViewModel(node, input.Id, input.DisplayName, input.Direction, input.DataType, index));
            }

            for (var index = 0; index < request.Template.Outputs.Count; index++)
            {
                var output = request.Template.Outputs[index];
                node.Outputs.Add(new PortViewModel(node, output.Id, output.DisplayName, output.Direction, output.DataType, index));
            }
        }

        _commandHistory.Execute(new AddNodeCommand(this, node));
    }

    private void DeleteNode(Guid nodeId)
    {
        var node = Nodes.FirstOrDefault(candidate => candidate.Id == nodeId);
        if (node is null)
        {
            return;
        }

        _commandHistory.Execute(new RemoveNodeCommand(this, node));
    }

    private void DeleteEdge(Guid edgeId)
    {
        var edge = Edges.FirstOrDefault(candidate => candidate.Id == edgeId);
        if (edge is null)
        {
            return;
        }

        _commandHistory.Execute(new RemoveEdgeCommand(this, edge));
    }

    private void DeleteSelection()
    {
        var selectedNodes = Nodes.Where(candidate => candidate.IsSelected).ToArray();
        var selectedNodeSet = new HashSet<NodeViewModel>(selectedNodes);
        var commands = new List<FlowForge.App.Commands.ICommand>(selectedNodes.Length);
        foreach (var node in selectedNodes)
        {
            commands.Add(new RemoveNodeCommand(this, node));
        }

        // 已随所选节点一并移除的关联边不再重复构造 RemoveEdgeCommand。
        foreach (var edge in Edges.Where(candidate =>
            candidate.IsSelected
            && !selectedNodeSet.Contains(candidate.Source.Node)
            && (candidate.Target is null || !selectedNodeSet.Contains(candidate.Target.Node))))
        {
            commands.Add(new RemoveEdgeCommand(this, edge));
        }

        if (commands.Count == 1)
        {
            _commandHistory.Execute(commands[0]);
        }
        else if (commands.Count > 1)
        {
            _commandHistory.Execute(new CompositeCommand(commands));
        }
    }

    private void BeginEdgeDrag(BeginEdgeDragRequest request)
    {
        if (request.Source.Direction != PortDirection.Output)
        {
            return;
        }

        DraftEdge = EdgeViewModel.CreateDraft(request.Source, request.CurrentPoint);
    }

    private void UpdateEdgeDrag(Point currentPoint)
    {
        if (DraftEdge is null)
        {
            return;
        }

        DraftEdge.DraftEndPoint = currentPoint;
    }

    private void CompleteEdgeDrag(PortViewModel target)
    {
        if (DraftEdge is null || !DraftEdge.Source.CanConnectTo(target) || HasIncomingEdge(target))
        {
            ClearDraftEdge();
            return;
        }

        var edge = new EdgeViewModel(Guid.NewGuid(), DraftEdge.Source, target);
        ClearDraftEdge();
        _commandHistory.Execute(new AddEdgeCommand(this, edge));
    }

    private void CancelEdgeDrag()
    {
        ClearDraftEdge();
    }

    private void PreviewEdgeTarget(PortViewModel? target)
    {
        PreviewTargetPort = target;

        if (DraftEdge is null || target is null || target.Direction != PortDirection.Input)
        {
            ConnectionPreviewState = ConnectionPreviewState.None;
            return;
        }

        ConnectionPreviewState = DraftEdge.Source.CanConnectTo(target) && !HasIncomingEdge(target)
            ? ConnectionPreviewState.Compatible
            : ConnectionPreviewState.Incompatible;
    }

    private void ClearDraftEdge()
    {
        DraftEdge = null;
        PreviewTargetPort = null;
        ConnectionPreviewState = ConnectionPreviewState.None;
    }

    private bool HasIncomingEdge(PortViewModel target)
    {
        return Edges.Any(edge => edge.Target == target);
    }
}

/// <summary>
/// 移动节点命令的参数。
/// </summary>
/// <param name="NodeId">要移动的节点标识。</param>
/// <param name="Delta">本次移动位移。</param>
public sealed record MoveNodeRequest(Guid NodeId, Vector Delta);

/// <summary>
/// 选择节点命令的参数。
/// </summary>
/// <param name="NodeId">要选择的节点标识。</param>
/// <param name="Gesture">选择手势。</param>
public sealed record SelectNodeRequest(Guid NodeId, SelectionGesture Gesture);

/// <summary>
/// 从模板创建节点命令的参数。
/// </summary>
/// <param name="Template">节点模板。</param>
/// <param name="Position">投放位置。</param>
public sealed record AddNodeFromTemplateRequest(NodeTemplateViewModel Template, Point Position);

/// <summary>
/// 开始拖拽连线命令的参数。
/// </summary>
/// <param name="Source">输出端源端口。</param>
/// <param name="CurrentPoint">当前指针位置。</param>
public sealed record BeginEdgeDragRequest(PortViewModel Source, Point CurrentPoint);
