using Avalonia.Controls;
using Avalonia.Input;
using FlowForge.App.ViewModels;

namespace FlowForge.App.Views.Toolbox;

/// <summary>支持搜索、键盘和双击添加的节点库。</summary>
public partial class NodeLibraryView : UserControl
{
    /// <summary>初始化节点库视图。</summary>
    public NodeLibraryView() => InitializeComponent();

    internal event Action<NodeTemplateViewModel>? AddRequested;

    internal void FocusSearch() => SearchBox.Focus();

    private void SearchKeyDown(object? sender, KeyEventArgs args)
    {
        if (args.Key == Key.Escape)
        {
            SearchBox.Clear();
            args.Handled = true;
        }
        else if (args.Key == Key.Down)
        {
            NodeTemplates.Focus();
            args.Handled = true;
        }
        else
        {
            TemplateKeyDown(sender, args);
        }
    }

    private void TemplateKeyDown(object? sender, KeyEventArgs args)
    {
        if (args.Key == Key.Enter && NodeTemplates.SelectedItem is NodeTemplateViewModel selected)
        {
            AddRequested?.Invoke(selected);
            args.Handled = true;
        }
    }

    private void TemplateDoubleTapped(object? sender, TappedEventArgs args)
    {
        if (args.Source is Control { DataContext: NodeTemplateViewModel selected })
        {
            AddRequested?.Invoke(selected);
            args.Handled = true;
        }
    }
}
