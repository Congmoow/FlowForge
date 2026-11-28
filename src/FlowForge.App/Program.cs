using Avalonia;
using Avalonia.Rendering.Composition;
using FlowForge.App.Diagnostics;

namespace FlowForge.App;

internal static class Program
{
    // Avalonia 初始化前不要访问 UI 或依赖同步上下文的 API。
    [STAThread]
    public static void Main(string[] args)
    {
        StartupDiagnostics.MarkProcessStart();
        if (WorkflowLoadProbeOptions.TryParse(args, out var loadOptions))
        {
            var result = WorkflowLoadProbe.RunAsync(loadOptions).GetAwaiter().GetResult();
            Console.WriteLine(result.ToJson());
            return;
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Avalonia 设计器也会使用此配置入口。
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(new CompositionOptions { UseRegionDirtyRectClipping = true })
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();
}
