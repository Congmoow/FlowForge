using System.Text.Json;
using FluentAssertions;
using FlowForge.Core.Graph;
using FlowForge.Core.Nodes.DataSource;
using FlowForge.Core.Nodes.Sink;
using FlowForge.Core.Serialization;

namespace FlowForge.Core.Tests.Serialization;

public sealed class WorkflowSerializerTests
{
    [Fact]
    public async Task SaveAndLoadAsync_WorkflowDocument_RoundTripsSchemaDataAsync()
    {
        using var stream = new MemoryStream();
        using var config = JsonDocument.Parse("{\"filePath\":\"input.txt\",\"encoding\":\"utf-8\"}");
        var document = new WorkflowDocument(
            new WorkflowMetadata("示例", DateTimeOffset.UnixEpoch, "0.1.0"),
            [new WorkflowNodeDocument(Guid.NewGuid(), "core.datasource.text", new WorkflowNodePosition(20, 30), config.RootElement.Clone())],
            []);

        await WorkflowSerializer.SaveAsync(document, stream, CancellationToken.None);
        stream.Position = 0;
        var loaded = await WorkflowSerializer.LoadAsync(stream, CancellationToken.None);

        loaded.SchemaVersion.Should().Be(document.SchemaVersion);
        loaded.Metadata.Should().Be(document.Metadata);
        loaded.Nodes.Should().ContainSingle();
        loaded.Nodes[0].Id.Should().Be(document.Nodes[0].Id);
        loaded.Nodes[0].TypeId.Should().Be(document.Nodes[0].TypeId);
        loaded.Nodes[0].Position.Should().Be(document.Nodes[0].Position);
        loaded.Nodes[0].Config.GetRawText().Should().Be(document.Nodes[0].Config.GetRawText());
        loaded.Edges.Should().BeEmpty();
    }

    [Fact]
    public void CreateWorkflow_RegisteredNodesAndEdge_RebuildsDomainGraph()
    {
        var source = new TextDataSourceNode(Guid.NewGuid(), new TextDataSourceConfig("input.txt"));
        var sink = new ConsoleSinkNode(Guid.NewGuid(), new ConsoleSinkNodeConfig());
        var workflow = new Workflow();
        workflow.AddNode(source);
        workflow.AddNode(sink);
        workflow.AddEdge(new WorkflowEdge(Guid.NewGuid(), source.Id, source.ContentOutput.Id, sink.Id, sink.ValueInput.Id));
        var document = WorkflowSerializer.CreateDocument(
            workflow,
            new Dictionary<Guid, WorkflowNodePosition>
            {
                [source.Id] = new(10, 20),
                [sink.Id] = new(30, 40),
            },
            new WorkflowMetadata("示例", DateTimeOffset.UnixEpoch, "0.1.0"));
        var registry = CreateRegistry();

        var rebuilt = WorkflowSerializer.CreateWorkflow(document, registry);

        rebuilt.Nodes.Should().HaveCount(2);
        rebuilt.Edges.Should().ContainSingle().Which.Should().BeEquivalentTo(workflow.Edges[0]);
        rebuilt.Nodes.Should().ContainSingle(node => node.Id == source.Id && node is TextDataSourceNode);
        rebuilt.Nodes.Should().ContainSingle(node => node.Id == sink.Id && node is ConsoleSinkNode);
    }

    [Fact]
    public void CreateWorkflow_UnsupportedSchemaVersion_Throws()
    {
        using var config = JsonDocument.Parse("{}");
        var document = new WorkflowDocument(
            new WorkflowMetadata("示例", DateTimeOffset.UnixEpoch, "0.1.0"),
            [new WorkflowNodeDocument(Guid.NewGuid(), "core.datasource.text", new WorkflowNodePosition(0, 0), config.RootElement.Clone())],
            [],
            SchemaVersion: 2);

        var action = () => WorkflowSerializer.CreateWorkflow(document, CreateRegistry());

        action.Should().Throw<NotSupportedException>();
    }

