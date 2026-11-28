using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using FlowForge.App.Controls;
using FlowForge.App.ViewModels;

namespace FlowForge.App;

/// <summary>
/// FlowForge 主窗口。
/// </summary>
public partial class MainWindow : Window
{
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
        CanvasControl.Viewport.Changed += OnViewportChanged;
        ActualThemeVariantChanged += OnActualThemeVariantChanged;
        Closed += OnWindowClosed;
        UpdateZoomReadout();
        UpdateThemeTogglePresentation();
    }

    /// <summary>
    /// 获取用于开发模式性能采样的真实画布控件。
    /// </summary>
    public NodeCanvas CanvasControl => this.FindControl<NodeCanvas>("PerfCanvas")
        ?? throw new InvalidOperationException("主窗口缺少画布控件。");

    private void OnToggleThemeClick(object? sender, RoutedEventArgs e)
    {
        var nextTheme = ActualThemeVariant == ThemeVariant.Dark
            ? ThemeVariant.Light
            : ThemeVariant.Dark;
        if (Application.Current is { } app)
        {
            app.RequestedThemeVariant = nextTheme;
        }
        else
        {
            RequestedThemeVariant = nextTheme;
        }

        UpdateThemeTogglePresentation();
    }

    private void OnClearSearchClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            viewModel.Toolbox.SearchQuery = string.Empty;
        }
    }

    private void OnZoomInClick(object? sender, RoutedEventArgs e)
    {
        CanvasControl.ZoomIn();
    }

    private void OnZoomOutClick(object? sender, RoutedEventArgs e)
    {
        CanvasControl.ZoomOut();
    }

    private void OnResetViewClick(object? sender, RoutedEventArgs e)
    {
        CanvasControl.ResetView();
    }

    private void OnViewportChanged(object? sender, EventArgs e)
    {
        UpdateZoomReadout();
    }

    private void OnActualThemeVariantChanged(object? sender, EventArgs e)
    {
        UpdateThemeTogglePresentation();
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        CanvasControl.Viewport.Changed -= OnViewportChanged;
        ActualThemeVariantChanged -= OnActualThemeVariantChanged;
        Closed -= OnWindowClosed;
    }

    private void UpdateZoomReadout()
    {
        if (this.FindControl<TextBlock>("ZoomPercentText") is { } zoomText)
        {
            var percent = (int)Math.Round(CanvasControl.Viewport.Transform.Zoom * 100);
            zoomText.Text = string.Create(CultureInfo.InvariantCulture, $"{percent}%");
        }
    }

    private void UpdateThemeTogglePresentation()
    {
        var isDark = ActualThemeVariant == ThemeVariant.Dark;
        CanvasControl.SetDarkTheme(isDark);
        if (this.FindControl<TextBlock>("ThemeToggleLabel") is { } label)
        {
            label.Text = isDark ? "浅色" : "深色";
        }

        if (this.FindControl<PathIcon>("ThemeToggleIcon") is { } icon
            && this.TryFindResource(isDark ? "IconSun" : "IconMoon", out var resource)
            && resource is Geometry geometry)
        {
            icon.Data = geometry;
        }
    }
}
