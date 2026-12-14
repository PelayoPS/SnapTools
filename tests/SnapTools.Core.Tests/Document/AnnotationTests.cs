using System.Collections.Immutable;
using System.Numerics;
using Shouldly;
using SnapTools.Core.Document;

namespace SnapTools.Core.Tests.Document;

public class AnnotationTests
{
    private static readonly StrokeStyle Thin = new(ArgbColor.Red, 4);

    [Fact]
    public void Linea_hit_test_y_puntas()
    {
        var line = new LineObject(1, new(0, 0), new(100, 0), Thin);
        line.HitTest(new(50, 3), 1).ShouldBeTrue();
        line.HitTest(new(50, 8), 1).ShouldBeFalse();
        line.IsArrow.ShouldBeFalse();

        var arrow = line with { EndHead = ArrowHead.Filled };
        arrow.IsArrow.ShouldBeTrue();
        arrow.HeadLength.ShouldBe(16);
        arrow.Bounds.Contains(new(100, 15)).ShouldBeTrue();
    }

    [Fact]
    public void Forma_solo_contorno_no_responde_en_el_centro()
    {
        var rect = new ShapeObject(1, ShapeKind.Rectangle, new RectF(0, 0, 100, 100), Thin, FillMode.Outline, ArgbColor.Red);
        rect.HitTest(new(50, 50), 2).ShouldBeFalse();
        rect.HitTest(new(1, 50), 2).ShouldBeTrue();
        rect.HitTest(new(200, 50), 2).ShouldBeFalse();

        var filled = rect with { Fill = FillMode.Fill };
        filled.HitTest(new(50, 50), 2).ShouldBeTrue();
        filled.HasOutline.ShouldBeFalse();
        filled.HasFill.ShouldBeTrue();
    }

    [Fact]
    public void Elipse_hit_test()
    {
        var ellipse = new ShapeObject(1, ShapeKind.Ellipse, new RectF(0, 0, 100, 50), Thin, FillMode.Both, ArgbColor.Red);
        ellipse.HitTest(new(50, 25), 1).ShouldBeTrue();
        ellipse.HitTest(new(2, 2), 1).ShouldBeFalse(); // esquina del marco, fuera de la elipse
        (ellipse with { Fill = FillMode.Outline }).HitTest(new(100, 25), 1).ShouldBeTrue();
    }

    [Fact]
    public void Trazo_hit_test_offset_y_coste()
    {
        var stroke = new StrokeObject(1, [new(0, 0), new(10, 10), new(20, 0)], Thin, Highlighter: false);
        stroke.HitTest(new(10, 10), 1).ShouldBeTrue();
        stroke.HitTest(new(10, 0), 1).ShouldBeFalse();
        stroke.Frame.ShouldBe(new RectF(0, 0, 20, 10));
        var moved = (StrokeObject)stroke.Offset(new(5, 5));
        moved.Points[0].ShouldBe(new Vector2(5, 5));
        moved.Id.ShouldBe(1);
        stroke.EstimatedBytes.ShouldBe(128 + 3 * 8);
    }

    [Fact]
    public void Transform_redimensiona_proporcionalmente()
    {
        var shape = new ShapeObject(1, ShapeKind.Rectangle, new RectF(10, 10, 10, 10), Thin, FillMode.Outline, ArgbColor.Red);
        var resized = (ShapeObject)shape.Transform(shape.Frame, new RectF(10, 10, 30, 20));
        resized.Rect.ShouldBe(new RectF(10, 10, 30, 20));

        var line = new LineObject(2, new(0, 0), new(10, 10), Thin);
        var l2 = (LineObject)line.Transform(line.Frame, new RectF(0, 0, 20, 20));
        l2.End.ShouldBe(new Vector2(20, 20));

        var stroke = new StrokeObject(3, [new(0, 0), new(10, 10)], Thin, false);
        ((StrokeObject)stroke.Transform(stroke.Frame, new RectF(0, 0, 5, 5))).Points[1].ShouldBe(new Vector2(5, 5));
        ((LineObject)line.Offset(new(1, 1))).Start.ShouldBe(new Vector2(1, 1));
        ((ShapeObject)shape.Offset(new(1, 1))).Rect.X.ShouldBe(11);
    }

    [Fact]
    public void Texto_escala_la_fuente_al_redimensionar()
    {
        var style = new TextStyle("Segoe UI", 20, ArgbColor.Black, Background: ArgbColor.White);
        var text = new TextObject(1, new(10, 10), "Hola", style, new(60, 30));
        text.BackgroundPadding.ShouldBe(5);
        text.HitTest(new(40, 25), 0).ShouldBeTrue();
        var bigger = (TextObject)text.Transform(text.Frame, new RectF(10, 10, 120, 60));
        bigger.Style.FontSize.ShouldBe(40);
        bigger.Size.ShouldBe(new Vector2(120, 60));
        ((TextObject)text.Offset(new(5, 0))).Position.ShouldBe(new Vector2(15, 10));
        text.EstimatedBytes.ShouldBe(128 + 8);
    }

    [Fact]
    public void Estado_anadir_reemplazar_eliminar_y_hit_test_superior()
    {
        var a = new ShapeObject(1, ShapeKind.Rectangle, new RectF(0, 0, 100, 100), Thin, FillMode.Fill, ArgbColor.Red);
        var b = a with { Id = 2, Rect = new RectF(50, 50, 100, 100) };
        var state = DocumentState.Empty.Add(a).Add(b);

        state.HitTest(new(75, 75), 0)!.Id.ShouldBe(2);
        state.HitTest(new(10, 10), 0)!.Id.ShouldBe(1);
        state.HitTest(new(500, 500), 0).ShouldBeNull();
        state.Find(2).ShouldBe(b);
        state.Intersecting(new RectF(0, 0, 20, 20)).Select(o => o.Id).ShouldBe([1]);

        var moved = state.Replace(b.Offset(new(100, 100)));
        moved.HitTest(new(75, 75), 0)!.Id.ShouldBe(1);
        state.Replace(b with { Id = 99 }).ShouldBeSameAs(state);
        moved.ReplaceAll([a.Offset(new(1, 1)), b]).Find(1)!.Frame.X.ShouldBe(1);

        var removed = state.Remove([1]);
        removed.Objects.Count.ShouldBe(1);
        state.Remove([]).ShouldBeSameAs(state);
        state.WithCrop(new Core.Geometry.PixelRect(1, 2, 3, 4)).Crop.ShouldBe(new Core.Geometry.PixelRect(1, 2, 3, 4));
    }
}
