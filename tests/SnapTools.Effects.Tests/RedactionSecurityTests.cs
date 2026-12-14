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

/// <summary>
/// Prueba de seguridad de la censura (§9.4 del plan, CEN-04): para cada tipo de censura y cada
/// formato, el archivo exportado no conserva los píxeles originales de la zona censurada.
/// </summary>
public class RedactionSecurityTests
{
    private static readonly PixelRect Secret = new(40, 30, 96, 48);

    /// <summary>Imagen con un patrón único en la zona secreta: ruido determinista + "texto" (barras).</summary>
    private static PixelBuffer SecretImage()
    {
        var image = new PixelBuffer(200, 120);
        var random = new Random(12345);
        for (int y = 0; y < image.Height; y++)
        {
            for (int x = 0; x < image.Width; x++)
            {
                uint value;
                if (Secret.Contains(new PixelPoint(x, y)))
                {
                    bool glyph = ((x / 3) % 4 == 0) ^ ((y / 4) % 3 == 0);
                    byte n = (byte)random.Next(256);
                    value = glyph ? 0xFF000000u | (uint)(n / 4) * 0x010101u : 0xFF000000u | (uint)(128 + n / 2) * 0x010101u;
                }
                else
                {
                    value = 0xFFFFFFFF;
                }
                image.SetPixel(x, y, value);
            }
        }
        return image;
    }

