using System.Globalization;
using System.Text.Json;
using Avalonia;
using FlowForge.App.Canvas;
using FlowForge.App.Diagnostics;
using FluentAssertions;

namespace FlowForge.App.Tests.Performance;

[Collection("AvaloniaControl")]
public sealed class StressScenarioTests
{
    [Theory]
    [InlineData(100)]
    [InlineData(250)]
    [InlineData(500)]
    [InlineData(1000)]
    public void Create_SupportedNodeCount_ReturnsExpectedDeterministicScenario(int nodeCount)
    {
        var first = StressScenarioGenerator.Create(nodeCount, seed: 20260803);
        var second = StressScenarioGenerator.Create(nodeCount, seed: 20260803);

        first.Nodes.Should().HaveCount(nodeCount);
        first.Edges.Should().HaveCount(nodeCount - 1);
        first.WorldBounds.Should().Be(second.WorldBounds);
        first.Nodes.Select(node => CanvasCulling.NodeBounds(node.Position))
            .Should().OnlyContain(bounds => first.WorldBounds.Contains(bounds.TopLeft)
                && first.WorldBounds.Contains(bounds.BottomRight));
        first.Nodes.Select(node => node.Id).Should().Equal(second.Nodes.Select(node => node.Id));
        first.Nodes.Select(node => node.Position).Should().Equal(second.Nodes.Select(node => node.Position));
        first.Edges.Select(edge => edge.Id).Should().Equal(second.Edges.Select(edge => edge.Id));
        first.Edges.Select(edge => (edge.Source.Node.Id, edge.Target!.Node.Id))
            .Should()
            .Equal(second.Edges.Select(edge => (edge.Source.Node.Id, edge.Target!.Node.Id)));
    }

    [Fact]
    public void Create_DifferentSeed_ChangesDeterministicCoordinates()
    {
        var first = StressScenarioGenerator.Create(100, seed: 1);
        var second = StressScenarioGenerator.Create(100, seed: 2);

        first.Nodes[0].Position.Should().NotBe(second.Nodes[0].Position);
    }

