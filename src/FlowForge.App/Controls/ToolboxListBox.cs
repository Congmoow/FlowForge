using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using FlowForge.App.ViewModels;

namespace FlowForge.App.Controls;

/// <summary>
/// 支持从节点库拖拽节点模板的列表控件。
/// </summary>
public sealed class ToolboxListBox : ListBox
{
    /// <inheritdoc />
    protected override Type StyleKeyOverride => typeof(ListBox);

    /// <summary>
    /// 拖拽数据格式。
    /// </summary>
    public static DataFormat<NodeTemplateViewModel> DragNodeTemplateFormat { get; } =
        DataFormat.CreateInProcessFormat<NodeTemplateViewModel>("flowforge-node-template");

    private Point dragStartPoint;
    private (PointerPressedEventArgs Press, NodeTemplateViewModel Template)? pendingDrag;

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        pendingDrag = null;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed ||
            FindTemplateFromSource(e.Source) is not { } template)
        {
            return;
        }

        dragStartPoint = e.GetPosition(this);
        pendingDrag = (e, template);
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        pendingDrag = null;
        base.OnPointerReleased(e);
    }

    /// <inheritdoc />
    protected override async void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        if (pendingDrag is not { } drag || drag.Press.Pointer != e.Pointer)
        {
            return;
        }

        var point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed)
        {
            pendingDrag = null;
            return;
        }

        var currentPoint = e.GetPosition(this);
        var delta = currentPoint - dragStartPoint;
        if (Math.Abs(delta.X) < 4 && Math.Abs(delta.Y) < 4)
        {
            return;
        }

        pendingDrag = null;
        using var data = new DataTransfer();
        data.Add(DataTransferItem.Create(DragNodeTemplateFormat, drag.Template));
        await DragDrop.DoDragDropAsync(drag.Press, data, DragDropEffects.Copy);
    }

    private static NodeTemplateViewModel? FindTemplateFromSource(object? source)
    {
        return source switch
        {
            StyledElement { DataContext: NodeTemplateViewModel template } => template,
            _ => null,
        };
    }
}
