using System.Text.Json;
using Avalonia;
using FlowForge.App.Diagnostics;
using FluentAssertions;

namespace FlowForge.App.Tests.Performance;

public sealed class BudgetProbeTests
{
    [Fact]
    public void StartupProbeOptions_TryParse_ParsesCommitAndOutputPath()
    {
        var parsed = StartupProbeOptions.TryParse(
            ["--startup-probe", "--commit", "abc1234", "--output", "artifacts/perf/startup.json"],
            out var options);

        parsed.Should().BeTrue();
        options.Commit.Should().Be("abc1234");
        options.OutputPath.Should().Be("artifacts/perf/startup.json");
    }

    [Fact]
    public void StartupProbeResult_BudgetCheckAndJsonSerialization_ReportExpectedValues()
    {
        var pass = StartupDiagnostics.Record(120.5, 480.2, new Size(1200, 760), "abc1234");
        var fail = pass with { WindowOpenedMs = 1500.0 };

        pass.Passed.Should().BeTrue();
        fail.Passed.Should().BeFalse();
        StartupDiagnostics.LastResult.Should().BeSameAs(pass);

        using var json = JsonDocument.Parse(pass.ToJson());
        json.RootElement.GetProperty("frameworkInitializationMs").GetDouble().Should().Be(120.5);
        json.RootElement.GetProperty("windowOpenedMs").GetDouble().Should().Be(480.2);
        json.RootElement.GetProperty("passed").GetBoolean().Should().BeTrue();
        json.RootElement.GetProperty("metadata").GetProperty("commit").GetString().Should().Be("abc1234");
    }

    [Fact]
    public void WorkflowLoadProbeOptions_TryParse_ParsesArguments()
    {
        var parsed = WorkflowLoadProbeOptions.TryParse(
            ["--load-probe", "--nodes", "100", "--iterations=3", "--commit", "abc1234", "--output", "artifacts/perf/load.json"],
            out var options);

        parsed.Should().BeTrue();
        options.NodeCount.Should().Be(100);
        options.Iterations.Should().Be(3);
        options.Commit.Should().Be("abc1234");
        options.OutputPath.Should().Be("artifacts/perf/load.json");
    }

    [Fact]
    public async Task WorkflowLoadProbe_100NodesFullDiskLoad_RebuildsValidGraphWithinBudgetAsync()
    {
        var outputPath = Path.Combine(Path.GetTempPath(), $"flowforge-load-result-{Guid.NewGuid():N}.json");
        try
        {
            var result = await WorkflowLoadProbe.RunAsync(new WorkflowLoadProbeOptions
            {
                NodeCount = 100,
                Seed = 20260803,
                Iterations = 5,
                Commit = "test-commit",
                OutputPath = outputPath,
            }, TestContext.Current.CancellationToken);

            result.NodeCount.Should().Be(100);
            result.EdgeCount.Should().Be(99);
            result.SamplesMs.Should().HaveCount(5);
            result.MedianLoadMs.Should().BeLessThan(WorkflowLoadProbeOptions.DefaultBudgetMilliseconds);
            result.Passed.Should().BeTrue();
            File.Exists(outputPath).Should().BeTrue();

            using var json = JsonDocument.Parse(await File.ReadAllTextAsync(outputPath, TestContext.Current.CancellationToken));
            json.RootElement.GetProperty("nodeCount").GetInt32().Should().Be(100);
            json.RootElement.GetProperty("edgeCount").GetInt32().Should().Be(99);
            json.RootElement.GetProperty("passed").GetBoolean().Should().BeTrue();
        }
        finally
        {
            if (File.Exists(outputPath))
            {
                File.Delete(outputPath);
            }
        }
    }
}
