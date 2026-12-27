using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FlowForge.App.Canvas;
using FlowForge.App.Controls;
using FlowForge.App.ViewModels;

namespace FlowForge.App;

/// <summary>
/// FlowForge 主窗口。
/// </summary>
public partial class MainWindow : Window
{
    private bool closingConfirmed;
    private bool checkingChanges;
    private ViewportTransform? fitted;
    private double zoom = 1;

    /// <summary>
    /// 创建供 XAML 设计器使用的主窗口实例。
    /// </summary>
    public MainWindow()
        : this(new MainWindowViewModel())
    {
    }

    /// <summary>
    /// 创建绑定到根 ViewModel 的主窗口实例。
    /// </summary>
    /// <param name="viewModel">主窗口根 ViewModel。</param>
    public MainWindow(MainWindowViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        Library.AddRequested += AddTemplate;
        Properties.NodeRequested += LocateNode;
        PerfCanvas.Viewport.Changed += OnViewportChanged;
        PerfCanvas.SizeChanged += (_, _) =>
        {
            if (fitted == PerfCanvas.Viewport.Transform)
            {
                Fit();
            }
        };
        viewModel.DocumentReplaced += OnDocumentReplaced;
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        Closing += OnWindowClosing;
        Closed += (_, _) =>
        {
            viewModel.DocumentReplaced -= OnDocumentReplaced;
            PerfCanvas.Dispose();
        };
    }

    /// <summary>
    /// 获取用于开发模式性能采样的真实画布控件。
    /// </summary>
    public NodeCanvas CanvasControl => PerfCanvas;

    /// <inheritdoc />
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Classes.Set("compact", e.NewSize.Width < 1100);
        Classes.Set("short", e.NewSize.Height < 680);
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.KeyModifiers != KeyModifiers.Control)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.D0:
                Fit();
                break;
            case Key.D1:
                SetZoom(1);
                break;
            case Key.F:
                Library.FocusSearch();
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void OnViewportChanged(object? sender, EventArgs args)
    {
        var value = PerfCanvas.Viewport.Transform.Zoom;
        if (value != zoom)
        {
            zoom = value;
            ZoomLevel.Text = $"{Math.Round(zoom * 100)}%";
        }
    }

    private void OnDocumentReplaced(object? sender, EventArgs args) => Fit();

    private void OnPreviewKeyDown(object? sender, KeyEventArgs args)
    {
        if (args.Key == Key.F5 || (args.KeyModifiers.HasFlag(KeyModifiers.Control) && args.Key is Key.N or Key.O or Key.S))
        {
            CommitFocusedEditor();
        }
    }

    private void CommitFocusedEditor()
    {
        if (FocusManager?.GetFocusedElement() is Control control &&
            control.FindAncestorOfType<ConfigFieldEditor>() is not null)
        {
            PerfCanvas.Focus();
        }
    }

    private void Fit()
    {
        PerfCanvas.FitToContent();
        fitted = PerfCanvas.Viewport.Transform;
    }

    private void SetZoom(double value)
    {
        fitted = null;
        PerfCanvas.Viewport.ZoomAt(new Rect(PerfCanvas.Bounds.Size).Center, value);
    }

    private void ZoomIn(object? sender, RoutedEventArgs args) => SetZoom(zoom * 1.2);

    private void ZoomOut(object? sender, RoutedEventArgs args) => SetZoom(zoom / 1.2);

    private void ResetZoom(object? sender, RoutedEventArgs args) => SetZoom(1);

    private void FitCanvas(object? sender, RoutedEventArgs args) => Fit();

    private void FocusSearch(object? sender, RoutedEventArgs args) => Library.FocusSearch();

    private void ToggleOutput(object? sender, RoutedEventArgs args)
    {
        if (DataContext is MainWindowViewModel editor)
        {
            editor.Inspector.IsExpanded = !editor.Inspector.IsExpanded;
        }
    }

    private void LocateNode(NodeViewModel node)
    {
        if (PerfCanvas.Canvas is not { } canvas)
        {
            return;
        }

        canvas.SelectNodeCommand.Execute(new SelectNodeRequest(node.Id, SelectionGesture.Replace));
        var bounds = CanvasCulling.NodeBounds(node.Position);
        if (!PerfCanvas.Viewport.WorldBounds.Contains(bounds))
        {
            PerfCanvas.Viewport.Fit(bounds);
        }

        PerfCanvas.Focus();
    }

    private void AddTemplate(NodeTemplateViewModel template)
    {
        if (DataContext is not MainWindowViewModel { IsBusy: false, IsRunning: false } editor)
        {
            return;
        }

        var canvas = editor.Canvas;
        var center = PerfCanvas.Viewport.WorldBounds.Center;
        var position = new Point(center.X - PortViewModel.NodeWidth / 2, center.Y - PortViewModel.NodeHeight / 2);
        while (canvas.Nodes.Any(node => Math.Abs(node.Position.X - position.X) < 24 && Math.Abs(node.Position.Y - position.Y) < 24))
        {
            position += new Vector(32, 32);
        }

        canvas.AddNodeFromTemplateCommand.Execute(new AddNodeFromTemplateRequest(template, position));
        LocateNode(canvas.Nodes[^1]);
    }

    private async void OnWindowClosing(object? sender, WindowClosingEventArgs args)
    {
        CommitFocusedEditor();
        if (closingConfirmed || DataContext is not MainWindowViewModel editor ||
            (!editor.HasChanges && !editor.PropertyPanel.HasTemporarySecrets && !editor.PropertyPanel.HasPendingEdits
            && !editor.IsRunning && !editor.IsBusy))
        {
            return;
        }

        args.Cancel = true;
        if (checkingChanges)
        {
            return;
        }

        checkingChanges = true;
        try
        {
            closingConfirmed = await editor.TryCloseAsync();
            if (closingConfirmed)
            {
                Dispatcher.UIThread.Post(Close);
            }
        }
        finally
        {
            checkingChanges = false;
        }
    }
}
