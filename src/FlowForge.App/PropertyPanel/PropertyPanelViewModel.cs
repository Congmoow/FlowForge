using System.Collections.ObjectModel;
using System.Diagnostics;
using FlowForge.App.Commands;
using FlowForge.App.Services;
using FlowForge.Core.Abstractions;
using FlowForge.Core.Nodes.Sink;
using FlowForge.Core.Serialization;
using ReactiveUI;
using ReactiveUI.SourceGenerators;

namespace FlowForge.App.ViewModels;

/// <summary>
/// 根据当前选中节点的 immutable 配置生成属性字段，并通过命令历史提交修改。
/// </summary>
public sealed partial class PropertyPanelViewModel : ReactiveObject, IDisposable
{
    private readonly CanvasViewModel? canvas;
    private readonly CommandHistory commandHistory;
    private readonly ISecretStore secretStore;
    private readonly IFilePickerService filePickerService;
    private readonly HashSet<string> sessionCreatedSecretIds = new(StringComparer.Ordinal);
    private readonly HashSet<Task<bool>> pendingEdits = [];
    private ConfigDescriptor? descriptor;
    private bool isDisposed;

    internal bool HasTemporarySecrets => sessionCreatedSecretIds.Count != 0;

    internal bool HasPendingEdits => pendingEdits.Count != 0;

    internal async Task<bool> WaitForEditsAsync()
    {
        var completed = await Task.WhenAll(pendingEdits.ToArray());
        return completed.All(success => success);
    }

    /// <summary>
    /// 初始化未绑定画布的属性面板。
    /// </summary>
    public PropertyPanelViewModel()
        : this(null)
    {
    }

    /// <summary>
    /// 绑定指定画布的属性面板。
    /// </summary>
    /// <param name="canvas">提供选中节点的画布。</param>
    /// <param name="commandHistory">可选命令历史；未提供时使用画布历史或新历史。</param>
    /// <param name="secretStore">可选的密钥存储。</param>
    /// <param name="filePickerService">可选的文件选择服务。</param>
    public PropertyPanelViewModel(
        CanvasViewModel? canvas,
        CommandHistory? commandHistory = null,
        ISecretStore? secretStore = null,
        IFilePickerService? filePickerService = null)
    {
        this.canvas = canvas;
        this.commandHistory = commandHistory ?? canvas?.CommandHistory ?? new CommandHistory();
        this.secretStore = secretStore ?? UnavailableSecretStore.Instance;
        this.filePickerService = filePickerService ?? UnavailableFilePickerService.Instance;
        if (canvas is not null)
        {
            canvas.PropertyChanged += OnCanvasPropertyChanged;
        }

        this.commandHistory.Changed += OnCommandHistoryChanged;
    }

    /// <summary>
    /// 当前属性面板绑定的节点。
    /// </summary>
    [Reactive]
    public partial NodeViewModel? SelectedNode { get; private set; }

    /// <summary>
    /// 当前节点的可编辑字段。
    /// </summary>
    public ObservableCollection<ConfigFieldViewModel> Fields { get; } = [];

    /// <summary>
    /// 最近一次编辑错误；成功编辑后清空。
    /// </summary>
    [Reactive]
    public partial string? ErrorMessage { get; private set; }

    /// <summary>
    /// 设置当前选中节点并重建字段集合。
    /// </summary>
    /// <param name="node">要显示的节点；为空时清空面板。</param>
    public void SetSelectedNode(NodeViewModel? node)
    {
        SelectedNode = node;
        descriptor = node is null ? null : ConfigDescriptor.Create(node.Config.GetType());
        Fields.Clear();
        ErrorMessage = null;

        if (node is null || descriptor is null)
        {
            return;
        }

        var boundDescriptor = descriptor;
        foreach (var field in boundDescriptor.Fields)
        {
            var fieldViewModel = new ConfigFieldViewModel(field, field.GetValue(node.Config));
            fieldViewModel.Configure(
                (value, token) => TrackEditAsync(fieldViewModel,
                    EditPropertyForNodeAsync(node, boundDescriptor, field.PropertyName, value, token)),
                token => TrackEditAsync(fieldViewModel,
                    PickFileForNodeAsync(node, boundDescriptor, field.PropertyName, token)),
                token => TrackEditAsync(fieldViewModel,
                    ClearSecretForNodeAsync(node, boundDescriptor, field.PropertyName, token)));
            Fields.Add(fieldViewModel);
        }
    }

