using Avalonia;
using FlowForge.App.ViewModels;
using FlowForge.Core.Nodes.DataSource;
using FlowForge.Core.Nodes.Llm;
using FlowForge.Core.Nodes.Transform;
using FlowForge.Core.Serialization;
using FluentAssertions;

namespace FlowForge.App.Tests.PropertyPanel;

public sealed class PropertyPanelViewModelTests
{
    [Fact]
    public void ConfigDescriptor_ReflectsFieldMetadataAndCreatesImmutableTypedConfig()
    {
        var descriptor = ConfigDescriptor.Create(typeof(TextDataSourceConfig));
        var field = descriptor.Fields.Single(item => item.PropertyName == nameof(TextDataSourceConfig.FilePath));
        var original = new TextDataSourceConfig("old.txt", "utf-8");

        var updated = descriptor.CreateUpdatedConfig(original, field.PropertyName, "new.txt");

        field.Label.Should().Be("文件路径");
        field.Editor.Should().Be("FilePicker");
        updated.Should().Be(new TextDataSourceConfig("new.txt", "utf-8"));
        original.Should().Be(new TextDataSourceConfig("old.txt", "utf-8"));
    }

    [Fact]
    public void PropertyPanel_SelectionSync_ExposesFieldsForSelectedNode()
    {
        var registry = NodeRegistry.CreateDefault();
        var canvas = new CanvasViewModel(registry);
        var node = registry.GetDefinition("core.transform.regex-extract")
            .Create(Guid.NewGuid(), new RegexExtractNodeConfig("word", 0));
        var nodeViewModel = new NodeViewModel(node, registry.GetDefinition(node.TypeId), new Point(0, 0));
        canvas.Nodes.Add(nodeViewModel);
        var panel = new PropertyPanelViewModel(canvas);

        canvas.SelectNodeCommand.Execute(new SelectNodeRequest(nodeViewModel.Id, SelectionGesture.Replace));

        panel.SelectedNode.Should().BeSameAs(nodeViewModel);
        panel.Fields.Select(field => field.PropertyName)
            .Should().Equal(nameof(RegexExtractNodeConfig.Pattern), nameof(RegexExtractNodeConfig.Group));
    }

    [Fact]
    public void PropertyPanel_EditProperty_UsesCommandHistoryForUndoAndRedo()
    {
        var registry = NodeRegistry.CreateDefault();
        var canvas = new CanvasViewModel(registry);
        var node = registry.GetDefinition("core.transform.text-concat")
            .Create(Guid.NewGuid(), new TextConcatNodeConfig("旧"));
        var nodeViewModel = new NodeViewModel(node, registry.GetDefinition(node.TypeId), new Point(0, 0));
        canvas.Nodes.Add(nodeViewModel);
        var panel = new PropertyPanelViewModel(canvas);
        panel.SetSelectedNode(nodeViewModel);

        panel.EditProperty(nameof(TextConcatNodeConfig.Separator), "新").Should().BeTrue();
        node.Config.Should().Be(new TextConcatNodeConfig("新"));

        canvas.CommandHistory.Undo();
        node.Config.Should().Be(new TextConcatNodeConfig("旧"));
        canvas.CommandHistory.Redo();
        node.Config.Should().Be(new TextConcatNodeConfig("新"));
    }

    [Fact]
    public void PropertyPanel_InvalidValue_LeavesConfigAndReportsError()
    {
        var registry = NodeRegistry.CreateDefault();
        var canvas = new CanvasViewModel(registry);
        var node = registry.GetDefinition("core.transform.regex-extract")
            .Create(Guid.NewGuid(), new RegexExtractNodeConfig("word", 0));
        var nodeViewModel = new NodeViewModel(node, registry.GetDefinition(node.TypeId), new Point(0, 0));
        canvas.Nodes.Add(nodeViewModel);
        var panel = new PropertyPanelViewModel(canvas);
        panel.SetSelectedNode(nodeViewModel);

        panel.EditProperty(nameof(RegexExtractNodeConfig.Group), "不是数字").Should().BeFalse();

        node.Config.Should().Be(new RegexExtractNodeConfig("word", 0));
        panel.ErrorMessage.Should().Contain("Group");
    }

