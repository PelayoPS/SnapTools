using System.Numerics;
using Shouldly;
using SnapTools.Core.Document;

namespace SnapTools.Core.Tests.Document;

public class ViewportTests
{
    [Fact]
    public void Conversion_ida_y_vuelta_con_escala_de_windows()
    {
        var v = new Viewport { DpiScale = 1.5f, Size = new(1000, 800) };
        v.ZoomAt(2, Vector2.Zero);
        v.Scale.ShouldBe(2 / 1.5f, 1e-5);
        var doc = new Vector2(123, 45);
        var back = v.ToDocument(v.ToScreen(doc));
        back.X.ShouldBe(doc.X, 1e-3);
        back.Y.ShouldBe(doc.Y, 1e-3);
        v.ToDocumentLength(4).ShouldBe(3, 1e-4);
    }

    [Fact]
    public void Zoom_en_un_punto_lo_mantiene_fijo()
    {
        var v = new Viewport { Size = new(800, 600) };
        var anchor = new Vector2(300, 200);
        var before = v.ToDocument(anchor);
        v.ZoomAt(4, anchor);
        var after = v.ToDocument(anchor);
        after.X.ShouldBe(before.X, 0.5);
        after.Y.ShouldBe(before.Y, 0.5);
        v.FitMode.ShouldBeFalse();
    }

    [Fact]
    public void Niveles_de_zoom_y_limites()
    {
        var v = new Viewport { Size = new(800, 600) };
        v.ZoomStep(+1, Vector2.Zero);
        v.Zoom.ShouldBe(1.25f);
        v.ZoomStep(-1, Vector2.Zero);
        v.ZoomStep(-1, Vector2.Zero);
        v.Zoom.ShouldBe(0.75f);
        v.ZoomAt(1000, Vector2.Zero);
        v.Zoom.ShouldBe(Viewport.MaxZoom);
        v.ZoomStep(+1, Vector2.Zero);
        v.Zoom.ShouldBe(Viewport.MaxZoom);
    }

    [Fact]
    public void Ajustar_no_amplia_y_centra()
    {
        var v = new Viewport { Size = new(1000, 1000) };
        v.Fit(new RectF(0, 0, 100, 100));
        v.Zoom.ShouldBe(1);
        v.FitMode.ShouldBeTrue();
        v.ToScreen(new(50, 50)).ShouldBe(new Vector2(500, 500));

        v.Fit(new RectF(0, 0, 4000, 1000), marginDips: 0);
        v.Zoom.ShouldBe(0.25f);
        v.PanBy(new(10, 0));
        v.FitMode.ShouldBeFalse();
        v.ActualSize(new RectF(0, 0, 10, 10));
        v.Zoom.ShouldBe(1);
    }

    [Fact]
    public void El_desplazamiento_se_alinea_a_pixeles_fisicos()
    {
        var v = new Viewport { DpiScale = 1.25f, Size = new(801, 601) };
        v.Center(new RectF(0, 0, 33, 33));
        (v.Pan.X * 1.25f % 1).ShouldBe(0, 1e-3);
        (v.Pan.Y * 1.25f % 1).ShouldBe(0, 1e-3);
    }
}
