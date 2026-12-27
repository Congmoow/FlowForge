using System.Text;

namespace FlowForge.App.Services;

/// <summary>保留标准输出，同时限制单次运行在桌面界面中预览的文本大小。</summary>
internal sealed class RunOutputWriter(TextWriter destination) : TextWriter
{
    internal const int Limit = 16 * 1024;
    private readonly StringBuilder buffer = new();
    private bool truncated;

    public override Encoding Encoding => destination.Encoding;

    public override Task WriteLineAsync(ReadOnlyMemory<char> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (this.buffer)
        {
            if (!truncated)
            {
                if (this.buffer.Length > 0)
                {
                    Append(Environment.NewLine);
                }

                Append(buffer.Span);
            }
        }

        return destination.WriteLineAsync(buffer, cancellationToken);
    }

    public override string ToString()
    {
        lock (buffer)
        {
            return truncated ? buffer.ToString() + "\n… 预览已截断，完整内容已发送到标准输出。" : buffer.ToString();
        }
    }

    private void Append(ReadOnlySpan<char> value)
    {
        var count = Math.Min(Limit - buffer.Length, value.Length);
        if (count < value.Length)
        {
            truncated = true;
            if (count > 0 && char.IsHighSurrogate(value[count - 1]))
            {
                count--;
            }
        }

        buffer.Append(value[..count]);
    }
}