    [Fact]
    public void PropertyPanel_UndoAfterSelectingAnotherNode_RestoresOriginalNodeOnly()
    {
        var registry = NodeRegistry.CreateDefault();
        var canvas = new CanvasViewModel(registry);
        var (nodeA, viewModelA) = CreateTextConcatNode(registry, canvas, "A旧");
        var (nodeB, viewModelB) = CreateTextConcatNode(registry, canvas, "B旧");
        var panel = new PropertyPanelViewModel(canvas);
        panel.SetSelectedNode(viewModelA);
        panel.EditProperty(nameof(TextConcatNodeConfig.Separator), "A新").Should().BeTrue();

        panel.SetSelectedNode(viewModelB);
        canvas.CommandHistory.Undo().Should().BeTrue();

        nodeA.Config.Should().Be(new TextConcatNodeConfig("A旧"));
        nodeB.Config.Should().Be(new TextConcatNodeConfig("B旧"));

        canvas.CommandHistory.Redo().Should().BeTrue();

        nodeA.Config.Should().Be(new TextConcatNodeConfig("A新"));
        nodeB.Config.Should().Be(new TextConcatNodeConfig("B旧"));
    }

    [Fact]
    public void PropertyPanel_UndoAfterClearingSelection_RestoresEditedNodeWithoutThrowing()
    {
        var registry = NodeRegistry.CreateDefault();
        var canvas = new CanvasViewModel(registry);
        var (node, viewModel) = CreateTextConcatNode(registry, canvas, "旧");
        var panel = new PropertyPanelViewModel(canvas);
        panel.SetSelectedNode(viewModel);
        panel.EditProperty(nameof(TextConcatNodeConfig.Separator), "新").Should().BeTrue();

        panel.SetSelectedNode(null);
        var undo = () => canvas.CommandHistory.Undo();

        undo.Should().NotThrow();
        node.Config.Should().Be(new TextConcatNodeConfig("旧"));
    }

    [Fact]
    public async Task PropertyPanel_SelectionChangesWhileSecretIsSaving_WritesReferenceToOriginalNodeAsync()
    {
        var registry = NodeRegistry.CreateDefault();
        var canvas = new CanvasViewModel(registry);
        var nodeA = registry.GetDefinition("core.llm.openai").Create(Guid.NewGuid(), new OpenAiLlmNodeConfig());
        var nodeB = registry.GetDefinition("core.llm.openai").Create(Guid.NewGuid(), new OpenAiLlmNodeConfig());
        var viewModelA = new NodeViewModel(nodeA, registry.GetDefinition(nodeA.TypeId), new Point(0, 0));
        var viewModelB = new NodeViewModel(nodeB, registry.GetDefinition(nodeB.TypeId), new Point(300, 0));
        canvas.Nodes.Add(viewModelA);
        canvas.Nodes.Add(viewModelB);
        var secretStore = new BlockingSecretStore();
        var panel = new PropertyPanelViewModel(canvas, secretStore: secretStore);
        panel.SetSelectedNode(viewModelA);
        var passwordField = panel.Fields.Single(field => field.IsPassword);

        var commit = passwordField.CommitAsync("sk-test", TestContext.Current.CancellationToken);
        panel.SetSelectedNode(viewModelB);
        secretStore.Release();

        (await commit).Should().BeTrue();
        ((OpenAiLlmNodeConfig)nodeA.Config).ApiKeySecretId.Should().Be($"secret:{nodeA.Id:N}:ApiKeySecretId");
        ((OpenAiLlmNodeConfig)nodeB.Config).ApiKeySecretId.Should().BeEmpty();
        secretStore.LastSecretId.Should().Be($"secret:{nodeA.Id:N}:ApiKeySecretId");
    }

    private static (FlowForge.Core.Abstractions.INode Node, NodeViewModel ViewModel) CreateTextConcatNode(
        NodeRegistry registry,
        CanvasViewModel canvas,
        string separator)
    {
        var node = registry.GetDefinition("core.transform.text-concat")
            .Create(Guid.NewGuid(), new TextConcatNodeConfig(separator));
        var viewModel = new NodeViewModel(node, registry.GetDefinition(node.TypeId), new Point(0, 0));
        canvas.Nodes.Add(viewModel);
        return (node, viewModel);
    }

    private sealed class BlockingSecretStore : FlowForge.Core.Abstractions.ISecretStore
    {
        private readonly TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string? LastSecretId { get; private set; }

        public void Release()
        {
            gate.SetResult();
        }

        public ValueTask<string?> GetSecretAsync(string secretId, CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult<string?>(null);
        }

        public async ValueTask SetSecretAsync(string secretId, string secretValue, CancellationToken cancellationToken = default)
        {
            LastSecretId = secretId;
            await gate.Task.WaitAsync(cancellationToken);
        }

        public ValueTask<bool> DeleteSecretAsync(string secretId, CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult(false);
        }
    }
}
