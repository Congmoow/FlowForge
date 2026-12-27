using Avalonia.Controls;
using Avalonia.Interactivity;
using FlowForge.App.ViewModels;

namespace FlowForge.App.Views.PropertyPanel;

/// <summary>展示工作流概览、节点配置及连线信息。</summary>
public partial class PropertyPanelView : UserControl
{
    /// <summary>初始化属性面板。</summary>
    public PropertyPanelView() => InitializeComponent();

    internal event Action<NodeViewModel>? NodeRequested;

    private void SelectNode(object? sender, RoutedEventArgs args)
    {
        if (sender is Button { DataContext: NodeViewModel node })
        {
            NodeRequested?.Invoke(node);
        }
    }
}
