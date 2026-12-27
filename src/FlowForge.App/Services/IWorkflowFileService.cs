using FlowForge.Core.Serialization;

namespace FlowForge.App.Services;

/// <summary>
/// 提供工作流文件选择、读取和保存能力。
/// </summary>
public interface IWorkflowFileService
{
    /// <summary>询问用户如何处理未保存的修改。没有交互界面时保留原文档。</summary>
    /// <param name="name">当前文档名称。</param>
    /// <returns>用户希望执行的操作。</returns>
    Task<UnsavedChangesChoice> ConfirmChangesAsync(string name) => Task.FromResult(UnsavedChangesChoice.Cancel);

    /// <summary>
    /// 选择并读取一个工作流文档。
    /// </summary>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>打开结果；用户取消时返回 <see langword="null"/>。</returns>
    Task<WorkflowOpenResult?> OpenAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 保存工作流文档。
    /// </summary>
    /// <param name="document">要保存的文档。</param>
    /// <param name="currentPath">当前文件路径。</param>
    /// <param name="saveAs">是否强制选择新路径。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>实际保存路径；用户取消时返回 <see langword="null"/>。</returns>
    Task<string?> SaveAsync(
        WorkflowDocument document,
        string? currentPath,
        bool saveAs,
        CancellationToken cancellationToken = default);
}

/// <summary>切换文档或退出前对未保存更改的处理方式。</summary>
public enum UnsavedChangesChoice
{
    /// <summary>保留当前编辑，取消切换。</summary>
    Cancel,
    /// <summary>先保存，再继续。</summary>
    Save,
    /// <summary>放弃本次编辑。</summary>
    Discard,
}

/// <summary>
/// 表示打开的工作流文档及其文件路径。
/// </summary>
/// <param name="Path">文件路径。</param>
/// <param name="Document">工作流文档。</param>
public sealed record WorkflowOpenResult(string Path, WorkflowDocument Document);
