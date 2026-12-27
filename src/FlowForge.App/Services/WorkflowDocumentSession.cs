using System.Reflection;
using FlowForge.App.ViewModels;
using FlowForge.Core.Serialization;

namespace FlowForge.App.Services;

/// <summary>管理单个编辑窗口的文档、保存点与切换确认。</summary>
internal sealed class WorkflowDocumentSession(
    CanvasViewModel canvas,
    PropertyPanelViewModel panel,
    IWorkflowFileService files,
    NodeRegistry registry)
{
    private WorkflowMetadata metadata = NewMetadata();

    internal string? CurrentPath { get; private set; }

    internal string Name => CurrentPath is null ? metadata.Name : Path.GetFileName(CurrentPath);

    internal bool IsExample { get; private set; }

    internal async Task<bool> SaveAsync(bool saveAs)
    {
        var revision = canvas.CommandHistory.Revision;
        var document = WorkflowCanvasMapper.Save(canvas, metadata);
        var path = await files.SaveAsync(document, CurrentPath, saveAs);
        if (path is null)
        {
            return false;
        }

        CurrentPath = path;
        IsExample = false;
        panel.MarkSessionSecretsPersisted(document);
        canvas.CommandHistory.MarkSaved(revision);
        return true;
    }

    internal async Task<bool> ReplaceAsync(DocumentAction action, CancellationToken cancellationToken)
    {
        WorkflowOpenResult? opened = null;
        (NodeViewModel[] Nodes, EdgeViewModel[] Edges) next = ([], []);
        if (action != DocumentAction.New)
        {
            opened = action == DocumentAction.Example
                ? await WorkflowFiles.ReadExampleAsync(cancellationToken)
                : await files.OpenAsync(cancellationToken);
            if (opened is null)
            {
                return false;
            }

            // 完成解析与端口校验之后才允许放弃旧画布或清理临时密钥。
            next = WorkflowCanvasMapper.Load(opened, registry);
        }

        var hadChanges = canvas.CommandHistory.HasChanges;
        if (!await CanLeaveAsync())
        {
            return false;
        }

        // 文件选择器先读入候选文档，若用户刚好在确认框里保存到了该文件，保留更新后的画布。
        if (action == DocumentAction.Open && hadChanges && !canvas.CommandHistory.HasChanges
            && CurrentPath is not null && string.Equals(Path.GetFullPath(opened!.Path), Path.GetFullPath(CurrentPath),
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        {
            return false;
        }

        metadata = opened?.Document.Metadata ?? NewMetadata();
        IsExample = action == DocumentAction.Example;
        CurrentPath = IsExample ? null : opened?.Path;
        canvas.ReplaceContents(next.Nodes, next.Edges);
        canvas.CommandHistory.Clear();
        return true;
    }

    internal async Task<bool> CanLeaveAsync()
    {
        if (canvas.CommandHistory.HasChanges)
        {
            var choice = await files.ConfirmChangesAsync(Name);
            if (choice == UnsavedChangesChoice.Cancel)
            {
                return false;
            }

            if (choice == UnsavedChangesChoice.Save &&
                (!await SaveAsync(saveAs: false) || canvas.CommandHistory.HasChanges))
            {
                return false;
            }
        }

        await panel.CleanupUnsavedSessionSecretsAsync();
        return true;
    }

    private static WorkflowMetadata NewMetadata()
    {
        var assembly = typeof(WorkflowDocumentSession).Assembly;
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version!.ToString(3);
        return new WorkflowMetadata("未命名工作流", DateTimeOffset.UtcNow, version.Split('+')[0]);
    }
}

internal enum DocumentAction
{
    New,
    Open,
    Example,
}
