using System.Numerics;
using Shouldly;
using SnapTools.Core.Document;
using SnapTools.Core.Geometry;
using SnapTools.Core.Imaging;
using SnapTools.Core.Settings;

namespace SnapTools.Core.Tests.Document;

public class RedactionAndPresentationTests
{
    private static PixelBuffer Noise(int w, int h, int seed = 1)
    {
        var image = new PixelBuffer(w, h);
        var random = new Random(seed);
        for (int i = 0; i < image.Data.Length; i += 4)
        {
            byte v = (byte)random.Next(256);
            image.Data[i] = v;
            image.Data[i + 1] = v;
            image.Data[i + 2] = v;
            image.Data[i + 3] = 255;
        }
        return image;
    }

    [Fact]
    public void Pixelate_fills_each_block_with_its_average()
    {
        var image = new PixelBuffer(4, 2);
        image.SetPixel(0, 0, 0xFF000000);
        image.SetPixel(1, 0, 0xFF646464);
        image.SetPixel(0, 1, 0xFFC8C8C8);
        image.SetPixel(1, 1, 0xFF646464); // media = 100 (0x64)
        RedactionFilters.Pixelate(image.Data, 2, 2, image.Stride, 2); // sin desplazamiento
        for (int y = 0; y < 2; y++)
        {
            for (int x = 0; x < 2; x++) image.GetPixel(x, y).ShouldBe(0xFF646464u);
        }
        image.GetPixel(2, 0).ShouldBe(0u); // fuera de la zona, sin tocar
    }

    [Fact]
    public void Pixelate_handles_partial_blocks_at_the_edges()
    {
        var image = Noise(10, 7);
        RedactionFilters.Apply(image, image.Bounds, RedactionKind.Pixelate, 4, ArgbColor.Black);
        image.GetPixel(8, 5).ShouldBe(image.GetPixel(9, 6)); // bloque parcial 2×3
        image.GetPixel(0, 0).ShouldBe(image.GetPixel(3, 3));
    }