    private async Task<bool> TrackEditAsync(ConfigFieldViewModel field, Task<bool> edit)
    {
        pendingEdits.Add(edit);
        try
        {
            var success = await edit;
            field.ErrorMessage = success ? null : ErrorMessage;
            return success;
        }
        finally
        {
            pendingEdits.Remove(edit);
        }
    }

    /// <summary>
    /// 将编辑器原始值转换为 typed config，并以可撤销命令提交。
    /// </summary>
    /// <param name="propertyName">配置属性名。</param>
    /// <param name="rawValue">编辑器提供的原始值。</param>
    /// <returns>成功提交时返回 <see langword="true"/>。</returns>
    public bool EditProperty(string propertyName, object? rawValue)
    {
        if (descriptor?.TryGetField(propertyName, out var field) == true
            && field is not null
            && string.Equals(field.Editor, "Password", StringComparison.Ordinal))
        {
            ErrorMessage = "密码字段必须通过异步密钥编辑器提交。";
            return false;
        }

        return EditPropertyCore(SelectedNode, descriptor, propertyName, rawValue);
    }

    /// <summary>
    /// 异步提交配置字段；Password 字段先写入密钥存储，再保存稳定引用。
    /// </summary>
    /// <param name="propertyName">配置属性名。</param>
    /// <param name="rawValue">编辑器原始值。</param>
    /// <param name="cancellationToken">用于取消密钥或文件操作的令牌。</param>
    /// <returns>成功提交时返回 <see langword="true"/>。</returns>
    public Task<bool> EditPropertyAsync(
        string propertyName,
        object? rawValue,
        CancellationToken cancellationToken = default)
    {
        return EditPropertyForNodeAsync(SelectedNode, descriptor, propertyName, rawValue, cancellationToken);
    }

    /// <summary>
    /// 使用文件选择器编辑 FilePicker 字段。
    /// </summary>
    /// <param name="propertyName">文件路径属性名。</param>
    /// <param name="cancellationToken">用于取消选择的令牌。</param>
    /// <returns>选择并提交路径时返回 <see langword="true"/>。</returns>
    public Task<bool> PickFileAsync(
        string propertyName,
        CancellationToken cancellationToken = default)
    {
        return PickFileForNodeAsync(SelectedNode, descriptor, propertyName, cancellationToken);
    }

    /// <summary>
    /// 清除指定密码字段在系统密钥存储中的条目，并清空节点配置中的密钥引用。
    /// </summary>
    /// <param name="propertyName">密码配置属性名。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>清除并提交成功时返回 <see langword="true"/>。</returns>
    public Task<bool> ClearSecretAsync(
        string propertyName,
        CancellationToken cancellationToken = default)
    {
        return ClearSecretForNodeAsync(SelectedNode, descriptor, propertyName, cancellationToken);
    }

    /// <summary>
    /// 仅保留实际写入文件的密钥引用。保存前已撤销或删除的节点仍应清理。
    /// </summary>
    internal void MarkSessionSecretsPersisted(WorkflowDocument document)
    {
        if (sessionCreatedSecretIds.Count == 0)
        {
            return;
        }

        foreach (var node in document.Nodes.Where(node => node.Config.ValueKind == System.Text.Json.JsonValueKind.Object))
        {
            foreach (var field in node.Config.EnumerateObject())
            {
                if (field.Value.ValueKind == System.Text.Json.JsonValueKind.String && field.Value.GetString() is { } reference)
                {
                    sessionCreatedSecretIds.Remove(reference);
                }
            }
        }
    }

