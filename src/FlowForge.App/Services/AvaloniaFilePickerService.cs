using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;

namespace FlowForge.App.Services;

/// <summary>
/// 使用 Avalonia 存储提供程序选择本地文件。
/// </summary>
public sealed class AvaloniaFilePickerService : IFilePickerService
{
    /// <inheritdoc />
    public async Task<string?> PickFileAsync(
        string? currentPath,
        CancellationToken cancellationToken = default)
    {
        var provider = GetStorageProvider();
        var files = await provider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = false,
            Title = "选择文件",
        });
        using var file = files.Count == 0 ? null : files[0];
        cancellationToken.ThrowIfCancellationRequested();
        return file?.TryGetLocalPath();
    }

    /// <inheritdoc />
    public async Task<string?> PickOutputFileAsync(string? currentPath, CancellationToken cancellationToken = default)
    {
        using var file = await GetStorageProvider().SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "选择输出文件",
            SuggestedFileName = string.IsNullOrWhiteSpace(currentPath) ? "output.txt" : Path.GetFileName(currentPath),
        });
        cancellationToken.ThrowIfCancellationRequested();
        return file?.TryGetLocalPath();
    }

    private static IStorageProvider GetStorageProvider()
    {
        var lifetime = Avalonia.Application.Current?.ApplicationLifetime
            as IClassicDesktopStyleApplicationLifetime;
        return lifetime?.MainWindow?.StorageProvider
            ?? throw new InvalidOperationException("主窗口存储提供程序尚未就绪。");
    }
}
