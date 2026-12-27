using System.Text.Json;
using System.Reactive.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using FlowForge.App.Controls;
using FlowForge.App.Services;
using FlowForge.App.ViewModels;
using FlowForge.Core.Abstractions;
using FlowForge.Core.Nodes.DataSource;
using FlowForge.Core.Nodes.Llm;
using FlowForge.Core.Nodes.Sink;
using FlowForge.Core.Nodes.Transform;
using FlowForge.Core.Serialization;
using FluentAssertions;

namespace FlowForge.App.Tests.PropertyPanel;

public sealed class ConfigEditorTests
{
    [Fact]
    public async Task FilePickerEditor_WriterNode_UsesOutputDialogForNewDestination()
    {
        var definition = NodeRegistry.CreateDefault().GetDefinition("core.sink.file-writer");
        var node = new NodeViewModel(definition.Create(Guid.NewGuid()), definition, default(Point));
        var picker = new FakeFilePickerService { SelectedPath = "source.txt", OutputPath = "destination.txt" };
        using var panel = new PropertyPanelViewModel(null, filePickerService: picker);
        panel.SetSelectedNode(node);

        var selected = await panel.Fields.Single(item => item.Editor == "FilePicker")
            .PickFileAsync(TestContext.Current.CancellationToken);

        selected.Should().BeTrue();
        node.Config.Should().Be(new FileWriterSinkNodeConfig("destination.txt"));
    }

    [Fact]
    public async Task SaveCommand_FileSelectionInProgress_IncludesCommittedValue()
    {
        var registry = NodeRegistry.CreateDefault();
        var definition = registry.GetDefinition("core.datasource.text");
        var files = new FakeWorkflowFileService { SavedPath = "copy.ffw" };
        var picker = new PendingFilePicker();
        using var editor = new MainWindowViewModel(new NoOpWorkflowRunner(), files, registry, filePickerService: picker);
        var node = new NodeViewModel(definition.Create(Guid.NewGuid()), definition, default(Point));
        editor.Canvas.Nodes.Add(node);
        editor.PropertyPanel.SetSelectedNode(node);
        var pending = editor.PropertyPanel.Fields.Single(item => item.Editor == "FilePicker")
            .PickFileAsync(TestContext.Current.CancellationToken);
        var save = editor.SaveCommand.Execute().ToTask();

        save.IsCompleted.Should().BeFalse();
        files.Written.Should().BeNull();
        picker.Picked.SetResult("current.txt");
        await pending;
        await save;

        files.Written!.Nodes.Single().Config.GetProperty("filePath").GetString().Should().Be("current.txt");
        editor.HasChanges.Should().BeFalse();
        editor.PropertyPanel.HasPendingEdits.Should().BeFalse();
    }

    [Fact]
    public void BuiltInConfigs_DeclareAllSixSupportedEditorKinds()
    {
        var editorKinds = NodeRegistry.CreateDefault()
            .Definitions
            .SelectMany(definition => ConfigDescriptor.Create(definition.ConfigType).Fields)
            .Select(field => field.Editor)
            .ToHashSet(StringComparer.Ordinal);

        editorKinds.Should().BeEquivalentTo(
            "TextBox",
            "NumericUpDown",
            "ComboBox",
            "FilePicker",
            "MultilineText",
            "Password");
        ConfigFieldEditor.SupportedEditors.Should().BeEquivalentTo(editorKinds);
    }

    [Fact]
    public async Task FilePickerEditor_UsesPickerResultAndCreatesNewConfig()
    {
        var registry = NodeRegistry.CreateDefault();
        var node = registry.GetDefinition("core.datasource.text")
            .Create(Guid.NewGuid(), new TextDataSourceConfig("old.txt"));
        var canvas = new CanvasViewModel(registry);
        var viewModel = new NodeViewModel(node, registry.GetDefinition(node.TypeId), new Point(0, 0));
        canvas.Nodes.Add(viewModel);
        var picker = new FakeFilePickerService { SelectedPath = "new.txt" };
        var panel = new PropertyPanelViewModel(canvas, filePickerService: picker);
        panel.SetSelectedNode(viewModel);

        await panel.PickFileAsync(nameof(TextDataSourceConfig.FilePath), TestContext.Current.CancellationToken);

        node.Config.Should().Be(new TextDataSourceConfig("new.txt"));
    }