    /// <summary>
    /// 清理当前未保存会话中新分配的孤儿密钥引用，不影响已持久化到磁盘工作流的密钥。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>成功删除的孤儿密钥数量。</returns>
    public async Task<int> CleanupUnsavedSessionSecretsAsync(CancellationToken cancellationToken = default)
    {
        var candidates = sessionCreatedSecretIds.ToArray();
        var deletedCount = 0;
        foreach (var secretId in candidates)
        {
            try
            {
                if (await secretStore.DeleteSecretAsync(secretId, cancellationToken))
                {
                    deletedCount++;
                }

                sessionCreatedSecretIds.Remove(secretId);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception error)
            {
                Trace.TraceWarning("清理未保存会话密钥 {0} 失败：{1} - {2}", secretId, error.GetType().Name, error.Message);
            }
        }

        return deletedCount;
    }

    /// <summary>
    /// 针对调用开始时确定的目标节点提交配置字段。
    /// 目标节点在 await 前被捕获，因此异步期间切换选中节点不会把修改写到其他节点。
    /// </summary>
    private async Task<bool> EditPropertyForNodeAsync(
        NodeViewModel? targetNode,
        ConfigDescriptor? targetDescriptor,
        string propertyName,
        object? rawValue,
        CancellationToken cancellationToken)
    {
        if (targetDescriptor?.TryGetField(propertyName, out var field) == true
            && field is not null
            && string.Equals(field.Editor, "Password", StringComparison.Ordinal))
        {
            if (rawValue is not string secretValue || string.IsNullOrWhiteSpace(secretValue))
            {
                ErrorMessage = "密钥不能为空。";
                return false;
            }

            if (targetNode is null)
            {
                ErrorMessage = "当前没有选中的节点。";
                return false;
            }

            var oldConfig = targetNode.Config;
            var existingReference = field.GetValue(oldConfig) as string;
            var allocatedNewReference = string.IsNullOrWhiteSpace(existingReference);
            var secretReference = allocatedNewReference
                ? $"secret:{targetNode.Id:N}:{propertyName}"
                : existingReference!;
            try
            {
                await secretStore.SetSecretAsync(secretReference, secretValue, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                ErrorMessage = "密钥保存已取消。";
                return false;
            }
            catch (Exception error)
            {
                Trace.TraceError("属性面板密钥保存失败：{0} - {1}", error.GetType().Name, error.Message);
                ErrorMessage = "密钥保存失败。";
                return false;
            }

            if (allocatedNewReference)
            {
                sessionCreatedSecretIds.Add(secretReference);
            }

            return EditPropertyCore(targetNode, targetDescriptor, propertyName, secretReference);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return EditPropertyCore(targetNode, targetDescriptor, propertyName, rawValue);
    }

    private async Task<bool> ClearSecretForNodeAsync(
        NodeViewModel? targetNode,
        ConfigDescriptor? targetDescriptor,
        string propertyName,
        CancellationToken cancellationToken)
    {
        if (targetNode is null || targetDescriptor is null
            || !targetDescriptor.TryGetField(propertyName, out var field)
            || field is null
            || !string.Equals(field.Editor, "Password", StringComparison.Ordinal))
        {
            ErrorMessage = $"属性 {propertyName} 不是密码字段。";
            return false;
        }

        var existingReference = field.GetValue(targetNode.Config) as string;
        if (!string.IsNullOrWhiteSpace(existingReference))
        {
            try
            {
                await secretStore.DeleteSecretAsync(existingReference, cancellationToken);
                sessionCreatedSecretIds.Remove(existingReference);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                ErrorMessage = "密钥删除已取消。";
                return false;
            }
            catch (Exception error)
            {
                Trace.TraceError("属性面板密钥删除失败：{0} - {1}", error.GetType().Name, error.Message);
                ErrorMessage = "密钥删除失败。";
                return false;
            }
        }

        return EditPropertyCore(
            targetNode,
            targetDescriptor,
            propertyName,
            string.Empty,
            allowEmptyRequired: true);
    }

    private async Task<bool> PickFileForNodeAsync(
        NodeViewModel? targetNode,
        ConfigDescriptor? targetDescriptor,
        string propertyName,
        CancellationToken cancellationToken)
    {
        if (targetNode is null || targetDescriptor is null
            || !targetDescriptor.TryGetField(propertyName, out var field)
            || field is null
            || !string.Equals(field.Editor, "FilePicker", StringComparison.Ordinal))
        {
            ErrorMessage = $"属性 {propertyName} 不是文件选择字段。";
            return false;
        }

        var currentPath = field.GetValue(targetNode.Config) as string;
        ErrorMessage = null;
        string? selectedPath;
        try
        {
            selectedPath = targetNode.Config is FileWriterSinkNodeConfig
                ? await filePickerService.PickOutputFileAsync(currentPath, cancellationToken)
                : await filePickerService.PickFileAsync(currentPath, cancellationToken);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            Trace.TraceError("文件选择失败：{0}", error);
            ErrorMessage = "无法打开文件选择器，请稍后重试。";
            return false;
        }
        return selectedPath is not null
            && await EditPropertyForNodeAsync(
                targetNode,
                targetDescriptor,
                propertyName,
                selectedPath,
                cancellationToken);
    }

    private bool EditPropertyCore(
        NodeViewModel? targetNode,
        ConfigDescriptor? targetDescriptor,
        string propertyName,
        object? rawValue,
        bool allowEmptyRequired = false)
    {
        ErrorMessage = null;
        if (targetNode is null || targetDescriptor is null)
        {
            ErrorMessage = "当前没有选中的节点。";
            return false;
        }

        try
        {
            var oldConfig = targetNode.Config;
            var newConfig = targetDescriptor.CreateUpdatedConfig(
                oldConfig,
                propertyName,
                rawValue,
                allowEmptyRequired);

            if (Equals(oldConfig, newConfig))
            {
                RefreshFieldValues();
                return true;
            }

            // setter 必须绑定到具体节点实例，而不是可变的 SelectedNode：
            // 否则改选其他节点或取消选择后再撤销，会把旧配置写到错误节点或触发空引用。
            commandHistory.Execute(new ChangePropertyCommand<INodeConfig>(
                config => targetNode.Config = config,
                oldConfig,
                newConfig));
            RefreshFieldValues();
            return true;
        }
        catch (ConfigValidationException exception)
        {
            ErrorMessage = exception.Message;
            var field = ReferenceEquals(targetNode, SelectedNode)
                ? Fields.FirstOrDefault(item =>
                    string.Equals(item.PropertyName, propertyName, StringComparison.Ordinal))
                : null;
            if (field is not null)
            {
                field.ErrorMessage = exception.Message;
            }

            return false;
        }
    }

    /// <summary>
    /// 释放画布和命令历史事件订阅。
    /// </summary>
    public void Dispose()
    {
        if (isDisposed)
        {
            return;
        }

        isDisposed = true;
        if (canvas is not null)
        {
            canvas.PropertyChanged -= OnCanvasPropertyChanged;
        }

        commandHistory.Changed -= OnCommandHistoryChanged;
        GC.SuppressFinalize(this);
    }

    private void OnCanvasPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (string.Equals(args.PropertyName, nameof(CanvasViewModel.SelectedNode), StringComparison.Ordinal))
        {
            SetSelectedNode(canvas?.SelectedNode);
        }
    }

    private void OnCommandHistoryChanged(object? sender, EventArgs args)
    {
        RefreshFieldValues();
    }

    private void RefreshFieldValues()
    {
        if (SelectedNode is null || descriptor is null)
        {
            return;
        }

        foreach (var field in Fields)
        {
            if (descriptor.TryGetField(field.PropertyName, out var descriptorField)
                && descriptorField is not null)
            {
                field.Value = field.IsPassword
                    ? null
                    : descriptorField.GetValue(SelectedNode.Config);
                field.ErrorMessage = null;
            }
        }
    }
}

/// <summary>
/// 属性面板单个配置字段的可绑定 ViewModel。
/// </summary>
public sealed partial class ConfigFieldViewModel : ReactiveObject
{
    internal ConfigFieldViewModel(ConfigFieldDescriptor descriptor, object? value)
    {
        Descriptor = descriptor;
        Value = IsPassword ? null : value;
    }

