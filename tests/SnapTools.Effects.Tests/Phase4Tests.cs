using System.Numerics;
using Microsoft.Graphics.Canvas;
using Shouldly;
using SnapTools.Core.Document;
using SnapTools.Core.Geometry;
using SnapTools.Core.History;
using SnapTools.Core.Imaging;
using SnapTools.Services.Clipboard;
using SnapTools.Services.Export;
using SnapTools.Services.History;

namespace SnapTools.Effects.Tests;

/// <summary>Fase 4: foco, contador, decodificar imágenes, DIB del portapapeles e historial en disco.</summary>
public class Phase4Tests
{
    private static EditorDocument Gray(int w = 100, int h = 80)
    {
        var image = new PixelBuffer(w, h);
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++) image.SetPixel(x, y, 0xFFC8C8C8);
        }
        return new EditorDocument(image, new CaptureInfo(new DateTime(2026, 12, 17), CaptureKind.Region));
    }

    [Fact]
    public void Spotlight_dims_outside_and_keeps_the_focus_area()
    {
        var doc = Gray();
        doc.History.Apply(doc.State
            .Add(new SpotlightObject(doc.NewId(), new RectF(10, 10, 30, 20), ShapeKind.Rectangle, 0.5f))
            .Add(new SpotlightObject(doc.NewId(), new RectF(60, 40, 20, 20), ShapeKind.Rectangle, 0.5f)), "foco");
        using var device = new CanvasDevice(forceSoftwareRenderer: true);
        var output = DocumentRenderer.Render(doc, device);
        output.GetPixel(20, 20).ShouldBe(0xFFC8C8C8u); // dentro del primer foco
        output.GetPixel(70, 50).ShouldBe(0xFFC8C8C8u); // dentro del segundo
        var outside = output.GetPixel(90, 5) & 0xFF;
        outside.ShouldBeInRange(0x60u, 0x68u);         // 200 × 0,5 ≈ 100
    }

    [Fact]
    public void Objects_drawn_after_the_spotlight_stay_bright()
    {
        var doc = Gray();
        doc.History.Apply(doc.State
            .Add(new SpotlightObject(doc.NewId(), new RectF(0, 0, 10, 10), ShapeKind.Ellipse, 0.7f))
            .Add(new ShapeObject(doc.NewId(), ShapeKind.Rectangle, new RectF(50, 50, 20, 20), new StrokeStyle(ArgbColor.Red, 1), FillMode.Fill, ArgbColor.Red)), "x");
        using var device = new CanvasDevice(forceSoftwareRenderer: true);
        var output = DocumentRenderer.Render(doc, device);
        output.GetPixel(60, 60).ShouldBe(0xFFE81123u);
    }

    [Fact]
    public void Counter_draws_a_filled_circle_with_a_light_number()
    {
        var doc = Gray();
        doc.History.Apply(doc.State.Add(new CounterObject(doc.NewId(), new Vector2(50, 40), 7, 20, ArgbColor.FromRgb(0, 0, 200), ArgbColor.White)), "c");
        using var device = new CanvasDevice(forceSoftwareRenderer: true);
        var output = DocumentRenderer.Render(doc, device);
        output.GetPixel(36, 40).ShouldBe(0xFF0000C8u);              // relleno del círculo
        output.GetPixel(10, 10).ShouldBe(0xFFC8C8C8u);              // fuera, intacto
        int bright = 0;
        for (int y = 30; y < 50; y++)
        {
            for (int x = 42; x < 58; x++) if ((output.GetPixel(x, y) & 0xFF) > 0xF0 && ((output.GetPixel(x, y) >> 8) & 0xFF) > 0xF0) bright++;
        }
        bright.ShouldBeGreaterThan(10); // el «7» en blanco
    }

    [Fact]
    public async Task Decoder_reads_png_and_dib_from_clipboard_bytes()
    {
        var image = new PixelBuffer(4, 3);
        image.SetPixel(1, 1, 0xFF336699);
        image.SetPixel(2, 2, 0x80400000); // semitransparente (premultiplicado)
        var png = PngWriter.Encode(image);
        var back = await ImageDecoder.DecodeAsync(png);
        back.GetPixel(1, 1).ShouldBe(0xFF336699u);
        (back.GetPixel(2, 2) >> 24).ShouldBe(0x80u);

        // DIB de 32 bits con alfa a cero, de abajo arriba, como lo dejan muchas apps.
        var dib = new byte[40 + 4 * 3 * 4];
        BitConverter.TryWriteBytes(dib.AsSpan(0), 40);
        BitConverter.TryWriteBytes(dib.AsSpan(4), 4);
        BitConverter.TryWriteBytes(dib.AsSpan(8), 3);
        BitConverter.TryWriteBytes(dib.AsSpan(12), (ushort)1);
        BitConverter.TryWriteBytes(dib.AsSpan(14), (ushort)32);
        // fila de abajo (y = 2), primer píxel: azul puro con alfa 0
        dib[40] = 0xFF;
        var bmp = ClipboardService.DibToBmp(dib)!;
        var decoded = await ImageDecoder.DecodeAsync(bmp);
        decoded.Width.ShouldBe(4);
        decoded.GetPixel(0, 2).ShouldBe(0xFF0000FFu); // opaco, no transparente
    }

    [Fact]
    public void History_store_writes_entries_and_enforces_limits()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"snaptools-history-{Guid.NewGuid():N}");
        try
        {
            var store = new HistoryStore(folder);
            var image = new PixelBuffer(600, 400);
            image.Data.AsSpan().Fill(0x80);
            for (int i = 0; i < 4; i++)
            {
                store.Add(image, new CaptureInfo(new DateTime(2026, 12, 17, 10, i, 0), CaptureKind.Region, "app", $"t{i}"), maxItems: 3, maxBytes: long.MaxValue);
            }
            var list = store.List();
            list.Count.ShouldBe(3);
            list[0].WindowTitle.ShouldBe("t3");
            File.Exists(store.ThumbPath(list[0].Id)).ShouldBeTrue();
            HistoryStore.Thumbnail(image).Width.ShouldBe(HistoryStore.ThumbWidth);
            store.Delete(list[0].Id);
            store.List().Count.ShouldBe(2);
            store.Clear();
            store.List().ShouldBeEmpty();
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }
}