    [Fact]
    public void TextBoxEditor_TracksConfigUndoAndRedoValues()
    {
        var registry = NodeRegistry.CreateDefault();
        var node = registry.GetDefinition("core.transform.text-concat")
            .Create(Guid.NewGuid(), new TextConcatNodeConfig("旧"));
        var canvas = new CanvasViewModel(registry);
        var viewModel = new NodeViewModel(node, registry.GetDefinition(node.TypeId), new Point(0, 0));
        canvas.Nodes.Add(viewModel);
        var panel = new PropertyPanelViewModel(canvas);
        panel.SetSelectedNode(viewModel);
        var field = panel.Fields.Single(item => item.PropertyName == nameof(TextConcatNodeConfig.Separator));
        var editor = new ConfigFieldEditor { Field = field };
        var textBox = editor.Content.Should().BeOfType<TextBox>().Subject;

        textBox.Text.Should().Be("旧");
        panel.EditProperty(nameof(TextConcatNodeConfig.Separator), "新").Should().BeTrue();
        textBox.Text.Should().Be("新");

        canvas.CommandHistory.Undo();
        textBox.Text.Should().Be("旧");
        canvas.CommandHistory.Redo();
        textBox.Text.Should().Be("新");
    }

    [Fact]
    public async Task PasswordEditor_StoresSecretReferenceWithoutLeakingPlaintext()
    {
        var secrets = new InMemorySecretStore();
        var registry = NodeRegistry.CreateDefault();
        var node = registry.GetDefinition("core.llm.openai")
            .Create(Guid.NewGuid(), new OpenAiLlmNodeConfig());
        var canvas = new CanvasViewModel(registry);
        var viewModel = new NodeViewModel(node, registry.GetDefinition(node.TypeId), new Point(0, 0));
        canvas.Nodes.Add(viewModel);
        var panel = new PropertyPanelViewModel(canvas, secretStore: secrets);
        panel.SetSelectedNode(viewModel);

        await panel.EditPropertyAsync(nameof(OpenAiLlmNodeConfig.ApiKeySecretId), "plain-api-key", TestContext.Current.CancellationToken);

        var config = node.Config.Should().BeOfType<OpenAiLlmNodeConfig>().Subject;
        config.ApiKeySecretId.Should().NotBe("plain-api-key");
        config.ApiKeySecretId.Should().StartWith("secret:");
        secrets.Values[config.ApiKeySecretId].Should().Be("plain-api-key");
        panel.Fields.Single(field => field.PropertyName == nameof(OpenAiLlmNodeConfig.ApiKeySecretId))
            .Value.Should().BeNull();
        JsonSerializer.Serialize(config, WorkflowJsonSerializerOptions.Default)
            .Should().NotContain("plain-api-key");

        canvas.CommandHistory.Undo();
        node.Config.Should().Be(new OpenAiLlmNodeConfig());
        canvas.CommandHistory.Redo();
        node.Config.Should().Be(config);
    }

    [Fact]
    public async Task PasswordEditor_WhenSecretStoreFails_LeavesConfigUntouched()
    {
        var registry = NodeRegistry.CreateDefault();
        var node = registry.GetDefinition("core.llm.deepseek")
            .Create(Guid.NewGuid(), new DeepSeekLlmNodeConfig());
        var canvas = new CanvasViewModel(registry);
        var viewModel = new NodeViewModel(node, registry.GetDefinition(node.TypeId), new Point(0, 0));
        canvas.Nodes.Add(viewModel);
        var panel = new PropertyPanelViewModel(canvas, secretStore: new FailingSecretStore());
        panel.SetSelectedNode(viewModel);

        await panel.EditPropertyAsync(nameof(DeepSeekLlmNodeConfig.ApiKeySecretId), "plain-api-key", TestContext.Current.CancellationToken);

        node.Config.Should().Be(new DeepSeekLlmNodeConfig());
        panel.ErrorMessage.Should().Be("密钥保存失败。");
        panel.ErrorMessage.Should().NotContain("plain-api-key");
    }