    /// <summary>获取底层字段描述。</summary>
    public ConfigFieldDescriptor Descriptor { get; }

    /// <summary>获取配置属性名。</summary>
    public string PropertyName => Descriptor.PropertyName;

    /// <summary>获取显示标签。</summary>
    public string Label => Descriptor.Label;

    /// <summary>获取编辑器类型。</summary>
    public string Editor => Descriptor.Editor;

    /// <summary>获取值类型。</summary>
    public Type PropertyType => Descriptor.PropertyType;

    /// <summary>获取下拉选项。</summary>
    public IReadOnlyList<string> Options => Descriptor.Options;

    /// <summary>获取当前字段是否为密码编辑器。</summary>
    public bool IsPassword => string.Equals(Editor, "Password", StringComparison.Ordinal);

    /// <summary>获取当前字段是否为多行文本编辑器。</summary>
    public bool IsMultilineText => string.Equals(Editor, "MultilineText", StringComparison.Ordinal);

    /// <summary>获取或设置当前字段值。</summary>
    [Reactive]
    public partial object? Value { get; set; }

    /// <summary>获取或设置当前字段错误。</summary>
    [Reactive]
    public partial string? ErrorMessage { get; set; }

    private Func<object?, CancellationToken, Task<bool>>? commitHandler;
    private Func<CancellationToken, Task<bool>>? pickFileHandler;
    private Func<CancellationToken, Task<bool>>? clearSecretHandler;

