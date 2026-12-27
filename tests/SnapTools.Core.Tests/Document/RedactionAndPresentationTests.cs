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

    /// <summary>La garantía de la censura: tapar dos cosas distintas da exactamente lo mismo.</summary>
    [Theory]
    [InlineData(RedactionKind.Solid, 12)]
    [InlineData(RedactionKind.Pixelate, RedactionObject.MinStrength)]
    [InlineData(RedactionKind.Pixelate, 12)]
    [InlineData(RedactionKind.Blur, RedactionObject.MinStrength)]
    [InlineData(RedactionKind.Blur, 12)]
    public void Redaction_does_not_depend_on_what_it_hides(RedactionKind kind, float strength)
    {
        var area = new PixelRect(5, 7, 50, 40);
        PixelBuffer[] images = [Noise(64, 64, 1), Noise(64, 64, 2), new PixelBuffer(64, 64)];
        foreach (var image in images) RedactionFilters.Apply(image, area, kind, strength, ArgbColor.Red);
        images[1].Crop(area).Data.ShouldBe(images[0].Crop(area).Data);
        images[2].Crop(area).Data.ShouldBe(images[0].Crop(area).Data); // también sobre una zona transparente
        images[0].GetPixel(4, 7).ShouldBe(Noise(64, 64, 1).GetPixel(4, 7)); // fuera de la zona, sin tocar
    }

    [Fact]
    public void Pixelate_paints_blocks_of_different_shades()
    {
        var image = Noise(40, 27);
        RedactionFilters.Apply(image, image.Bounds, RedactionKind.Pixelate, 4, ArgbColor.Black);
        image.GetPixel(0, 0).ShouldBe(image.GetPixel(3, 3));
        image.GetPixel(36, 24).ShouldBe(image.GetPixel(39, 26)); // bloque parcial
        Shades(image).ShouldBeGreaterThan(20);
    }

    [Theory]
    [InlineData("#000000")]
    [InlineData("#FFFFFF")]
    [InlineData("#E81123")]
    public void Blur_paints_soft_shades(string hex)
    {
        var image = Noise(64, 64);
        ArgbColor.TryParse(hex, out var color).ShouldBeTrue();
        RedactionFilters.Apply(image, image.Bounds, RedactionKind.Blur, 12, color.WithAlpha(10));
        Shades(image).ShouldBeGreaterThan(20);
        for (int i = 0; i < image.Data.Length; i += 4) image.Data[i + 3].ShouldBe((byte)255);
        for (int x = 1; x < 64; x++) Math.Abs(image.Data[x * 4] - image.Data[x * 4 - 4]).ShouldBeLessThan(20); // sin saltos
    }

    private static int Shades(PixelBuffer image) =>
        System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(image.Data).ToArray().Distinct().Count();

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
        style.Redaction.ShouldBe(RedactionKind.Solid);
        style.Color.ShouldBe("#000000");
        new ToolStyleSettings { RedactionStrength = 0 }.Normalize().RedactionStrength.ShouldBe(RedactionObject.MinStrength);
        new PresentationSettings { BorderColor = "nope", BorderWidth = 0 }.Normalize().BorderColor.ShouldBe("#202020");
    }
}
