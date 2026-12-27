using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using FlowForge.Core.Serialization;

namespace FlowForge.App.Services;

/// <summary>
/// 使用 Avalonia 存储提供程序读写 .ffw 工作流文件。
/// </summary>
public sealed class AvaloniaWorkflowFileService : IWorkflowFileService
{
    private static readonly FilePickerFileType WorkflowFileType = new("FlowForge 工作流")
    {
        Patterns = ["*.ffw"],
    };

    /// <inheritdoc />
    public Task<UnsavedChangesChoice> ConfirmChangesAsync(string name)
    {
        var dialog = new Window
        {
            Title = "未保存的修改",
            Width = 424,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var cancel = new Button { Content = "取消", IsCancel = true };
        var discard = new Button { Content = "不保存" };
        var save = new Button { Content = "保存", IsDefault = true, Classes = { "accent" } };
        cancel.Click += (_, _) => dialog.Close(UnsavedChangesChoice.Cancel);
        discard.Click += (_, _) => dialog.Close(UnsavedChangesChoice.Discard);
        save.Click += (_, _) => dialog.Close(UnsavedChangesChoice.Save);
        dialog.Content = new StackPanel
        {
            Margin = new Thickness(24),
            Spacing = 16,
            Children =
            {
                new TextBlock { Text = $"保存“{name}”的修改？", FontSize = 18, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = "如果选择不保存，本次修改将丢失。" },
                new StackPanel
                {
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children = { discard, cancel, save },
                },
            },
        };
        return dialog.ShowDialog<UnsavedChangesChoice>(MainWindow);
    }

    /// <inheritdoc />
    public async Task<WorkflowOpenResult?> OpenAsync(CancellationToken cancellationToken = default)
    {
        var files = await MainWindow.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = false,
            FileTypeFilter = [WorkflowFileType],
            Title = "打开工作流",
        });
        if (files.Count == 0)
        {
            return null;
        }

        using var file = files[0];
        await using var stream = await file.OpenReadAsync();
        var document = await WorkflowSerializer.LoadAsync(stream, cancellationToken).ConfigureAwait(false);
        return new WorkflowOpenResult(LocalPath(file), document);
    }

    /// <inheritdoc />
    public async Task<string?> SaveAsync(
        WorkflowDocument document,
        string? currentPath,
        bool saveAs,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);

        var path = currentPath;
        if (saveAs || string.IsNullOrWhiteSpace(path))
        {
            using var file = await MainWindow.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                DefaultExtension = "ffw",
                FileTypeChoices = [WorkflowFileType],
                SuggestedFileName = document.Metadata.Name,
                Title = "保存工作流",
            });
            if (file is null)
            {
                return null;
            }

            path = LocalPath(file);
        }

        await WorkflowFiles.WriteAsync(document, path, cancellationToken);
        return path;
    }

    private static string LocalPath(IStorageFile file) => file.TryGetLocalPath()
        ?? throw new NotSupportedException("请在本地文件夹中选择工作流。");

    private static Window MainWindow =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow
        ?? throw new InvalidOperationException("主窗口尚未就绪。");
}