    internal void Configure(
        Func<object?, CancellationToken, Task<bool>> commitHandler,
        Func<CancellationToken, Task<bool>> pickFileHandler,
        Func<CancellationToken, Task<bool>>? clearSecretHandler = null)
    {
        this.commitHandler = commitHandler;
        this.pickFileHandler = pickFileHandler;
        this.clearSecretHandler = clearSecretHandler;
    }

    /// <summary>
    /// 提交字段编辑器值。
    /// </summary>
    /// <param name="value">编辑器值。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>提交是否成功。</returns>
    public Task<bool> CommitAsync(object? value, CancellationToken cancellationToken = default)
    {
        return commitHandler is null
            ? Task.FromResult(false)
            : commitHandler(value, cancellationToken);
    }

    /// <summary>
    /// 调起 FilePicker 编辑器。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>选择并提交是否成功。</returns>
    public Task<bool> PickFileAsync(CancellationToken cancellationToken = default)
    {
        return pickFileHandler is null
            ? Task.FromResult(false)
            : pickFileHandler(cancellationToken);
    }

    /// <summary>
    /// 清除密码字段的密钥存储条目与配置引用。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>清除是否成功。</returns>
    public Task<bool> ClearSecretAsync(CancellationToken cancellationToken = default)
    {
        return clearSecretHandler is null
            ? Task.FromResult(false)
            : clearSecretHandler(cancellationToken);
    }
}

internal sealed class UnavailableSecretStore : ISecretStore
{
    public static UnavailableSecretStore Instance { get; } = new();

    public ValueTask<string?> GetSecretAsync(string secretId, CancellationToken cancellationToken = default)
    {
        return ValueTask.FromResult<string?>(null);
    }

    public ValueTask SetSecretAsync(string secretId, string secretValue, CancellationToken cancellationToken = default)
    {
        throw new InvalidOperationException("属性面板未配置密钥存储。");
    }

    public ValueTask<bool> DeleteSecretAsync(string secretId, CancellationToken cancellationToken = default)
    {
        return ValueTask.FromResult(false);
    }
}

internal sealed class UnavailableFilePickerService : IFilePickerService
{
    public static UnavailableFilePickerService Instance { get; } = new();

    public Task<string?> PickFileAsync(string? currentPath, CancellationToken cancellationToken = default)
    {
        return Task.FromResult<string?>(null);
    }
}
