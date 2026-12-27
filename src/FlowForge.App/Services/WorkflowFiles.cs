using System.Text.Json;
using System.Text.Json.Nodes;
using FlowForge.Core.Serialization;

namespace FlowForge.App.Services;

/// <summary>处理本地工作流的相对路径和同目录替换，不修改进程的工作目录。</summary>
internal static class WorkflowFiles
{
    internal static async Task<WorkflowOpenResult> ReadExampleAsync(CancellationToken cancellationToken)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "samples", "csv-stream.ffw");
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
        return new WorkflowOpenResult(path, await WorkflowSerializer.LoadAsync(stream, cancellationToken).ConfigureAwait(false));
    }

    internal static WorkflowDocument ResolvePaths(WorkflowOpenResult opened)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(opened.Path))!;
        return MapPaths(opened.Document, path => Path.GetFullPath(path, directory));
    }

    internal static async Task WriteAsync(WorkflowDocument document, string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var destination = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(destination)!;
        var portable = MapPaths(document, file =>
        {
            if (!Path.IsPathFullyQualified(file))
            {
                return file;
            }

            var relative = Path.GetRelativePath(directory, file);
            return relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                || Path.IsPathRooted(relative)
                ? file
                : relative.Replace(Path.DirectorySeparatorChar, '/');
        });

        // 先写同一目录下的独立文件，序列化或取消失败不会截断已有工作流。
        var temporary = Path.Combine(directory, $".flowforge-{Guid.NewGuid():N}.tmp");
        var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, useAsync: true);
        try
        {
            await using (stream.ConfigureAwait(false))
            {
                await WorkflowSerializer.SaveAsync(portable, stream, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static WorkflowDocument MapPaths(WorkflowDocument document, Func<string, string> map)
    {
        return document with { Nodes = document.Nodes.Select(MapNode).ToArray() };

        WorkflowNodeDocument MapNode(WorkflowNodeDocument node)
        {
            if (node.TypeId is not ("core.datasource.csv" or "core.datasource.text" or "core.sink.file-writer")
                || node.Config.ValueKind != JsonValueKind.Object
                || !node.Config.TryGetProperty("filePath", out var value)
                || value.ValueKind != JsonValueKind.String
                || value.GetString() is not { Length: > 0 } file)
            {
                return node;
            }

            var next = map(file);
            if (next == file)
            {
                return node;
            }

            var config = node.Config.Deserialize<JsonObject>()!;
            config["filePath"] = next;
            return node with { Config = JsonSerializer.SerializeToElement(config) };
        }
    }
}