    [Fact]
    public async Task LoadAsync_MissingSchemaVersion_MigratesFromV0ToV1Async()
    {
        const string v0Json = """
            {
              "metadata": { "name": "旧版工作流", "createdAt": "2026-07-01T00:00:00Z", "flowForgeVersion": "0.0.1" },
              "nodes": [
                {
                  "id": "11111111-1111-1111-1111-111111111111",
                  "typeId": "core.datasource.text",
                  "position": { "x": 12, "y": 34 },
                  "config": { "filePath": "input.txt", "encoding": "utf-8" }
                }
              ],
              "edges": []
            }
            """;
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(v0Json));

        var loaded = await WorkflowSerializer.LoadAsync(stream, CancellationToken.None);
        var workflow = WorkflowSerializer.CreateWorkflow(loaded, CreateRegistry());

        loaded.SchemaVersion.Should().Be(1);
        loaded.Metadata.Name.Should().Be("旧版工作流");
        workflow.Nodes.Should().ContainSingle();
    }

    [Fact]
    public async Task LoadAsync_MissingSchemaVersionWithoutV0Migration_ThrowsNotSupportedAsync()
    {
        const string v0Json = """
            {
              "metadata": { "name": "旧版", "createdAt": "2026-07-01T00:00:00Z", "flowForgeVersion": "0.0.1" },
              "nodes": [],
              "edges": []
            }
            """;
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(v0Json));

        var action = () => WorkflowSerializer.LoadAsync(stream, new WorkflowMigrator([]), CancellationToken.None);

        await action.Should().ThrowAsync<NotSupportedException>();
    }

    [Theory]
    [InlineData(2)]
    [InlineData(-1)]
    public async Task LoadAsync_UnsupportedSchemaVersion_ThrowsNotSupportedAsync(int schemaVersion)
    {
        var json = $$"""
            {
              "schemaVersion": {{schemaVersion}},
              "metadata": { "name": "未来版", "createdAt": "2026-07-01T00:00:00Z", "flowForgeVersion": "0.2.0" },
              "nodes": [],
              "edges": []
            }
            """;
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json));

        var action = () => WorkflowSerializer.LoadAsync(stream, CancellationToken.None);

        await action.Should().ThrowAsync<NotSupportedException>();
    }

    [Theory]
    [InlineData("{\"schemaVersion\":\"1\",\"metadata\":{\"name\":\"x\",\"createdAt\":\"2026-07-01T00:00:00Z\",\"flowForgeVersion\":\"0.1.0\"},\"nodes\":[],\"edges\":[]}")]
    [InlineData("[]")]
    [InlineData("null")]
    public async Task LoadAsync_InvalidSchemaVersionOrRootShape_ThrowsJsonExceptionAsync(string json)
    {
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json));

        var action = () => WorkflowSerializer.LoadAsync(stream, CancellationToken.None);

        await action.Should().ThrowAsync<JsonException>();
    }

    [Fact]
    public void CreateDocument_MissingNodePosition_ThrowsInvalidOperationException()
    {
        var source = new TextDataSourceNode(Guid.NewGuid(), new TextDataSourceConfig("input.txt"));
        var workflow = new Workflow();
        workflow.AddNode(source);

        var action = () => WorkflowSerializer.CreateDocument(
            workflow,
            new Dictionary<Guid, WorkflowNodePosition>(),
            new WorkflowMetadata("示例", DateTimeOffset.UnixEpoch, "0.1.0"));

        action.Should().Throw<InvalidOperationException>();
    }

    private static NodeRegistry CreateRegistry()
    {
        var registry = new NodeRegistry();
        registry.Register("core.datasource.text", static (id, config) => new TextDataSourceNode(id, config.Deserialize<TextDataSourceConfig>(WorkflowJsonSerializerOptions.Default)!));
        registry.Register("core.sink.console", static (id, config) => new ConsoleSinkNode(id, config.Deserialize<ConsoleSinkNodeConfig>(WorkflowJsonSerializerOptions.Default)!));
        return registry;
    }
}
