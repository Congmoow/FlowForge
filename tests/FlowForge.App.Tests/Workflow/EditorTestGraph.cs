using FlowForge.App.Services;
using FlowForge.App.ViewModels;
using FlowForge.Core.Serialization;

namespace FlowForge.App.Tests;

internal static class EditorTestGraph
{
    internal static MainWindowViewModel Create(IWorkflowRunner runner, IWorkflowFileService? files = null)
    {
        var registry = NodeRegistry.CreateDefault();
        var editor = new MainWindowViewModel(runner, files ?? new AvaloniaWorkflowFileService(), registry);
        var csv = registry.GetDefinition("core.datasource.csv");
        var console = registry.GetDefinition("core.sink.console");
        var source = new NodeViewModel(csv.Create(Guid.Parse("11111111-1111-1111-1111-111111111111")), csv, 96, 80);
        var sink = new NodeViewModel(console.Create(Guid.Parse("22222222-2222-2222-2222-222222222222")), console, 420, 120);
        editor.Canvas.ReplaceContents([source, sink], [new EdgeViewModel(Guid.NewGuid(), source.Outputs[0], sink.Inputs[0])]);
        return editor;
    }
}
