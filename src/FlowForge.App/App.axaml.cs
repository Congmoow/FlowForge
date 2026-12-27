using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using System.Diagnostics;
using FlowForge.App.Diagnostics;
using FlowForge.App.Services;
using FlowForge.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using ReactiveUI;
using ReactiveUI.Primitives.Concurrency;

namespace FlowForge.App;

/// <summary>
/// FlowForge Avalonia 应用入口。
/// </summary>
public partial class App : Application
{
    private ServiceProvider? serviceProvider;

    /// <inheritdoc />
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    /// <inheritdoc />
    public override void OnFrameworkInitializationCompleted()
    {
        // ReactiveUI 28 默认使用通用调度器。命令完成和可用状态必须回到 Avalonia 线程。
        RxSchedulers.MainThreadScheduler = new SynchronizationContextSequencer(
            SynchronizationContext.Current ?? new AvaloniaSynchronizationContext());
        var services = new ServiceCollection();
        services.AddFlowForgeApp();
        serviceProvider = services.BuildServiceProvider();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = serviceProvider.GetRequiredService<MainWindow>();
            var pluginService = serviceProvider.GetRequiredService<IPluginService>();
            desktop.Exit += (_, _) => serviceProvider.Dispose();
            _ = LoadPluginsAsync(desktop.MainWindow, pluginService);

            var frameworkInitMs = StartupDiagnostics.ElapsedMilliseconds();
            Trace.WriteLine($"启动框架初始化完成：{frameworkInitMs:F1} ms。");

            try
            {
                var args = desktop.Args ?? Array.Empty<string>();
                var startupProbe = StartupProbeOptions.TryParse(args, out var startupOptions);
                if (startupProbe)
                {
                    var outputPath = startupOptions.OutputPath
                        ?? Path.Combine("artifacts", "perf", "startup.json");
                    desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                    desktop.MainWindow.Opened += (_, _) =>
                        StartStartupProbe(desktop, desktop.MainWindow, frameworkInitMs, startupOptions with { OutputPath = outputPath });
                }
                else
                {
                    desktop.MainWindow.Opened += (_, _) =>
                    {
                        var openedMs = StartupDiagnostics.ElapsedMilliseconds();
                        StartupDiagnostics.Record(frameworkInitMs, openedMs, desktop.MainWindow.Bounds.Size);
                        Trace.WriteLine($"主窗口可交互耗时：{openedMs:F1} ms（初始化 {frameworkInitMs:F1} ms）。");
                    };
                }

                if (PerfSamplingOptions.TryParse(args, out var parsedOptions))
                {
                    var options = parsedOptions with
                    {
                        OutputPath = parsedOptions.OutputPath
                            ?? Path.Combine("artifacts", "perf", $"fps-{parsedOptions.NodeCount}.json"),
                    };
                    desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                    desktop.MainWindow.Opened += (_, _) => StartPerfRun(desktop, desktop.MainWindow, options);
                }
                else if (!startupProbe && desktop.MainWindow.DataContext is MainWindowViewModel editor)
                {
                    desktop.MainWindow.Opened += (_, _) => ((System.Windows.Input.ICommand)editor.ExampleCommand).Execute(null);
                }
            }
            catch (Exception error)
            {
                Trace.TraceError("解析性能模式参数失败：{0}", error);
                desktop.TryShutdown(2);
                return;
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static void StartStartupProbe(
        IClassicDesktopStyleApplicationLifetime desktop,
        Window window,
        double frameworkInitMs,
        StartupProbeOptions options)
    {
        _ = RunStartupProbeAsync(desktop, window, frameworkInitMs, options);
    }

    private static async Task RunStartupProbeAsync(
        IClassicDesktopStyleApplicationLifetime desktop,
        Window window,
        double frameworkInitMs,
        StartupProbeOptions options)
    {
        try
        {
            var openedMs = StartupDiagnostics.ElapsedMilliseconds();
            var result = StartupDiagnostics.Record(
                frameworkInitMs,
                openedMs,
                window.Bounds.Size,
                options.Commit);
            if (!string.IsNullOrWhiteSpace(options.OutputPath))
            {
                await result.WriteJsonAsync(options.OutputPath);
            }

            Trace.WriteLine(
                $"冷启动探针完成：初始化={result.FrameworkInitializationMs:F1} ms，" +
                $"窗口可交互={result.WindowOpenedMs:F1} ms，预算=<{result.BudgetMs:F0} ms，通过={result.Passed}。");
            desktop.TryShutdown(result.Passed ? 0 : 1);
        }
        catch (Exception error)
        {
            Trace.TraceError("冷启动探针失败：{0}", error);
            desktop.TryShutdown(1);
        }
    }

    private static async Task LoadPluginsAsync(Window window, IPluginService pluginService)
    {
        try
        {
            var report = await pluginService.LoadAsync();
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (window.DataContext is MainWindowViewModel viewModel)
                {
                    viewModel.ApplyPluginLoadReport(report);
                }
            });
        }
        catch (Exception error)
        {
            Trace.TraceError("异步加载插件失败：{0}", error);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (window.DataContext is MainWindowViewModel viewModel)
                {
                    viewModel.ReportPluginLoadFailure(error);
                }
            });
        }
    }

    private static void StartPerfRun(
        IClassicDesktopStyleApplicationLifetime desktop,
        Window window,
        PerfSamplingOptions options)
    {
        _ = RunPerfAsync(desktop, window, options);
    }

    private static async Task RunPerfAsync(
        IClassicDesktopStyleApplicationLifetime desktop,
        Window window,
        PerfSamplingOptions options)
    {
        try
        {
            if (window is not MainWindow mainWindow
                || mainWindow.DataContext is not MainWindowViewModel viewModel)
            {
                throw new InvalidOperationException("性能模式缺少主窗口 ViewModel。");
            }

            var runOptions = PerfRunOptions.From(options);
            if (runOptions.ShowHud)
            {
                viewModel.PerfHud.Start(runOptions);
            }

            var scenario = StressScenarioGenerator.Create(viewModel.Canvas, options.NodeCount, options.Seed);
            var result = await PerfScenarioRunner.RunAsync(
                mainWindow.CanvasControl,
                scenario,
                runOptions,
                new Progress<PerfSample>(viewModel.PerfHud.ApplySample),
                windowSize: window.Bounds.Size);
            viewModel.PerfHud.Complete(result);
            if (!string.IsNullOrWhiteSpace(options.ScreenshotPath))
            {
                mainWindow.CanvasControl.Viewport.Reset();
                await Dispatcher.UIThread.InvokeAsync(window.UpdateLayout, DispatcherPriority.Background);
                PerfScreenshotExporter.Save(window, options.ScreenshotPath);
            }
            Trace.WriteLine(
                $"性能采样完成：节点={result.NodeCount}，平均 FPS={result.AverageFramesPerSecond:F2}，" +
                $"峰值内存={result.PeakWorkingSetBytes} bytes，样本={result.Samples.Count}。");
            desktop.TryShutdown(result.Passed ? 0 : 1);
        }
        catch (Exception error)
        {
            if (window is MainWindow mainWindow
                && mainWindow.DataContext is MainWindowViewModel viewModel)
            {
                viewModel.PerfHud.Fail(error);
            }

            Trace.TraceError("性能采样失败：{0}", error);
            desktop.TryShutdown(1);
        }
    }
}
