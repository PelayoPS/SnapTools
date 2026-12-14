using System.Numerics;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.Graphics.Canvas;
using Shouldly;
using SnapTools.Core.Document;
using SnapTools.Core.Geometry;
using SnapTools.Core.Imaging;
using SnapTools.Core.Settings;
using SnapTools.Services.Export;
using Windows.Graphics.Imaging;

namespace SnapTools.Effects.Tests;

/// <summary>Presentación (borde, esquinas, sombra) y exportación (SAV-04, SAV-05, SAV-10, NFR-11).</summary>
public class ExportTests
{
    private static EditorDocument Gray(int w = 60, int h = 40)
    {
        var image = new PixelBuffer(w, h);
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++) image.SetPixel(x, y, 0xFF808080);
        }
        return new EditorDocument(image, new CaptureInfo(new DateTime(2026, 12, 14, 10, 30, 5), CaptureKind.Window, "notepad", "Sin título: Bloc", 96));
    }

    [Fact]
    public void Border_grows_the_image_and_surrounds_the_content()
    {
        var doc = Gray();
        doc.History.Apply(doc.State.WithPresentation(Presentation.None with { BorderWidth = 5, BorderColor = ArgbColor.FromRgb(255, 0, 0) }), "borde");
        using var device = new CanvasDevice(forceSoftwareRenderer: true);
        var output = DocumentRenderer.Render(doc, device);
        output.Width.ShouldBe(70);
        output.Height.ShouldBe(50);
        output.GetPixel(2, 25).ShouldBe(0xFFFF0000u);  // borde
        output.GetPixel(35, 25).ShouldBe(0xFF808080u); // contenido intacto
    }

    [Fact]
    public void Rounded_corners_are_transparent_and_shadow_adds_soft_alpha()
    {
        var doc = Gray();
        var presentation = Presentation.None with { CornerRadius = 12, Shadow = true, ShadowBlur = 8, ShadowOffset = new Vector2(0, 4) };
        doc.History.Apply(doc.State.WithPresentation(presentation), "sombra");
        var pad = doc.State.Presentation.Padding;
        pad.Left.ShouldBe(12);   // 1,5 × difuminado
        pad.Bottom.ShouldBe(16); // + desplazamiento

        using var device = new CanvasDevice(forceSoftwareRenderer: true);
        var output = DocumentRenderer.Render(doc, device);
        output.Width.ShouldBe(60 + pad.Horizontal);
        // Esquina del contenido recortada: no es gris opaco.
        output.GetPixel(pad.Left, pad.Top).ShouldNotBe(0xFF808080u);
        // Centro del contenido intacto.
        output.GetPixel(pad.Left + 30, pad.Top + 20).ShouldBe(0xFF808080u);
        // Bajo el contenido hay sombra semitransparente.
        uint below = output.GetPixel(pad.Left + 30, pad.Top + 40 + 4);
        (below >> 24).ShouldBeInRange(1u, 254u);
        // La esquina exterior queda transparente.
        (output.GetPixel(0, 0) >> 24).ShouldBe(0u);
    }

    [Fact]
    public async Task Png_export_is_pixel_exact_with_the_render()
    {
        var doc = Gray(120, 80);
        doc.History.Apply(doc.State.Add(new LineObject(doc.NewId(), new Vector2(5, 5), new Vector2(110, 70),
            new StrokeStyle(ArgbColor.Red, 6), ArrowHead.None, ArrowHead.Filled)), "flecha");
        using var device = new CanvasDevice(forceSoftwareRenderer: true);
        var rendered = DocumentRenderer.Render(doc, device);

        using var file = new MemoryStream();
        await ImageEncoder.EncodeAsync(rendered, file, ExportFormat.Png);
        var decoded = await DecodeAsync(file.ToArray());
        decoded.Data.ShouldBe(rendered.Data);
    }

    /// <summary>NFR-11: exportar un 4K a PNG en menos de 500 ms (render + codificación).</summary>
    [Fact]
    public async Task Png_export_4k_under_500_ms()
    {
        var image = new PixelBuffer(3840, 2160);
        for (int y = 0; y < image.Height; y++)
        {
            for (int x = 0; x < image.Width; x++)
            {
                // Contenido tipo captura: zonas planas con "texto" disperso.
                image.SetPixel(x, y, (x / 7 + y / 11) % 9 == 0 && y % 32 < 14 ? 0xFF202020u : 0xFFF3F3F3u);
            }
        }
        var doc = new EditorDocument(image, new CaptureInfo(DateTime.Now, CaptureKind.Screen, null, null, 96));
        doc.History.Apply(doc.State
            .Add(new ShapeObject(doc.NewId(), ShapeKind.Rectangle, new RectF(100, 100, 800, 400), new StrokeStyle(ArgbColor.Red, 6), FillMode.Outline, ArgbColor.Red))
            .Add(new RedactionObject(doc.NewId(), new RectF(1200, 300, 900, 200), RedactionKind.Pixelate, 12, ArgbColor.Black)), "objetos");

        using var device = new CanvasDevice(); // hardware si existe, como en la app
        using var warm = new MemoryStream();
        await ImageEncoder.EncodeAsync(DocumentRenderer.Render(doc, device), warm, ExportFormat.Png); // calentamiento

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var rendered = DocumentRenderer.Render(doc, device);
        var renderMs = sw.Elapsed.TotalMilliseconds;
        using var file = new MemoryStream();
        await ImageEncoder.EncodeAsync(rendered, file, ExportFormat.Png);
        sw.Stop();
        TestContext.Current.SendDiagnosticMessage($"4K: render {renderMs:F0} ms, total {sw.Elapsed.TotalMilliseconds:F0} ms, {file.Length / 1024} KB");
        sw.Elapsed.TotalMilliseconds.ShouldBeLessThan(500, $"render {renderMs:F0} ms, total {sw.Elapsed.TotalMilliseconds:F0} ms");
    }

    [Fact]
    public void WebP_lossless_round_trip_is_exact()
    {
        var image = new PixelBuffer(33, 17);
        var random = new Random(7);
        for (int i = 0; i < image.Data.Length; i += 4)
        {
            image.Data[i] = (byte)random.Next(256);
            image.Data[i + 1] = (byte)random.Next(256);
            image.Data[i + 2] = (byte)random.Next(256);
            image.Data[i + 3] = 255;
        }
        WebPCodec.Version.ShouldBe("1.6.0");
        var webp = WebPCodec.Encode(image, 100);
        System.Text.Encoding.ASCII.GetString(webp, 0, 4).ShouldBe("RIFF");
        WebPCodec.Decode(webp).Data.ShouldBe(image.Data);
    }

    [Theory]
    [InlineData(ExportFormat.Png, new byte[] { 0x89, 0x50, 0x4E, 0x47 })]
    [InlineData(ExportFormat.Jpeg, new byte[] { 0xFF, 0xD8, 0xFF })]
    [InlineData(ExportFormat.Bmp, new byte[] { 0x42, 0x4D })]
    [InlineData(ExportFormat.WebP, new byte[] { 0x52, 0x49, 0x46, 0x46 })]
    public async Task Every_format_writes_a_valid_file_without_metadata(ExportFormat format, byte[] magic)
    {
        var doc = Gray();
        using var device = new CanvasDevice(forceSoftwareRenderer: true);
        var rendered = DocumentRenderer.Render(doc, device);
        var path = Path.Combine(Path.GetTempPath(), $"snaptools-test-{Guid.NewGuid():N}{ImageEncoder.Extension(format)}");
        try
        {
            await ImageEncoder.SaveAsync(rendered, path, format, 90);
            var bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
            bytes.AsSpan(0, magic.Length).ToArray().ShouldBe(magic);
            var text = System.Text.Encoding.Latin1.GetString(bytes);
            text.ShouldNotContain("Exif");
            text.ShouldNotContain("tEXt");
            text.ShouldNotContain("notepad");
            File.Exists(path + ".tmp").ShouldBeFalse();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Jpeg_and_bmp_flatten_transparency_on_white()
    {
        var image = new PixelBuffer(1, 1);
        image.SetPixel(0, 0, 0x80800000); // rojo al 50 % premultiplicado (BGRA: 0xAARRGGBB)
        ImageEncoder.FlattenOnWhite(image).GetPixel(0, 0).ShouldBe(0xFFFF7F7Fu);
    }

    [Fact]
    public void File_name_template_counter_and_sanitizing()
    {
        var info = new CaptureInfo(new DateTime(2026, 12, 14, 10, 30, 5), CaptureKind.Window, "notepad", "a/b:c*?", 96);
        FileNamer.Build("{app}_{titulo_ventana}_{ancho}x{alto}", info, 640, 480).ShouldBe("notepad_a_b_c___640x480");
        FileNamer.Build("{fecha} {hora}", info, 1, 1).ShouldBe("2026-12-14 10-30-05");

        var folder = Path.Combine(Path.GetTempPath(), "snaptools-namer-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var name = FileNamer.Build("cap_{contador}", info, 1, 1);
            var first = FileNamer.UniquePath(folder, name, ".png");
            Path.GetFileName(first).ShouldBe("cap_001.png");
            File.WriteAllText(first, "");
            Path.GetFileName(FileNamer.UniquePath(folder, name, ".png")).ShouldBe("cap_002.png");

            var plain = FileNamer.UniquePath(folder, "cap", ".png");
            File.WriteAllText(plain, "");
            Path.GetFileName(FileNamer.UniquePath(folder, "cap", ".png")).ShouldBe("cap (2).png");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Theory]
    [InlineData("a.PNG", ExportFormat.Png)]
    [InlineData("a.jpeg", ExportFormat.Jpeg)]
    [InlineData("a.webp", ExportFormat.WebP)]
    [InlineData("a.bmp", ExportFormat.Bmp)]
    public void Format_from_extension(string path, ExportFormat expected) => ImageEncoder.FormatFromPath(path).ShouldBe(expected);

    private static async Task<PixelBuffer> DecodeAsync(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes).AsRandomAccessStream();
        var decoder = await BitmapDecoder.CreateAsync(stream);
        var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
            new BitmapTransform(), ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
        return new PixelBuffer((int)decoder.PixelWidth, (int)decoder.PixelHeight, data.DetachPixelData());
    }
}
