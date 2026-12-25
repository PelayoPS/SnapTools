using System.Numerics;
using Shouldly;
using SnapTools.Core.Document;
using SnapTools.Core.Settings;

namespace SnapTools.Core.Tests.Document;

/// <summary>Cambiar una propiedad con varios objetos seleccionados no toca las demás.</summary>
public class StyleFactoryTests
{
    private static readonly RectF Rect = new(0, 0, 20, 10);

    private static readonly Samples Objects = new();

    private sealed class Samples
    {
        public LineObject Arrow { get; } = new(1, Vector2.Zero, new Vector2(9, 9), new StrokeStyle(ArgbColor.Red, 5), EndHead: ArrowHead.Filled);
        public RedactionObject Redaction { get; } = new(2, Rect, RedactionKind.Solid, 40, ArgbColor.Black);
        public CounterObject Counter { get; } = new(3, new Vector2(5, 5), 1, 30, ArgbColor.Black, ArgbColor.White);
        public SpotlightObject Spotlight { get; } = new(4, Rect, ShapeKind.Ellipse, 0.7f);
        public TextObject Text { get; } = new(5, Vector2.Zero, "a", new TextStyle("Consolas", 18, ArgbColor.Black, Italic: true, Background: ArgbColor.Yellow), new Vector2(9, 9));
    }

    private static Annotation Change(Annotation o, Action<ToolStyleSettings> change, ToolKind shown = ToolKind.Arrow) =>
        StyleFactory.Restyle(o, change, shown, ToolKind.Select)!;

    [Fact]
    public void A_color_change_keeps_everything_else()
    {
        Action<ToolStyleSettings> green = s => s.Color = "#00FF00";
        var color = ArgbColor.FromRgb(0, 255, 0);
        Change(Objects.Redaction, green).ShouldBe(Objects.Redaction with { Color = color }); // sigue siendo una caja sólida, no un pixelado
        Change(Objects.Text, green).ShouldBe(Objects.Text with { Style = Objects.Text.Style with { Color = color } });
        Change(Objects.Arrow, green).ShouldBe(Objects.Arrow with { Style = Objects.Arrow.Style with { Color = color } });
        Change(Objects.Spotlight, green).ShouldBe(Objects.Spotlight);
    }

    [Fact]
    public void Changing_other_properties_never_alters_a_redaction()
    {
        foreach (var change in new Action<ToolStyleSettings>[] { s => s.Width = 9, s => s.Opacity = 0.1f, s => s.Dash = DashStyle.Dot, s => s.Bold = true })
        {
            Change(Objects.Redaction, change).ShouldBe(Objects.Redaction);
        }
    }

    [Fact]
    public void Width_and_opacity_mean_something_else_in_counters_and_spotlights()
    {
        Change(Objects.Counter, s => s.Width = 8).ShouldBe(Objects.Counter);
        Change(Objects.Spotlight, s => s.Opacity = 0.1f).ShouldBe(Objects.Spotlight);
        ((CounterObject)Change(Objects.Counter, s => s.Width = 50, ToolKind.Counter)).Radius.ShouldBe(50);
        ((SpotlightObject)Change(Objects.Spotlight, s => s.Opacity = 0.5f, ToolKind.Spotlight)).Dim.ShouldBe(0.5f);
        Change(Objects.Arrow, s => s.Width = 50, ToolKind.Counter).ShouldBe(Objects.Arrow);
    }

    [Fact]
    public void Text_being_written_changes_only_what_was_touched() =>
        StyleFactory.Restyle(Objects.Text.Style, s => s.Bold = true).ShouldBe(Objects.Text.Style with { Bold = true });
}
