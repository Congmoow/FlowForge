using System.Reactive.Threading.Tasks;
using System.Text.Json;
using System.Windows.Input;
using Avalonia;
using FlowForge.App.Services;
using FlowForge.App.ViewModels;
using FlowForge.Core.Execution;
using FlowForge.Core.Nodes.DataSource;
using FlowForge.Core.Serialization;
using FluentAssertions;

namespace FlowForge.App.Tests.Workflow;

public sealed class DocumentSessionTests
{
    [Fact]
    public async Task SaveAsync_UndoRedoAndBranchAtSameDepth_TracksExactRevision()
    {
        var files = new Files { SavePath = "orders.ffw" };
        using var editor = Create(files);
        AddSource(editor);
        editor.WindowTitle.Should().StartWith("* ");
        await editor.SaveCommand.Execute().ToTask();

        editor.DocumentName.Should().Be("orders.ffw");
        editor.HasChanges.Should().BeFalse();
        editor.Canvas.CommandHistory.Undo();
        editor.HasChanges.Should().BeTrue();
        editor.Canvas.CommandHistory.Redo();
        editor.HasChanges.Should().BeFalse();
        editor.Canvas.CommandHistory.Undo();
        AddSource(editor);
        editor.Canvas.CommandHistory.CanRedo.Should().BeFalse();
        editor.HasChanges.Should().BeTrue();
    }

    [Theory]
    [InlineData(UnsavedChangesChoice.Cancel, null, false)]
    [InlineData(UnsavedChangesChoice.Save, null, false)]
    [InlineData(UnsavedChangesChoice.Save, "saved.ffw", true)]
    [InlineData(UnsavedChangesChoice.Discard, null, true)]
    public async Task NewCommand_WithUnsavedChanges_OnlyLeavesAfterConsentAndSuccessfulSave(
        UnsavedChangesChoice choice, string? path, bool shouldLeave)
    {
        var files = new Files { Choice = choice, SavePath = path };
        using var editor = Create(files);
        AddSource(editor);

        await editor.NewCommand.Execute().ToTask();

        editor.HasNodes.Should().Be(!shouldLeave);
        editor.HasChanges.Should().Be(!shouldLeave);
        editor.Canvas.CommandHistory.CanUndo.Should().Be(!shouldLeave);
        editor.CurrentFilePath.Should().BeNull();
        files.SaveCount.Should().Be(choice == UnsavedChangesChoice.Save ? 1 : 0);
    }

    [Fact]
    public async Task SaveAsync_EditDuringWrite_PreservesNewerChangesAndRejectsOverlappingCommands()
    {
        var written = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var files = new Files { SaveTask = written.Task };
        using var editor = Create(files);
        AddSource(editor);
        var pending = editor.SaveCommand.Execute().ToTask();
        await files.Started.Task.WaitAsync(TestContext.Current.CancellationToken);

        editor.IsBusy.Should().BeTrue();
        ((ICommand)editor.NewCommand).CanExecute(null).Should().BeFalse();
        (await editor.TryCloseAsync()).Should().BeFalse();
        await editor.OpenCommand.Execute().ToTask();
        await editor.SaveAsCommand.Execute().ToTask();
        await editor.RunCommand.Execute().ToTask();
        files.SaveCount.Should().Be(1);
        AddSource(editor);
        written.SetResult("first.ffw");
        await pending;

        editor.IsBusy.Should().BeFalse();
        editor.HasChanges.Should().BeTrue();
        editor.StatusMessage.Should().Contain("仍有新的修改");
        editor.Canvas.CommandHistory.Undo();
        editor.HasChanges.Should().BeFalse();
    }

    [Fact]
    public async Task OpenCommand_SaveIntoFileJustPicked_RetainsLatestRevision()
    {
        var files = new Files
        {
            Choice = UnsavedChangesChoice.Save,
            SavePath = "draft.ffw",
            Opened = new WorkflowOpenResult("draft.ffw", new WorkflowDocument(
                new WorkflowMetadata("旧副本", DateTimeOffset.UnixEpoch, "0.1.0"), [], [])),
        };
        using var editor = Create(files);
        var node = AddSource(editor);

        await editor.OpenCommand.Execute().ToTask();

        editor.Canvas.Nodes.Single().Should().BeSameAs(node);
        editor.HasChanges.Should().BeFalse();
        editor.CurrentFilePath.Should().Be("draft.ffw");
        files.SaveCount.Should().Be(1);
    }

    [Fact]
    public async Task TryCloseAsync_FailedSave_PreservesDocumentAndAllowsRetry()
    {
        var files = new Files { Choice = UnsavedChangesChoice.Save, Fail = true, SavePath = "draft.ffw" };
        using var editor = Create(files);
        var node = AddSource(editor);
        (await editor.TryCloseAsync()).Should().BeFalse();
        editor.StatusMessage.Should().Contain("关闭前保存失败");
        editor.HasChanges.Should().BeTrue();
        editor.IsBusy.Should().BeFalse();
        editor.Canvas.Nodes.Single().Should().BeSameAs(node);

        files.Fail = false;
        (await editor.TryCloseAsync()).Should().BeTrue();
        editor.CurrentFilePath.Should().Be("draft.ffw");
        editor.HasChanges.Should().BeFalse();
    }

