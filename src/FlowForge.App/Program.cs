using Avalonia;
using Avalonia.Rendering.Composition;
using FlowForge.App.Diagnostics;

namespace FlowForge.App;

internal static class Program
{
    // Avalonia 初始化前不要访问 UI 或依赖同步上下文的 API。
    [STAThread]
    public static int Main(string[] args)
    {
        StartupDiagnostics.MarkProcessStart();
        if (WorkflowLoadProbeOptions.TryParse(args, out var loadOptions))
        {
            var result = WorkflowLoadProbe.RunAsync(loadOptions).GetAwaiter().GetResult();
            Console.WriteLine(result.ToJson());
            return result.Passed ? 0 : 1;
        }

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Avalonia 设计器也会使用此配置入口。
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            // Windows 上的二维画布使用 Skia 软渲染，避免额外的 ANGLE 显存映射与驱动工作集。
            .With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.Software] })
            .With(new CompositionOptions { UseRegionDirtyRectClipping = true })
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();
}