    [Fact]
    public async Task NumericEditor_ConvertsValueAndRejectsOutOfRangeValue()
    {
        var registry = NodeRegistry.CreateDefault();
        var node = registry.GetDefinition("core.transform.regex-extract")
            .Create(Guid.NewGuid(), new RegexExtractNodeConfig("word", 0));
        var canvas = new CanvasViewModel(registry);
        var viewModel = new NodeViewModel(node, registry.GetDefinition(node.TypeId), new Point(0, 0));
        canvas.Nodes.Add(viewModel);
        var panel = new PropertyPanelViewModel(canvas);
        panel.SetSelectedNode(viewModel);

        var converted = await panel.EditPropertyAsync(nameof(RegexExtractNodeConfig.Group), "2", TestContext.Current.CancellationToken);
        converted.Should().BeTrue();
        panel.EditProperty(nameof(RegexExtractNodeConfig.Group), "-1").Should().BeFalse();

        node.Config.Should().Be(new RegexExtractNodeConfig("word", 2));
        panel.ErrorMessage.Should().Contain(nameof(RegexExtractNodeConfig.Group));
    }

    [Fact]
    public async Task FilePickerEditor_CancellationPropagatesWithoutChangingConfig()
    {
        var registry = NodeRegistry.CreateDefault();
        var node = registry.GetDefinition("core.datasource.text")
            .Create(Guid.NewGuid(), new TextDataSourceConfig("old.txt"));
        var canvas = new CanvasViewModel(registry);
        var viewModel = new NodeViewModel(node, registry.GetDefinition(node.TypeId), new Point(0, 0));
        canvas.Nodes.Add(viewModel);
        var panel = new PropertyPanelViewModel(canvas, filePickerService: new CanceledFilePickerService());

        panel.SetSelectedNode(viewModel);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var action = () => panel.PickFileAsync(nameof(TextDataSourceConfig.FilePath), cancellation.Token);

        await action.Should().ThrowAsync<OperationCanceledException>();
        node.Config.Should().Be(new TextDataSourceConfig("old.txt"));
    }

    [Fact]
    public async Task PasswordEditor_ClearSecretAsync_DeletesStoredSecretAndClearsConfigReferenceAsync()
    {
        var secrets = new InMemorySecretStore();
        var registry = NodeRegistry.CreateDefault();
        var node = registry.GetDefinition("core.llm.openai")
            .Create(Guid.NewGuid(), new OpenAiLlmNodeConfig());
        var canvas = new CanvasViewModel(registry);
        var viewModel = new NodeViewModel(node, registry.GetDefinition(node.TypeId), new Point(0, 0));
        canvas.Nodes.Add(viewModel);
        var panel = new PropertyPanelViewModel(canvas, secretStore: secrets);
        panel.SetSelectedNode(viewModel);

        (await panel.EditPropertyAsync(nameof(OpenAiLlmNodeConfig.ApiKeySecretId), "plain-api-key", TestContext.Current.CancellationToken)).Should().BeTrue();
        var reference = ((OpenAiLlmNodeConfig)node.Config).ApiKeySecretId;
        secrets.Values.Should().ContainKey(reference);

        var passwordField = panel.Fields.Single(field => field.IsPassword);
        (await passwordField.ClearSecretAsync(TestContext.Current.CancellationToken)).Should().BeTrue();

        secrets.Values.Should().NotContainKey(reference);
        ((OpenAiLlmNodeConfig)node.Config).ApiKeySecretId.Should().BeEmpty();
    }