    public static TheoryData<RedactionKind, ExportFormat, int> Cases()
    {
        var data = new TheoryData<RedactionKind, ExportFormat, int>();
        foreach (var kind in Enum.GetValues<RedactionKind>())
        {
            data.Add(kind, ExportFormat.Png, 100);
            data.Add(kind, ExportFormat.Jpeg, 100);
            data.Add(kind, ExportFormat.Bmp, 100);
            data.Add(kind, ExportFormat.WebP, 90);
            data.Add(kind, ExportFormat.WebP, 100); // sin pérdida
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Exported_file_does_not_contain_the_original_pixels(RedactionKind kind, ExportFormat format, int quality)
    {
        var original = SecretImage();
        var doc = new EditorDocument(original.Clone(), new CaptureInfo(DateTime.Now, CaptureKind.Region, null, null, 96));
        const float strength = 12; // intensidad por defecto de la herramienta
        doc.History.Apply(doc.State.Add(new RedactionObject(doc.NewId(),
            new RectF(Secret.X, Secret.Y, Secret.Width, Secret.Height), kind, strength, ArgbColor.Black)), "censura");

        using var device = new CanvasDevice(forceSoftwareRenderer: true);
        var rendered = DocumentRenderer.Render(doc, device);

        using var file = new MemoryStream();
        await ImageEncoder.EncodeAsync(rendered, file, format, quality);
        var bytes = file.ToArray();
        var decoded = format == ExportFormat.WebP ? WebPCodec.Decode(bytes) : await DecodeWicAsync(bytes);
        decoded.Width.ShouldBe(original.Width);

        // 1. Ningún bloque de la zona, a la escala de la censura y alineado con ella, se parece al
        //    original: no sobrevive ningún detalle menor que el bloque (correlación baja).
        const int cell = 12;
        double worst = 0;
        for (int by = Secret.Top; by + cell <= Secret.Bottom; by += cell)
        {
            for (int bx = Secret.Left; bx + cell <= Secret.Right; bx += cell)
            {
                worst = Math.Max(worst, Math.Abs(Correlation(original, decoded, new PixelRect(bx, by, cell, cell))));
            }
        }
        TestContext.Current.SendDiagnosticMessage($"{kind}/{format}/{quality}: correlación máxima {worst:0.000}");
        worst.ShouldBeLessThan(0.5, $"{kind}/{format}: un bloque conserva el patrón original");

        // 2. Casi ningún píxel de la zona coincide exactamente con el original.
        int same = 0;
        for (int y = Secret.Top; y < Secret.Bottom; y++)
        {
            for (int x = Secret.Left; x < Secret.Right; x++)
            {
                if (original.GetPixel(x, y) == decoded.GetPixel(x, y)) same++;
            }
        }
        (same / (double)(Secret.Width * Secret.Height)).ShouldBeLessThan(0.05);

        // 3. El archivo no contiene ninguna fila original de la zona en bruto.
        var row = original.Data.AsSpan((Secret.Y + 10) * original.Stride + Secret.X * 4, 64).ToArray();
        bytes.AsSpan().IndexOf(row).ShouldBe(-1);
    }

    [Fact]
    public void Clipboard_and_drag_use_the_same_redacted_render()
    {
        // Copiar y arrastrar usan DocumentRenderer.Render: basta con que la imagen renderizada no tenga el original.
        var original = SecretImage();
        var doc = new EditorDocument(original.Clone(), new CaptureInfo(DateTime.Now, CaptureKind.Region, null, null, 96));
        doc.History.Apply(doc.State.Add(new RedactionObject(doc.NewId(),
            new RectF(Secret.X, Secret.Y, Secret.Width, Secret.Height), RedactionKind.Solid, 10, ArgbColor.Black)), "censura");
        using var device = new CanvasDevice(forceSoftwareRenderer: true);
        var rendered = DocumentRenderer.Render(doc, device);
        rendered.GetPixel(Secret.X + 5, Secret.Y + 5).ShouldBe(0xFF000000u);
        doc.BaseImage.Data.ShouldBe(original.Data); // la imagen base nunca se modifica
    }

    [Fact]
    public void Redaction_hides_objects_below_but_not_above()
    {
        var doc = new EditorDocument(SecretImage(), new CaptureInfo(DateTime.Now, CaptureKind.Region, null, null, 96));
        var red = ArgbColor.FromRgb(255, 0, 0);
        var blue = ArgbColor.FromRgb(0, 0, 255);
        doc.History.Apply(doc.State
            .Add(new ShapeObject(doc.NewId(), ShapeKind.Rectangle, new RectF(50, 40, 20, 20), new StrokeStyle(red, 1), FillMode.Fill, red))
            .Add(new RedactionObject(doc.NewId(), new RectF(Secret.X, Secret.Y, Secret.Width, Secret.Height), RedactionKind.Solid, 10, ArgbColor.White))
            .Add(new ShapeObject(doc.NewId(), ShapeKind.Rectangle, new RectF(100, 40, 20, 20), new StrokeStyle(blue, 1), FillMode.Fill, blue)), "objetos");

        using var device = new CanvasDevice(forceSoftwareRenderer: true);
        var rendered = DocumentRenderer.Render(doc, device);
        rendered.GetPixel(60, 50).ShouldBe(0xFFFFFFFFu); // el rectángulo rojo quedó debajo de la caja blanca
        rendered.GetPixel(110, 50).ShouldBe(0xFF0000FFu); // el azul está encima
    }

    private static async Task<PixelBuffer> DecodeWicAsync(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes).AsRandomAccessStream();
        var decoder = await BitmapDecoder.CreateAsync(stream);
        var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
            new BitmapTransform(), ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
        return new PixelBuffer((int)decoder.PixelWidth, (int)decoder.PixelHeight, data.DetachPixelData());
    }

    /// <summary>Correlación de Pearson de la luminancia en un bloque (0 si uno de los dos es uniforme).</summary>
    private static double Correlation(PixelBuffer a, PixelBuffer b, PixelRect block)
    {
        var xs = new List<double>();
        var ys = new List<double>();
        for (int y = block.Top; y < block.Bottom; y++)
        {
            for (int x = block.Left; x < block.Right; x++)
            {
                xs.Add(Luma(a.GetPixel(x, y)));
                ys.Add(Luma(b.GetPixel(x, y)));
            }
        }
        double mx = xs.Average(), my = ys.Average();
        double sxy = 0, sxx = 0, syy = 0;
        for (int i = 0; i < xs.Count; i++)
        {
            sxy += (xs[i] - mx) * (ys[i] - my);
            sxx += (xs[i] - mx) * (xs[i] - mx);
            syy += (ys[i] - my) * (ys[i] - my);
        }
        // Un bloque casi uniforme (desviación < 2 niveles: ruido de compresión) no puede revelar nada.
        return sxx < 1e-9 || syy / xs.Count < 4 ? 0 : sxy / Math.Sqrt(sxx * syy);
    }

    private static double Luma(uint bgra) =>
        0.114 * (bgra & 0xFF) + 0.587 * ((bgra >> 8) & 0xFF) + 0.299 * ((bgra >> 16) & 0xFF);
}
