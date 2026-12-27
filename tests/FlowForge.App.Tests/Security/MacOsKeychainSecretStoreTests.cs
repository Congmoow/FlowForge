using FlowForge.App.Security;
using FluentAssertions;

namespace FlowForge.App.Tests.Security;

public sealed class MacOsKeychainSecretStoreTests
{
    [Fact]
    public async Task GetSecretAsync_MissingKeychainEntry_ReturnsNullAsync()
    {
        var runner = new FakeProcessRunner(new ProcessResult(44, string.Empty, "找不到指定的项。"));
        var store = new MacOsKeychainSecretStore(runner);

        var value = await store.GetSecretAsync("openai.default", TestContext.Current.CancellationToken);

        value.Should().BeNull();
        runner.Commands.Should().ContainSingle().Which.Should().BeEquivalentTo(new ProcessCommand(
            "security",
            ["find-generic-password", "-a", "openai.default", "-s", "FlowForge", "-w"]));
    }

    [Fact]
    public async Task SetSecretAsync_NewSecret_PassesHexSecretViaInteractiveStdinWithoutArgvLeakAsync()
    {
        var runner = new FakeProcessRunner(new ProcessResult(0, string.Empty, string.Empty));
        var store = new MacOsKeychainSecretStore(runner);

        await store.SetSecretAsync("openai.default", "sk-test-key", TestContext.Current.CancellationToken);

        var command = runner.Commands.Should().ContainSingle().Subject;
        command.FileName.Should().Be("security");
        command.Arguments.Should().Equal("-i");
        command.Arguments.Should().NotContain(arg => arg.Contains("sk-test-key", StringComparison.Ordinal));
        var expectedHex = Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes("sk-test-key")).ToLowerInvariant();
        command.StandardInput.Should().Be(
            $"add-generic-password -a \"openai.default\" -s \"FlowForge\" -X {expectedHex} -U\n");
    }

    [Fact]
    public async Task SetSecretAsync_InteractiveStderrError_ThrowsSecretStoreExceptionAsync()
    {
        var runner = new FakeProcessRunner(new ProcessResult(0, string.Empty, "security: SecKeychainAddGenericPassword: User interaction is not allowed."));
        var store = new MacOsKeychainSecretStore(runner);

        var action = async () => await store.SetSecretAsync("openai.default", "sk-test-key");

        await action.Should().ThrowAsync<FlowForge.Core.Abstractions.SecretStoreException>();
    }

    [Fact]
    public async Task SetSecretAsync_SecretIdContainingNewline_ThrowsArgumentExceptionAsync()
    {
        var runner = new FakeProcessRunner();
        var store = new MacOsKeychainSecretStore(runner);

        var action = async () => await store.SetSecretAsync("openai\nadd-generic-password", "sk-test-key");

        await action.Should().ThrowAsync<ArgumentException>();
        runner.Commands.Should().BeEmpty();
    }

    [Fact]
    public async Task DeleteSecretAsync_ExistingKeychainEntry_ReturnsTrueAsync()
    {
        var runner = new FakeProcessRunner(new ProcessResult(0, string.Empty, string.Empty));
        var store = new MacOsKeychainSecretStore(runner);

        var deleted = await store.DeleteSecretAsync("openai.default", TestContext.Current.CancellationToken);

        deleted.Should().BeTrue();
        runner.Commands.Should().ContainSingle().Which.Arguments.Should().Equal(
            "delete-generic-password",
            "-a",
            "openai.default",
            "-s",
            "FlowForge");
    }

    private sealed class FakeProcessRunner(params ProcessResult[] results) : IProcessRunner
    {
        private readonly Queue<ProcessResult> results = new(results);

        public List<ProcessCommand> Commands { get; } = [];

        public Task<ProcessResult> RunAsync(ProcessCommand command, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Commands.Add(command);
            return Task.FromResult(this.results.Dequeue());
        }
    }
}