    [Fact]
    public async Task MainWindow_NewCommandCleansUnsavedSecretsWhileSavePreservesPersistedSecretsAsync()
    {
        var secrets = new InMemorySecretStore();
        var files = new FakeWorkflowFileService { SavedPath = "saved.ffw" };
        var registry = NodeRegistry.CreateDefault();
        using var mainWindow = new MainWindowViewModel(
            new NoOpWorkflowRunner(),
            files,
            registry,
            secretStore: secrets);

        var unsavedNode = new NodeViewModel(
            registry.GetDefinition("core.llm.openai").Create(Guid.NewGuid(), new OpenAiLlmNodeConfig()),
            registry.GetDefinition("core.llm.openai"),
            new Point(0, 0));
        mainWindow.Canvas.Nodes.Add(unsavedNode);
        mainWindow.Canvas.SelectNodeCommand.Execute(new SelectNodeRequest(unsavedNode.Id, SelectionGesture.Replace));
        (await mainWindow.PropertyPanel.EditPropertyAsync(nameof(OpenAiLlmNodeConfig.ApiKeySecretId), "unsaved-secret", TestContext.Current.CancellationToken))
            .Should().BeTrue();
        var unsavedRef = ((OpenAiLlmNodeConfig)unsavedNode.Config).ApiKeySecretId;
        secrets.Values.Should().ContainKey(unsavedRef);

        await System.Reactive.Threading.Tasks.TaskObservableExtensions.ToTask(mainWindow.NewCommand.Execute());
        secrets.Values.Should().NotContainKey(unsavedRef);

        var savedNode = new NodeViewModel(
            registry.GetDefinition("core.llm.openai").Create(Guid.NewGuid(), new OpenAiLlmNodeConfig()),
            registry.GetDefinition("core.llm.openai"),
            new Point(0, 0));
        mainWindow.Canvas.Nodes.Add(savedNode);
        mainWindow.Canvas.SelectNodeCommand.Execute(new SelectNodeRequest(savedNode.Id, SelectionGesture.Replace));
        (await mainWindow.PropertyPanel.EditPropertyAsync(nameof(OpenAiLlmNodeConfig.ApiKeySecretId), "saved-secret", TestContext.Current.CancellationToken))
            .Should().BeTrue();
        var savedRef = ((OpenAiLlmNodeConfig)savedNode.Config).ApiKeySecretId;

        await System.Reactive.Threading.Tasks.TaskObservableExtensions.ToTask(mainWindow.SaveCommand.Execute());
        await System.Reactive.Threading.Tasks.TaskObservableExtensions.ToTask(mainWindow.NewCommand.Execute());

        secrets.Values.Should().ContainKey(savedRef);
    }

    private sealed class NoOpWorkflowRunner : IWorkflowRunner
    {
        public Task RunAsync(
            FlowForge.Core.Graph.Workflow workflow,
            IProgress<FlowForge.Core.Execution.NodeExecutionEvent> progress,
            CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }
    }

    private sealed class FakeWorkflowFileService : IWorkflowFileService
    {
        public Task<UnsavedChangesChoice> ConfirmChangesAsync(string name) => Task.FromResult(UnsavedChangesChoice.Discard);

        public string? SavedPath { get; init; }
        public WorkflowDocument? Written { get; private set; }

        public Task<WorkflowOpenResult?> OpenAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult<WorkflowOpenResult?>(null);
        }

        public Task<string?> SaveAsync(
            WorkflowDocument document,
            string? currentPath,
            bool saveAs,
            CancellationToken cancellationToken = default)
        {
            Written = document;
            return Task.FromResult(SavedPath ?? currentPath);
        }
    }

    private sealed class FakeFilePickerService : IFilePickerService
    {
        public string? SelectedPath { get; init; }
        public string? OutputPath { get; init; }

        public Task<string?> PickOutputFileAsync(string? currentPath, CancellationToken cancellationToken = default) =>
            Task.FromResult(OutputPath);

        public Task<string?> PickFileAsync(string? currentPath, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(SelectedPath);
        }
    }

    private sealed class PendingFilePicker : IFilePickerService
    {
        public TaskCompletionSource<string?> Picked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<string?> PickFileAsync(string? currentPath, CancellationToken cancellationToken = default) =>
            Picked.Task.WaitAsync(cancellationToken);
    }

    private sealed class InMemorySecretStore : ISecretStore
    {
        public Dictionary<string, string> Values { get; } = new(StringComparer.Ordinal);

        public ValueTask<string?> GetSecretAsync(string secretId, CancellationToken cancellationToken = default)
        {
            Values.TryGetValue(secretId, out var value);
            return ValueTask.FromResult(value);
        }

        public ValueTask SetSecretAsync(string secretId, string secretValue, CancellationToken cancellationToken = default)
        {
            Values[secretId] = secretValue;
            return ValueTask.CompletedTask;
        }

        public ValueTask<bool> DeleteSecretAsync(string secretId, CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult(Values.Remove(secretId));
        }
    }

    private sealed class FailingSecretStore : ISecretStore
    {
        public ValueTask<string?> GetSecretAsync(string secretId, CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult<string?>(null);
        }

        public ValueTask SetSecretAsync(string secretId, string secretValue, CancellationToken cancellationToken = default)
        {
            throw new SecretStoreException("保存失败");
        }

        public ValueTask<bool> DeleteSecretAsync(string secretId, CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult(false);
        }
    }

    private sealed class CanceledFilePickerService : IFilePickerService
    {
        public Task<string?> PickFileAsync(string? currentPath, CancellationToken cancellationToken = default)
        {
            return Task.FromCanceled<string?>(cancellationToken);
        }
    }
}
