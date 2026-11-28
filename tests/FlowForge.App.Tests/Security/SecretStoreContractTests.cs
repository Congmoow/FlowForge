using FlowForge.App.Security;
using FlowForge.Core.Abstractions;
using FluentAssertions;

namespace FlowForge.App.Tests.Security;

public sealed class SecretStoreContractTests : IDisposable
{
    private readonly string secretDirectory = Path.Combine(Path.GetTempPath(), "FlowForge.Tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task ISecretStore_WindowsDpapi_ConformsToReadWriteDeleteContractAsync()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        await VerifyContractAsync(new WindowsDpapiSecretStore(secretDirectory));
    }

    [Fact]
    public async Task ISecretStore_MacOsKeychainAdapter_ConformsToReadWriteDeleteContractAsync()
    {
        await VerifyContractAsync(new MacOsKeychainSecretStore(new MemorySecretProcessRunner()));
    }

    [Fact]
    public async Task ISecretStore_LinuxSecretServiceAdapter_ConformsToReadWriteDeleteContractAsync()
    {
        await VerifyContractAsync(new LinuxSecretServiceSecretStore(new MemorySecretProcessRunner()));
    }

    [Fact]
    public void CreateDefault_CurrentWindowsPlatform_ReturnsDpapiStore()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        SecretStoreFactory.CreateDefault().Should().BeOfType<WindowsDpapiSecretStore>();
    }

    [Fact]
    public async Task ProcessRunner_HangingCommand_TerminatesProcessAndThrowsTimeoutExceptionAsync()
    {
        var runner = new ProcessRunner(TimeSpan.FromMilliseconds(150));
        var command = OperatingSystem.IsWindows()
            ? new ProcessCommand("cmd.exe", ["/c", "ping", "-n", "6", "127.0.0.1"])
            : new ProcessCommand("/bin/sh", ["-c", "sleep 5"]);

        var action = async () => await runner.RunAsync(command);

        await action.Should().ThrowAsync<TimeoutException>();
    }

    [Fact]
    public void ProcessRunner_NonPositiveTimeout_ThrowsArgumentOutOfRangeException()
    {
        var action = () => new ProcessRunner(TimeSpan.Zero);

        action.Should().Throw<ArgumentOutOfRangeException>();
    }

    public void Dispose()
    {
        if (Directory.Exists(secretDirectory))
        {
            Directory.Delete(secretDirectory, recursive: true);
        }
    }

    private static async Task VerifyContractAsync(ISecretStore store)
    {
        (await store.GetSecretAsync("provider.default")).Should().BeNull();
        (await store.DeleteSecretAsync("provider.default")).Should().BeFalse();

        await store.SetSecretAsync("provider.default", "first-value");
        (await store.GetSecretAsync("provider.default")).Should().Be("first-value");

        await store.SetSecretAsync("provider.default", "second-value");
        (await store.GetSecretAsync("provider.default")).Should().Be("second-value");
        (await store.DeleteSecretAsync("provider.default")).Should().BeTrue();
        (await store.GetSecretAsync("provider.default")).Should().BeNull();
    }

    private sealed class MemorySecretProcessRunner : IProcessRunner
    {
        private readonly Dictionary<string, string> secrets = new(StringComparer.Ordinal);

        public Task<ProcessResult> RunAsync(ProcessCommand command, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(command.FileName switch
            {
                "security" => RunMacOsCommand(command),
                "secret-tool" => RunLinuxCommand(command),
                _ => new ProcessResult(127, string.Empty, "未知命令。"),
            });
        }

        private ProcessResult RunMacOsCommand(ProcessCommand command)
        {
            var operation = command.Arguments[0];
            if (string.Equals(operation, "-i", StringComparison.Ordinal))
            {
                var line = (command.StandardInput ?? string.Empty).Trim();
                var match = System.Text.RegularExpressions.Regex.Match(
                    line,
                    "^add-generic-password -a \"(?<id>(?:\\\\.|[^\"\\\\])*)\" -s \"FlowForge\" -X (?<hex>[0-9a-fA-F]*) -U$");
                if (!match.Success)
                {
                    return new ProcessResult(64, string.Empty, "无效交互式 Keychain 命令。");
                }

                var interactiveId = match.Groups["id"].Value
                    .Replace("\\\"", "\"", StringComparison.Ordinal)
                    .Replace("\\\\", "\\", StringComparison.Ordinal);
                var decoded = System.Text.Encoding.UTF8.GetString(Convert.FromHexString(match.Groups["hex"].Value));
                return Write(interactiveId, decoded);
            }

            var secretId = command.Arguments[Array.IndexOf(command.Arguments.ToArray(), "-a") + 1];
            return operation switch
            {
                "find-generic-password" => Read(secretId, 44),
                "delete-generic-password" => Delete(secretId, 44),
                _ => new ProcessResult(64, string.Empty, "未知 Keychain 操作。"),
            };
        }

        private ProcessResult RunLinuxCommand(ProcessCommand command)
        {
            var operation = command.Arguments[0];
            var secretId = command.Arguments[Array.IndexOf(command.Arguments.ToArray(), "secret-id") + 1];
            return operation switch
            {
                "lookup" => Read(secretId, 1),
                "store" => Write(secretId, command.StandardInput ?? string.Empty),
                "clear" => Delete(secretId, 1),
                _ => new ProcessResult(64, string.Empty, "未知 Secret Service 操作。"),
            };
        }

        private ProcessResult Read(string secretId, int missingExitCode)
        {
            return secrets.TryGetValue(secretId, out var value)
                ? new ProcessResult(0, $"{value}{Environment.NewLine}", string.Empty)
                : new ProcessResult(missingExitCode, string.Empty, string.Empty);
        }

        private ProcessResult Write(string secretId, string value)
        {
            secrets[secretId] = value;
            return new ProcessResult(0, string.Empty, string.Empty);
        }

        private ProcessResult Delete(string secretId, int missingExitCode)
        {
            return secrets.Remove(secretId)
                ? new ProcessResult(0, string.Empty, string.Empty)
                : new ProcessResult(missingExitCode, string.Empty, string.Empty);
        }
    }
}