    [Fact]
    public void Create_UnsupportedNodeCount_ThrowsArgumentOutOfRangeException()
    {
        var action = () => StressScenarioGenerator.Create(101, seed: 20260803);

        action.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void PerfRunResult_ReportsAveragePeakAndJsonFields()
    {
        var result = new PerfRunResult(
            1000,
            20260803,
            DateTimeOffset.Parse("2026-08-03T00:00:00+08:00", CultureInfo.InvariantCulture),
            TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(2),
            [
                new PerfSample(1000, 20260803, DateTimeOffset.UtcNow, TimeSpan.FromSeconds(1), 60, 60, 120_000_000),
                new PerfSample(1000, 20260803, DateTimeOffset.UtcNow, TimeSpan.FromSeconds(1), 58, 58, 121_000_000),
            ]);

        result.AverageFramesPerSecond.Should().Be(59);
        result.MedianFramesPerSecond.Should().Be(59);
        result.MinFramesPerSecond.Should().Be(58);
        result.MaxFramesPerSecond.Should().Be(60);
        result.OnePercentLowFramesPerSecond.Should().Be(58);
        result.StandardDeviationFramesPerSecond.Should().BeApproximately(1, 0.0001);
        result.PeakWorkingSetBytes.Should().Be(121_000_000);

        using var json = JsonDocument.Parse(result.ToJson());
        json.RootElement.GetProperty("nodeCount").GetInt32().Should().Be(1000);
        json.RootElement.GetProperty("samples").GetArrayLength().Should().Be(2);
        json.RootElement.GetProperty("averageFramesPerSecond").GetDouble().Should().Be(59);
        json.RootElement.GetProperty("medianFramesPerSecond").GetDouble().Should().Be(59);
        json.RootElement.GetProperty("p95FramesPerSecond").GetDouble().Should().BeApproximately(59.9, 0.0001);
        json.RootElement.GetProperty("onePercentLowFramesPerSecond").GetDouble().Should().Be(58);
        json.RootElement.GetProperty("standardDeviationFramesPerSecond").GetDouble().Should().BeApproximately(1, 0.0001);
        json.RootElement.GetProperty("totalRenderedSceneOperations").GetInt64().Should().Be(0);
        json.RootElement.GetProperty("metadata").GetProperty("commit").GetString()
            .Should().NotBeNullOrWhiteSpace();
        json.RootElement.GetProperty("metadata").GetProperty("windowWidth").GetDouble()
            .Should().BeGreaterThanOrEqualTo(0);
    }

    [Fact]
    public void PerfRunResult_DistributionAndSceneOperations_ComputesPercentilesAndEmptySafeDefaults()
    {
        var samples = Enumerable.Range(1, 100)
            .Select(index => new PerfSample(
                1000,
                20260803,
                DateTimeOffset.UtcNow,
                TimeSpan.FromSeconds(1),
                index,
                index,
                200_000_000,
                RenderedSceneOperations: 500))
            .ToArray();
        var result = new PerfRunResult(
            1000,
            20260803,
            DateTimeOffset.UtcNow,
            TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(100),
            samples);
        var empty = new PerfRunResult(
            1000,
            20260803,
            DateTimeOffset.UtcNow,
            TimeSpan.Zero,
            TimeSpan.FromSeconds(1),
            []);

        result.MedianFramesPerSecond.Should().BeApproximately(50.5, 0.0001);
        result.P95FramesPerSecond.Should().BeApproximately(95.05, 0.0001);
        result.OnePercentLowFramesPerSecond.Should().Be(1);
        result.TotalRenderedSceneOperations.Should().Be(50_000);
        result.AverageSceneOperationsPerSecond.Should().BeApproximately(500, 0.0001);

        empty.AverageFramesPerSecond.Should().Be(0);
        empty.MedianFramesPerSecond.Should().Be(0);
        empty.P95FramesPerSecond.Should().Be(0);
        empty.OnePercentLowFramesPerSecond.Should().Be(0);
        empty.StandardDeviationFramesPerSecond.Should().Be(0);
        empty.AverageSceneOperationsPerSecond.Should().Be(0);
    }

    [Fact]
    public void NodeCanvas_SceneOperationRenderCount_TracksAndResetsWithRenderFrameCount()
    {
        using var canvas = new FlowForge.App.Controls.NodeCanvas();

        canvas.RecordSceneOperationRender();
        canvas.RecordSceneOperationRender();
        canvas.SceneOperationRenderCount.Should().Be(2);

        canvas.ResetRenderFrameCount();
        canvas.SceneOperationRenderCount.Should().Be(0);
        canvas.RenderFrameCount.Should().Be(0);
    }

    [Fact]
    public void PerfRunMetadata_Capture_UsesSuppliedHostWindowSize()
    {
        var metadata = PerfRunMetadata.Capture("abc1234", new Size(1200, 760));

        metadata.Commit.Should().Be("abc1234");
        metadata.WindowWidth.Should().Be(1200);
        metadata.WindowHeight.Should().Be(760);
    }

    [Fact]
    public void PerfSamplingOptions_TryParsePerfArguments_ReturnsValidatedOptions()
    {
        var parsed = PerfSamplingOptions.TryParse(
            ["--perf", "--nodes", "250", "--seed=7", "--commit", "abc1234", "--output", "artifacts/perf.json", "--screenshot", "artifacts/perf.png"],
            out var options);

        parsed.Should().BeTrue();
        options.NodeCount.Should().Be(250);
        options.Seed.Should().Be(7);
        options.Commit.Should().Be("abc1234");
        options.OutputPath.Should().Be("artifacts/perf.json");
        options.ScreenshotPath.Should().Be("artifacts/perf.png");
    }

    [Fact]
    public void PerfSamplingOptions_WithoutPerfFlag_ReturnsFalse()
    {
        var parsed = PerfSamplingOptions.TryParse([], out _);

        parsed.Should().BeFalse();
    }
}