    [Fact]
    public async Task OpenCommand_CancelledOrInvalidFile_DoesNotDiscardChangesOrPrompt()
    {
        var files = new Files { Choice = UnsavedChangesChoice.Discard };
        using var editor = Create(files);
        var existing = AddSource(editor);
        await editor.OpenCommand.Execute().ToTask();
        files.Opened = new WorkflowOpenResult("bad.ffw", new WorkflowDocument(
            new WorkflowMetadata("坏文件", DateTimeOffset.UnixEpoch, "0.1.0"),
            [new WorkflowNodeDocument(Guid.NewGuid(), "missing", new WorkflowNodePosition(1, 1), JsonElement.Parse("{}"))], []));
        await editor.OpenCommand.Execute().ToTask();
        files.Prompts.Should().Be(0);
        editor.Canvas.Nodes.Single().Should().BeSameAs(existing);
        editor.HasChanges.Should().BeTrue();
        editor.StatusMessage.Should().Contain("打开失败");
    }

    [Fact]
    public async Task ExampleCommand_UnsavedDocument_CancelPreservesEditingAndSaveAsNeverOverwritesExample()
    {
        var files = new Files { SavePath = "copy.ffw" };
        using var editor = Create(files);
        var existing = AddSource(editor);
        await editor.ExampleCommand.Execute().ToTask();
        editor.Canvas.Nodes.Single().Should().BeSameAs(existing);
        files.Choice = UnsavedChangesChoice.Discard;
        await editor.ExampleCommand.Execute().ToTask();
        editor.IsExample.Should().BeTrue();
        editor.DocumentName.Should().Be("订单明细逐行预览");
        await editor.SaveCommand.Execute().ToTask();
        files.ReplacedPath.Should().BeNull();
        editor.IsExample.Should().BeFalse();
        editor.CurrentFilePath.Should().Be("copy.ffw");
    }

    [Fact]
    public async Task WriteAsync_RelativeFiles_RoundtripAndFailedOverwriteLeaveOriginalIntact()
    {
        var directory = Directory.CreateTempSubdirectory("flowforge-session-");
        try
        {
            var token = TestContext.Current.CancellationToken;
            var path = Path.Combine(directory.FullName, "flow.ffw");
            var input = Path.Combine(directory.FullName, "data", "orders.csv");
            var document = new WorkflowDocument(
                new WorkflowMetadata("订单", DateTimeOffset.UnixEpoch, "0.1.0"),
                [new WorkflowNodeDocument(Guid.NewGuid(), "core.datasource.csv", new WorkflowNodePosition(0, 0),
                    JsonSerializer.SerializeToElement(new CsvDataSourceConfig(input), WorkflowJsonSerializerOptions.Default))], []);
            await File.WriteAllTextAsync(path, new string('x', 8192), token);
            await WorkflowFiles.WriteAsync(document, path, token);
            var original = await File.ReadAllTextAsync(path, token);
            original.Should().Contain("data/orders.csv");
            await using (var file = File.OpenRead(path))
            {
                var loaded = await WorkflowSerializer.LoadAsync(file, token);
                var resolved = WorkflowFiles.ResolvePaths(new WorkflowOpenResult(path, loaded));
                resolved.Nodes[0].Config.GetProperty("filePath").GetString().Should().Be(input);
            }

            var invalid = document with { Nodes = [document.Nodes[0] with { Config = default }] };
            var write = () => WorkflowFiles.WriteAsync(invalid, path, token);
            await write.Should().ThrowAsync<InvalidOperationException>();
            var cancel = () => WorkflowFiles.WriteAsync(document, path, new CancellationToken(canceled: true));
            await cancel.Should().ThrowAsync<OperationCanceledException>();
            (await File.ReadAllTextAsync(path, token)).Should().Be(original);
            directory.EnumerateFiles().Should().ContainSingle();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static MainWindowViewModel Create(Files files) => new(new WorkflowRunner(new WorkflowScheduler()), files);

    private static NodeViewModel AddSource(MainWindowViewModel editor)
    {
        editor.Canvas.AddNodeFromTemplateCommand.Execute(new AddNodeFromTemplateRequest(
            editor.Toolbox.Templates.Single(item => item.TypeId == "core.datasource.csv"), new Point(10, 32)));
        return editor.Canvas.Nodes[^1];
    }

    private sealed class Files : IWorkflowFileService
    {
        public UnsavedChangesChoice Choice { get; set; }
        public string? SavePath { get; init; }
        public Task<string?>? SaveTask { get; init; }
        public bool Fail { get; set; }
        public int SaveCount { get; private set; }
        public int Prompts { get; private set; }
        public string? ReplacedPath { get; private set; }
        public WorkflowOpenResult? Opened { get; set; }
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<UnsavedChangesChoice> ConfirmChangesAsync(string name)
        {
            Prompts++;
            return Task.FromResult(Choice);
        }

        public Task<WorkflowOpenResult?> OpenAsync(CancellationToken cancellationToken = default) => Task.FromResult(Opened);

        public Task<string?> SaveAsync(WorkflowDocument document, string? currentPath, bool saveAs, CancellationToken cancellationToken = default)
        {
            SaveCount++;
            ReplacedPath = currentPath;
            Started.TrySetResult();
            return Fail ? throw new IOException("写入失败") : SaveTask ?? Task.FromResult(SavePath);
        }
    }
}
