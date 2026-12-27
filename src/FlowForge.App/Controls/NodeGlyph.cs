using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using FlowForge.App.Canvas;

namespace FlowForge.App.Controls;

/// <summary>节点库、属性面板及画布共用的节点类型图标。</summary>
public sealed class NodeGlyph : Control
{
    /// <summary>要显示图标的稳定节点类型标识。</summary>
    public static readonly StyledProperty<string?> TypeIdProperty =
        AvaloniaProperty.Register<NodeGlyph, string?>(nameof(TypeId));

    static NodeGlyph()
    {
        AffectsRender<NodeGlyph>(TypeIdProperty);
    }

    /// <summary>当前节点类型标识。</summary>
    public string? TypeId
    {
        get => GetValue(TypeIdProperty);
        set => SetValue(TypeIdProperty, value);
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        Draw(context, TypeId, default, Math.Min(Bounds.Width, Bounds.Height));
    }

    internal static void Draw(DrawingContext context, string? typeId, Point topLeft, double size)
    {
        var icon = Icons.GetValueOrDefault(typeId ?? string.Empty, Plugin);
        var scale = size / 32;
        using var transform = context.PushTransform(new Matrix(scale, 0, 0, scale, topLeft.X, topLeft.Y));
        context.DrawRectangle(icon.Background, null, new Rect(0, 0, 32, 32), 8, 8);
        context.DrawGeometry(null, icon.Stroke, icon.Geometry);
    }

    private static readonly Glyph Plugin = new("#E9EDF3", "#53627C",
        "M16 6 L25 11 L25 21 L16 26 L7 21 L7 11 Z M7 11 L16 16 L25 11 M16 16 V26");

    private static readonly Dictionary<string, Glyph> Icons = new(StringComparer.Ordinal)
    {
        ["core.datasource.csv"] = Source("M9 8 H23 Q25 8 25 10 V22 Q25 24 23 24 H9 Q7 24 7 22 V10 Q7 8 9 8 Z M7 13 H25 M7 18.5 H25 M13 13 V24 M19 13 V24"),
        ["core.datasource.text"] = Source("M10 6 H18 L23 11 V26 H9 V6 Z M18 6 V12 H23 M12.5 16 H19.5 M12.5 20 H18"),
        ["core.transform.json-parse"] = Transform("M13 7 Q10 7 10 10 V13 Q10 16 7 16 Q10 16 10 19 V22 Q10 25 13 25 M19 7 Q22 7 22 10 V13 Q22 16 25 16 Q22 16 22 19 V22 Q22 25 19 25 M16 13 V14 M16 18 V19"),
        ["core.transform.text-concat"] = Transform("M6 9 H17 M11.5 9 V23 M8.5 23 H14.5 M17 16 H26 M21.5 11.5 V20.5"),
        ["core.transform.foreach"] = Transform("M6.5 15 V13 Q6.5 10 10 10 H24 M20 6 L24 10 L20 14 M25.5 17 V19 Q25.5 22 22 22 H8 M12 18 L8 22 L12 26"),
        ["core.transform.regex-extract"] = Transform("M19 7 V21 M13 10.5 L25 17.5 M13 17.5 L25 10.5 M8.5 21 A1.5 1.5 0 1 1 8.5 24 A1.5 1.5 0 1 1 8.5 21"),
        ["core.llm.openai"] = Model("M16 5 L20 7.5 L20 12 L24 14.5 V19.5 L20 22 L16 27 L12 24.5 L12 20 L8 17.5 V12.5 L12 10 Z M12 10 L20 14.5 V22 M20 12 L12 16.5 V20 M8 17.5 L16 22 L24 17.5"),
        ["core.llm.deepseek"] = Model("M6 11 C10 8 14 13 16 16 C18 14 21 14 24 10 L25 17 C23 24 12 26 8 19 Z M12 15 H13 M7 12 L6 8"),
        ["core.sink.console"] = Sink("M9 8 H23 Q26 8 26 11 V21 Q26 24 23 24 H9 Q6 24 6 21 V11 Q6 8 9 8 Z M10 13 L13 16 L10 19 M16 19 H21"),
        ["core.sink.file-writer"] = Sink("M9 6 H19 L24 11 V24 H9 Z M19 6 V11 H24 M16 13 V21 M12.5 17.5 L16 21 L19.5 17.5"),
    };

    private static Glyph Source(string path) => new("#DCF5EF", "#087867", path);
    private static Glyph Transform(string path) => new("#E6EEFF", "#3563BE", path);
    private static Glyph Model(string path) => new("#F0E8FC", "#7845B5", path);
    private static Glyph Sink(string path) => new("#FFF0DC", "#A65B14", path);

    private sealed class Glyph(string background, string stroke, string path)
    {
        private StreamGeometry? geometry;

        internal ImmutableSolidColorBrush Background { get; } = new(Color.Parse(background));
        internal ImmutablePen Stroke { get; } = CanvasPenCache.Get(Color.Parse(stroke), 1.8);
        internal StreamGeometry Geometry => geometry ??= StreamGeometry.Parse(path);
    }
}
