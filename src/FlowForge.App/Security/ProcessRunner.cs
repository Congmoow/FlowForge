using System.ComponentModel;
using System.Diagnostics;

namespace FlowForge.App.Security;

/// <summary>
/// 使用 <see cref="Process"/> 执行外部命令，并强制超时保护防止系统密钥弹窗无限阻塞。
/// </summary>
public sealed class ProcessRunner : IProcessRunner
{
    /// <summary>默认外部命令执行超时（10 秒）。</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    private readonly TimeSpan defaultTimeout;

    /// <summary>
    /// 使用指定默认超时初始化外部进程执行器。
    /// </summary>
    /// <param name="defaultTimeout">单次命令默认超时；为空时使用 <see cref="DefaultTimeout"/>。</param>
    public ProcessRunner(TimeSpan? defaultTimeout = null)
    {
        var timeout = defaultTimeout ?? DefaultTimeout;
        if (timeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(defaultTimeout), "进程执行超时必须大于 0。");
        }

        this.defaultTimeout = timeout;
    }

    /// <inheritdoc />
    public async Task<ProcessResult> RunAsync(ProcessCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentException.ThrowIfNullOrWhiteSpace(command.FileName);

        var effectiveTimeout = command.Timeout ?? defaultTimeout;
        if (effectiveTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(command), "进程执行超时必须大于 0。");
        }

        var startInfo = new ProcessStartInfo(command.FileName)
        {
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardInput = command.StandardInput is not null,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        foreach (var argument in command.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        if (!process.Start())
        {
            throw new InvalidOperationException($"无法启动外部命令 {command.FileName}。");
        }

        using var timeoutCts = new CancellationTokenSource(effectiveTimeout);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);
        using var registration = linkedCts.Token.Register(static state =>
        {
            var runningProcess = (Process)state!;
            try
            {
                if (!runningProcess.HasExited)
                {
                    runningProcess.Kill(entireProcessTree: true);
                }
            }
            catch (InvalidOperationException)
            {
            }
            catch (Win32Exception)
            {
            }
        }, process);

        try
        {
            if (command.StandardInput is not null)
            {
                await process.StandardInput.WriteAsync(command.StandardInput.AsMemory(), linkedCts.Token).ConfigureAwait(false);
                process.StandardInput.Close();
            }

            var standardOutputTask = process.StandardOutput.ReadToEndAsync(linkedCts.Token);
            var standardErrorTask = process.StandardError.ReadToEndAsync(linkedCts.Token);
            await process.WaitForExitAsync(linkedCts.Token).ConfigureAwait(false);
            var standardOutput = await standardOutputTask.ConfigureAwait(false);
            var standardError = await standardErrorTask.ConfigureAwait(false);

            return new ProcessResult(process.ExitCode, standardOutput, standardError);
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"外部命令 {command.FileName} 执行超时（{effectiveTimeout.TotalSeconds:0.##} 秒）。");
        }
    }
}
