using System.Globalization;
using System.Reactive.Threading.Tasks;
using Avalonia;
using Avalonia.Threading;
using FlowForge.App;
using FlowForge.App.Diagnostics;
using FlowForge.App.ViewModels;

namespace FlowForge.Desktop.Smoke;

/// <summary>从真实窗口导出操作关键帧。时间轴使用十分之一秒，停留时间仅供观众阅读。</summary>
internal sealed class DemoRecording(MainWindow window, MainWindowViewModel editor, string folder)
{
    private readonly List<string> manifest = ["ffconcat version 1.0"];
    private int frameIndex;
    private int ticks;

    internal async Task RecordAsync(CancellationToken cancellationToken)
    {
        var canvas = editor.Canvas;
        var first = canvas.Nodes[0];
        var middle = canvas.Nodes[1];
        await CaptureAsync(22);
        canvas.SelectNodeCommand.Execute(new SelectNodeRequest(first.Id, SelectionGesture.Replace));
        await CaptureAsync(28);
        canvas.SelectNodeCommand.Execute(new SelectNodeRequest(middle.Id, SelectionGesture.Replace));
        await CaptureAsync(12);

        var origin = middle.Position;
        for (var step = 1; step <= 14; step++)
        {
            var y = origin.Y - 84 * Ease(step, 14);
            canvas.MoveNodeCommand.Execute(new MoveNodeRequest(middle.Id, new Vector(0, y - middle.Position.Y)));
            await CaptureAsync(1);
        }

        canvas.CommitNodeMove(new Dictionary<NodeViewModel, Point> { [middle] = origin });
        canvas.ClearSelectionCommand.Execute(null);
        await CaptureAsync(11);
        await editor.RunCommand.Execute().ToTask(cancellationToken);
        VerifySuccess();
        await CaptureAsync(35);

        var edge = canvas.Edges[0];
        canvas.SelectEdgeCommand.Execute(edge.Id);
        await CaptureAsync(13);
        canvas.DeleteSelectionCommand.Execute(null);
        await CaptureAsync(12);
        await editor.RunCommand.Execute().ToTask(cancellationToken);
        if (!editor.Inspector.HasError || canvas.SelectedNode != middle)
        {
            throw new InvalidOperationException("未能复现预期的端口诊断。");
        }

        await CaptureAsync(31);
        var from = edge.Source.AnchorPoint;
        var to = edge.Target!.AnchorPoint;
        canvas.BeginEdgeDragCommand.Execute(new BeginEdgeDragRequest(edge.Source, from));
        for (var step = 1; step <= 16; step++)
        {
            var t = Ease(step, 16);
            var point = new Point(from.X + t * (to.X - from.X), from.Y - 45 * Math.Sin(Math.PI * t));
            canvas.UpdateEdgeDragCommand.Execute(point);
            canvas.PreviewEdgeTargetCommand.Execute(step == 16 ? edge.Target : null);
            await CaptureAsync(1);
        }

        canvas.CompleteEdgeDragCommand.Execute(edge.Target);
        canvas.ClearSelectionCommand.Execute(null);
        await CaptureAsync(11);
        await editor.RunCommand.Execute().ToTask(cancellationToken);
        VerifySuccess();
        await CaptureAsync(29);
        await editor.UndoCommand.Execute().ToTask(cancellationToken);
        await editor.UndoCommand.Execute().ToTask(cancellationToken);
        await editor.UndoCommand.Execute().ToTask(cancellationToken);
        if (editor.HasChanges || middle.Position != origin)
        {
            throw new InvalidOperationException("演示结束前未恢复原始工作流。");
        }

        await editor.RunCommand.Execute().ToTask(cancellationToken);
        VerifySuccess();
        await CaptureAsync(300 - ticks);
        manifest.Add(manifest[^2]);
        await File.WriteAllLinesAsync(Path.Combine(folder, "frames.ffconcat"), manifest, cancellationToken);
    }

    private void VerifySuccess()
    {
        if (editor.Inspector.HasError || !editor.Inspector.Output.Contains("FF-1043", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("示例运行未产生全部订单。");
        }
    }

    private async Task CaptureAsync(int duration)
    {
        var name = $"frame-{frameIndex++:000}.png";
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            window.UpdateLayout();
            PerfScreenshotExporter.Save(window, Path.Combine(folder, name));
        }, DispatcherPriority.Background);
        manifest.Add($"file '{name}'");
        manifest.Add("duration " + (duration / 10.0).ToString("F1", CultureInfo.InvariantCulture));
        ticks += duration;
    }

    private static double Ease(int step, int total) => (1 - Math.Cos(Math.PI * step / total)) / 2;
}