    [Fact]
    public void Pixelate_jitter_is_small_stable_and_never_breaks_premultiplication()
    {
        var plain = Noise(64, 64, 3);
        var jittered = plain.Clone();
        RedactionFilters.Pixelate(plain.Data, 64, 64, plain.Stride, 8);
        RedactionFilters.Pixelate(jittered.Data, 64, 64, jittered.Stride, 8, jitterSeed: 99);
        var again = Noise(64, 64, 3);
        RedactionFilters.Pixelate(again.Data, 64, 64, again.Stride, 8, jitterSeed: 99);

        again.Data.ShouldBe(jittered.Data); // misma semilla, mismo resultado
        int changed = 0;
        for (int i = 0; i < plain.Data.Length; i += 4)
        {
            Math.Abs(plain.Data[i] - jittered.Data[i]).ShouldBeLessThanOrEqualTo(RedactionFilters.PixelateJitter);
            jittered.Data[i].ShouldBeLessThanOrEqualTo(jittered.Data[i + 3]);
            if (plain.Data[i] != jittered.Data[i]) changed++;
        }
        changed.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void Blur_removes_detail_and_stays_premultiplied()
    {
        var image = Noise(64, 64);
        var original = image.Clone();
        RedactionFilters.Apply(image, image.Bounds, RedactionKind.Blur, 12, ArgbColor.Black);
        int same = 0;
        double variance = 0;
        for (int i = 0; i < image.Data.Length; i += 4)
        {
            if (image.Data[i] == original.Data[i]) same++;
            variance += Math.Pow(image.Data[i] - 127.5, 2);
            image.Data[i].ShouldBeLessThanOrEqualTo(image.Data[i + 3]);
        }
        (same / (64.0 * 64)).ShouldBeLessThan(0.05);
        (variance / (64 * 64)).ShouldBeLessThan(400); // el ruido (~5400) queda casi plano
    }

    [Fact]
    public void Solid_box_is_opaque_even_with_transparent_color()
    {
        var image = Noise(8, 8);
        RedactionFilters.Apply(image, new PixelRect(-4, -4, 8, 8), RedactionKind.Solid, 0, ArgbColor.FromRgb(255, 0, 0).WithAlpha(10));
        image.GetPixel(0, 0).ShouldBe(0xFFFF0000u);
        image.GetPixel(3, 3).ShouldBe(0xFFFF0000u);
        image.GetPixel(4, 4).ShouldNotBe(0xFFFF0000u);
    }

    [Fact]
    public void Redaction_object_geometry()
    {
        var r = new RedactionObject(1, new RectF(1.5f, 2.2f, 10, 5), RedactionKind.Pixelate, 12, ArgbColor.Black);
        r.PixelArea.ShouldBe(PixelRect.FromEdges(1, 2, 12, 8)); // redondeo hacia fuera
        r.HitTest(new Vector2(5, 5), 0).ShouldBeTrue();
        r.HitTest(new Vector2(20, 5), 1).ShouldBeFalse();
        ((RedactionObject)r.Offset(new Vector2(1, 1))).Rect.X.ShouldBe(2.5f);
        ((RedactionObject)r.Transform(r.Frame, new RectF(0, 0, 20, 10))).Rect.Width.ShouldBe(20);
        r.Bounds.ShouldBe(r.Frame);
    }

    [Fact]
    public void Presentation_padding_and_bounds()
    {
        Presentation.None.IsNone.ShouldBeTrue();
        Presentation.None.Padding.ShouldBe(default);

        var p = Presentation.None with { BorderWidth = 4, CornerRadius = 6, Shadow = true, ShadowBlur = 10, ShadowOffset = new Vector2(2, 6) };
        p.OuterRadius.ShouldBe(10);
        p.ShadowExtent.ShouldBe(new EdgeInsets(13, 9, 17, 21));
        p.Padding.ShouldBe(new EdgeInsets(17, 13, 21, 25));
        p.OuterBounds(new PixelRect(0, 0, 100, 50)).ShouldBe(PixelRect.FromEdges(-17, -13, 121, 75));
        p.ShapeBounds(new PixelRect(0, 0, 100, 50)).ShouldBe(new RectF(-4, -4, 108, 58));

        (Presentation.None with { BorderWidth = 900 }).Normalize().BorderWidth.ShouldBe(200);
    }

    [Fact]
    public void Document_state_and_settings_carry_presentation()
    {
        var doc = new EditorDocument(new PixelBuffer(100, 50), new CaptureInfo(DateTime.Now, CaptureKind.Region, null, null, 96));
        doc.PresentedBounds.ShouldBe(doc.OutputBounds);
        doc.State.HasRedactions.ShouldBeFalse();

        var settings = new PresentationSettings { BorderWidth = 3, Corners = false, Shadow = false };
        doc.History.Apply(doc.State.WithPresentation(settings.ToPresentation()));
        doc.PresentedBounds.ShouldBe(PixelRect.FromEdges(-3, -3, 103, 53));
        doc.State.Presentation.CornerRadius.ShouldBe(0);
        doc.History.Undo();
        doc.State.Presentation.IsNone.ShouldBeTrue();

        doc.History.Apply(doc.State.Add(new RedactionObject(doc.NewId(), new RectF(0, 0, 5, 5), RedactionKind.Blur, 8, ArgbColor.Black)));
        doc.State.HasRedactions.ShouldBeTrue();
    }

    [Fact]
    public void New_settings_have_safe_defaults()
    {
        var s = new AppSettings { JpegQuality = 0, WebPQuality = 500, Editor = null! }.Normalize();
        s.JpegQuality.ShouldBe(1);
        s.WebPQuality.ShouldBe(100);
        s.SaveFormat.ShouldBe(ExportFormat.Png);
        s.Editor.Presentation.ShouldNotBeNull();
        var style = ToolStyleSettings.DefaultFor(ToolKind.Redact);
        style.Redaction.ShouldBe(RedactionKind.Solid); // la única que no deja rastro
        style.Color.ShouldBe("#000000");
        new ToolStyleSettings { RedactionStrength = 0 }.Normalize().RedactionStrength.ShouldBe(RedactionObject.MinStrength);
        new PresentationSettings { BorderColor = "nope", BorderWidth = 0 }.Normalize().BorderColor.ShouldBe("#202020");
    }
}
