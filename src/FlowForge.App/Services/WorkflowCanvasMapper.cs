using System.Text.Json;
using FlowForge.App.ViewModels;
using FlowForge.Core.Abstractions;
using FlowForge.Core.Graph;
using FlowForge.Core.Nodes.Sink;
using FlowForge.Core.Serialization;

namespace FlowForge.App.Services;

/// <summary>统一画布、持久化文档与执行图的转换，只有正式连线参与保存和运行。</summary>
internal static class WorkflowCanvasMapper
{
    internal static (NodeViewModel[] Nodes, EdgeViewModel[] Edges) Load(
        WorkflowOpenResult opened,
        NodeRegistry registry)
    {
        var document = WorkflowFiles.ResolvePaths(opened);
        var workflow = WorkflowSerializer.CreateWorkflow(document, registry);
        var positions = document.Nodes.ToDictionary(node => node.Id, node => node.Position);
        var nodes = workflow.Nodes.Select(node =>
        {
            var position = positions[node.Id];
            return new NodeViewModel(node, registry.GetDefinition(node.TypeId), position.X, position.Y);
        }).ToArray();
        var byId = nodes.ToDictionary(node => node.Id);
        var edges = workflow.Edges.Select(edge => new EdgeViewModel(
            edge.Id,
            byId[edge.SourceNodeId].Outputs.Single(port => port.Id == edge.SourcePortId),
            byId[edge.TargetNodeId].Inputs.Single(port => port.Id == edge.TargetPortId))).ToArray();
        return (nodes, edges);
    }

    internal static WorkflowDocument Save(CanvasViewModel canvas, WorkflowMetadata metadata)
    {
        var positions = canvas.Nodes.ToDictionary(
            node => node.Id,
            node => new WorkflowNodePosition(node.Position.X, node.Position.Y));
        return WorkflowSerializer.CreateDocument(CreateWorkflow(canvas), positions, metadata);
    }

    internal static Workflow CreateWorkflow(CanvasViewModel canvas, TextWriter? runOutput = null)
    {
        var workflow = new Workflow();
        foreach (var node in canvas.Nodes)
        {
            workflow.AddNode(runOutput is null ? node.Node : CreateRunNode(node, runOutput));
        }

        foreach (var edge in canvas.Edges)
        {
            if (edge.Target is { } target)
            {
                workflow.AddEdge(new WorkflowEdge(edge.Id, edge.Source.Node.Id, edge.Source.Id, target.Node.Id, target.Id));
            }
        }

        return workflow;
    }

    private static INode CreateRunNode(NodeViewModel node, TextWriter output)
    {
        // 运行使用独立节点实例和启动时的配置，后续编辑不会替换运行中节点的 Config。
        if (node.Node is ConsoleSinkNode && node.Config is ConsoleSinkNodeConfig console)
        {
            return new ConsoleSinkNode(node.Id, console, output);
        }

        var definition = node.Definition
            ?? throw new InvalidOperationException($"节点“{node.Title}”尚未注册，无法运行。");
        if (definition.ConfigType == typeof(INodeConfig))
        {
            // 兼容只注册了 JSON 工厂的旧插件。
            var config = JsonSerializer.SerializeToElement(node.Config, node.Config.GetType(), WorkflowJsonSerializerOptions.Default);
            return definition.Create(node.Id, config);
        }

        return definition.Create(node.Id, node.Config);
    }
}
