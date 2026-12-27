using System.Reactive.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FlowForge.App;
using FlowForge.App.Controls;
using FlowForge.App.Diagnostics;
using FlowForge.App.Services;
using FlowForge.App.ViewModels;

namespace FlowForge.Desktop.Smoke;

/// <summary>只在有桌面会话时显式执行，使用产品窗口和真实离线工作流。</summary>
internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var folder = Path.GetFullPath(args.FirstOrDefault() ?? "artifacts/desktop");
        var record = args.Contains("--record", StringComparer.Ordinal);
        return App.Program.BuildAvaloniaApp()
            .AfterSetup(builder => Dispatcher.UIThread.Post(() => _ = InspectAsync(folder, record), DispatcherPriority.Background))
            .StartWithClassicDesktopLifetime([]);
    }

    private static async Task InspectAsync(string folder, bool record)
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            throw new InvalidOperationException("需要桌面应用生命周期。");
        }

        var result = 1;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var window = (MainWindow)desktop.MainWindow!;
            var editor = (MainWindowViewModel)window.DataContext!;
            while (editor.IsBusy || !editor.HasNodes)
            {
                await Task.Delay(20, timeout.Token);
            }

            await CaptureAsync(window, folder, "start");
            Check(window.Icon is not null && window.Title == $"{editor.DocumentName} — FlowForge", "原生标题栏缺少文档名或应用图标。");
            Check(!window.GetVisualDescendants().OfType<TextBlock>().Any(text =>
                text.IsEffectivelyVisible && (text.Text == editor.ApplicationName || text.Text == editor.DocumentName)),
                "工作区重复显示了标题栏内容。");
            var rows = window.GetVisualDescendants().OfType<ListBoxItem>()
                .Where(row => row.IsEffectivelyVisible && row.DataContext is NodeTemplateViewModel && row.Bounds.Height > 0);
            Check(rows.Any(), "界面未呈现可见的节点模板。");
            var run = window.FindControl<Button>("RunButton")!;
            Check(run.IsEffectivelyEnabled && run.IsEffectivelyVisible && run.Command == editor.RunCommand, "运行按钮没有绑定到首屏工作流。");
            Check(editor.IsExample && editor.Canvas.Nodes.Count == 3, "未加载随包示例。");
            Check(window.CanvasControl.RetainedVisuals.Count == 5, "未显示完整的示例节点与连线。");
            if (record)
            {
                await new DemoRecording(window, editor, folder).RecordAsync(timeout.Token);
                result = 0;
                return;
            }
            var canvas = window.CanvasControl;
            var nodeCenter = editor.Canvas.Nodes[0].Position + new Vector(110, 48);
            foreach (var point in new[] { nodeCenter, editor.Canvas.Nodes[0].Outputs[0].AnchorPoint, nodeCenter - new Vector(0, 120) })
            {
                var pointer = canvas.TranslatePoint(canvas.Viewport.Transform.WorldToView(point), window);
                var hit = pointer is null ? null : window.InputHitTest(pointer.Value);
                Check(ReferenceEquals(hit, canvas), $"画布 {point} 无法接收指针，命中控件为 {hit?.GetType().Name}。");
            }

            run.Command!.Execute(null);
            while (editor.IsRunning || !editor.Inspector.IsExpanded)
            {
                await Task.Delay(20, timeout.Token);
            }

            Check(editor.Inspector.Output.Contains("FF-1043", StringComparison.Ordinal), "订单输出缺失。");
            await CaptureAsync(window, folder, "success");
            var first = editor.Canvas.Nodes[0];
            var original = first.Position;
            var destination = nodeCenter + new Vector(16, 50);
            Drag(window, nodeCenter, destination);
            Check(Math.Abs(first.Position.X - original.X - 16) < 0.01 && Math.Abs(first.Position.Y - original.Y - 50) < 0.01,
                $"缩放后拖动偏移错误，实际从 {original} 移动到 {first.Position}。");
            await editor.UndoCommand.Execute().ToTask(timeout.Token);
            Check(first.Position == original && !editor.HasChanges, "撤销拖动未恢复保存点。");
            var edge = editor.Canvas.Edges[0];
            editor.Canvas.DeleteEdgeCommand.Execute(edge.Id);
            Drag(window, edge.Source.AnchorPoint, edge.Target!.AnchorPoint);
            Check(editor.Canvas.Edges.Count == 2, "拖动端口未连接下游。");
            await editor.UndoCommand.Execute().ToTask(timeout.Token);
            await editor.UndoCommand.Execute().ToTask(timeout.Token);
            Check(!editor.HasChanges, "恢复连线后仍有未保存编辑。");
            CheckDrop(window, editor);
            await editor.UndoCommand.Execute().ToTask(timeout.Token);
            Drag(window, nodeCenter, nodeCenter);
            await CaptureAsync(window, folder, "properties");
            Check(window.GetVisualDescendants().OfType<NumericUpDown>().Any(c => c.IsEffectivelyVisible), "批大小编辑器不可见。");

            Check(window.GetVisualDescendants().OfType<ComboBox>().Any(combo => combo.SelectedItem as string == "是"), "布尔配置未选中当前值。");
            window.Width = 960;
            window.Height = 600;
            await CaptureAsync(window, folder, "compact");
            var search = window.GetVisualDescendants().OfType<TextBox>().Single(control => control.Name == "SearchBox");
            search.Text = "json";
            await CaptureAsync(window, folder, "search");
            Check(editor.Toolbox.Templates.Count == 1, "搜索未生效。");
            search.Clear();
            editor.Canvas.DeleteNodeCommand.Execute(first.Id);
            await editor.RunCommand.Execute().ToTask(timeout.Token);
            Check(editor.Inspector.HasError && editor.Canvas.SelectedNode?.TypeId == "core.transform.foreach", "断开输入后未定位第一个异常节点。");
            await CaptureAsync(window, folder, "failed");
            Check(run.IsEffectivelyEnabled, "运行失败后不能重试。");

            var pending = editor.NewCommand.Execute().ToTask(timeout.Token);
            while (desktop.Windows.Count < 2)
            {
                await Task.Delay(20, timeout.Token);
            }

            var dialog = desktop.Windows.Single(item => item != window);
            Check(dialog.Title == "未保存的修改", "切换文档时未确认未保存的编辑。");
            dialog.Close(UnsavedChangesChoice.Cancel);
            await pending;
            Check(editor.HasChanges && editor.Canvas.Nodes.Count == 2, "取消后丢失了节点或撤销记录。");
            await editor.UndoCommand.Execute().ToTask(timeout.Token);
            Check(!editor.HasChanges && editor.Canvas.Edges.Count == 2, "撤销未恢复示例。");
            await editor.RunCommand.Execute().ToTask(timeout.Token);
            Check(!editor.Inspector.HasError && editor.Inspector.Metrics.Contains("3/3", StringComparison.Ordinal),
                "恢复连线后仍然无法重新运行。");
            await editor.NewCommand.Execute().ToTask(timeout.Token);
            await CaptureAsync(window, folder, "empty");
            Check(!run.IsEffectivelyEnabled && window.CanvasControl.RetainedVisuals.Count == 0, "空白工作流仍可运行或残留旧节点。");
            result = 0;
            Console.WriteLine("桌面检查通过。");
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
        }
        finally
        {
            desktop.Shutdown(result);
        }
    }

    private static void Drag(MainWindow window, Point start, Point end)
    {
        var canvas = window.CanvasControl;
        var transform = canvas.Viewport.Transform;
        var from = canvas.TranslatePoint(transform.WorldToView(start), window)!.Value;
        var to = canvas.TranslatePoint(transform.WorldToView(end), window)!.Value;
        using var pointer = new Pointer(42, PointerType.Mouse, true);
        var pressed = new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed);
        var moving = new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other);
        var released = new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased);
        canvas.RaiseEvent(new PointerPressedEventArgs(canvas, pointer, window, from, 1, pressed, KeyModifiers.None, 1));
        canvas.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, canvas, pointer, window, to, 2, moving, KeyModifiers.None));
        canvas.RaiseEvent(new PointerReleasedEventArgs(canvas, pointer, window, to, 3, released, KeyModifiers.None, MouseButton.Left));
    }

    private static void CheckDrop(MainWindow window, MainWindowViewModel editor)
    {
        var canvas = window.CanvasControl;
        var position = new Point(36, 46);
        var count = editor.Canvas.Nodes.Count;
        using var other = new DataTransfer();
        other.Add(DataTransferItem.CreateText("外部文本"));
        canvas.RaiseEvent(new DragEventArgs(DragDrop.DropEvent, other, canvas, position, KeyModifiers.None));
        Check(editor.Canvas.Nodes.Count == count, "外部拖放不应创建节点。");
        using var data = new DataTransfer();
        var template = editor.Toolbox.Templates.Single(item => item.TypeId == "core.datasource.text");
        data.Add(DataTransferItem.Create(ToolboxListBox.DragNodeTemplateFormat, template));
        canvas.RaiseEvent(new DragEventArgs(DragDrop.DropEvent, data, canvas, position, KeyModifiers.None));
        Check(editor.Canvas.Nodes.Count == count + 1 && editor.Canvas.Nodes[^1].TypeId == template.TypeId,
            "节点库投放未创建当前模板。");
    }

    private static async Task CaptureAsync(MainWindow window, string folder, string name)
    {
        await Task.Delay(200);
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            var viewport = window.CanvasControl.Viewport;
            Console.WriteLine($"{name}  窗口 {window.Bounds.Size}  画布 {viewport.ViewSize}  缩放 {viewport.Transform.Zoom:P0}");
            PerfScreenshotExporter.Save(window, Path.Combine(folder, name + ".png"));
        }, DispatcherPriority.Background);
    }

    private static void Check(bool passed, string message)
    {
        if (!passed)
        {
            throw new InvalidOperationException(message);
        }
    }
}
