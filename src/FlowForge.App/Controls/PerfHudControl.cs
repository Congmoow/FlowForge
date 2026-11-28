using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Media;
using FlowForge.App.Diagnostics;

namespace FlowForge.App.Controls;

/// <summary>
/// 显示开发模式 FPS、节点数和 WorkingSet64 的透明覆盖层。
/// </summary>
public sealed class PerfHudControl : Border
{
    /// <summary>
    /// 初始化性能 HUD。状态绑定只在采样窗口更新，不订阅画布每帧事件。
    /// </summary>
    public PerfHudControl()
    {
        Background = new SolidColorBrush(Color.Parse("#EBFFFFFF"));
        BorderBrush = new SolidColorBrush(Color.Parse("#CBD5E1"));
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(10);
        Padding = new Thickness(12, 9);
        BoxShadow = new BoxShadows(new BoxShadow
        {
            OffsetX = 0,
            OffsetY = 6,
            Blur = 18,
            Spread = 0,
            Color = Color.Parse("#1A0F172A"),
        });
        IsHitTestVisible = false;
        IsVisible = false;
        Classes.Add("perf-hud");

        var presenter = new TextBlock
        {
            Foreground = new SolidColorBrush(Color.Parse("#1E293B")),
            FontFamily = "Cascadia Code, Consolas, Menlo, monospace",
            FontSize = 11.5,
            LineHeight = 17,
            TextWrapping = TextWrapping.NoWrap,
        };
        presenter.Classes.Add("perf-hud-text");
        presenter.Bind(TextBlock.TextProperty, new Binding(nameof(PerfHudViewModel.DisplayText)));
        Bind(IsVisibleProperty, new Binding(nameof(PerfHudViewModel.IsVisible)));
        Child = presenter;
    }
}
