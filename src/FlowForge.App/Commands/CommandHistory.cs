namespace FlowForge.App.Commands;

/// <summary>
/// 管理可撤销编辑命令的撤销栈和重做栈。
/// </summary>
public sealed class CommandHistory
{
    private readonly Stack<Entry> _undoStack = new();
    private readonly Stack<Entry> _redoStack = new();
    private long nextRevision;
    private long savedRevision;

    // 同一栈深度可能对应不同的撤销分支，只能用编辑版本识别保存点。
    internal long Revision => _undoStack.TryPeek(out var entry) ? entry.Revision : 0;

    /// <summary>当前编辑版本是否偏离上一次成功写入的版本。</summary>
    public bool HasChanges => Revision != savedRevision;

    internal void MarkSaved(long revision)
    {
        savedRevision = revision;
        OnChanged();
    }

    /// <summary>
    /// 获取当前是否可以撤销。
    /// </summary>
    public bool CanUndo => _undoStack.Count > 0;

    /// <summary>
    /// 获取当前是否可以重做。
    /// </summary>
    public bool CanRedo => _redoStack.Count > 0;

    /// <summary>撤销或重做可用状态发生变化时引发。</summary>
    public event EventHandler? Changed;

    /// <summary>
    /// 执行新命令并将其加入撤销历史。
    /// </summary>
    /// <param name="command">要执行的命令。</param>
    public void Execute(ICommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        command.Execute();
        _undoStack.Push(new Entry(command, ++nextRevision));
        _redoStack.Clear();
        OnChanged();
    }

    /// <summary>
    /// 撤销最近成功执行的命令。
    /// </summary>
    /// <returns>存在并成功撤销命令时返回 <see langword="true"/>。</returns>
    public bool Undo()
    {
        if (!CanUndo)
        {
            return false;
        }

        var entry = _undoStack.Peek();
        entry.Command.Undo();
        _undoStack.Pop();
        _redoStack.Push(entry);
        OnChanged();
        return true;
    }

    /// <summary>
    /// 重新执行最近撤销的命令。
    /// </summary>
    /// <returns>存在并成功重做命令时返回 <see langword="true"/>。</returns>
    public bool Redo()
    {
        if (!CanRedo)
        {
            return false;
        }

        var entry = _redoStack.Peek();
        entry.Command.Execute();
        _redoStack.Pop();
        _undoStack.Push(entry);
        OnChanged();
        return true;
    }

    /// <summary>
    /// 清空撤销和重做历史。
    /// </summary>
    public void Clear()
    {
        _undoStack.Clear();
        _redoStack.Clear();
        savedRevision = 0;
        OnChanged();
    }

    private void OnChanged()
    {
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private readonly record struct Entry(ICommand Command, long Revision);
}
