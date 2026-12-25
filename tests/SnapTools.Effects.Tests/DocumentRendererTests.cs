using System.Numerics;
using Microsoft.Graphics.Canvas;
using Shouldly;
using SnapTools.Core.Document;
using SnapTools.Core.Geometry;
using SnapTools.Core.Imaging;

namespace SnapTools.Effects.Tests;

/// <summary>Renderizador final con WARP: comprueba píxeles de la imagen exportada.</summary>
public class DocumentRendererTests
{
    private const uint White = 0xFFFFFFFF;
    private const uint Black = 0xFF000000;
    private const uint Red = 0xFFFF0000;

    private static EditorDocument WhiteDocument(int w = 100, int h = 100)
    {
        var image = new PixelBuffer(w, h);
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++) image.SetPixel(x, y, White);
        }
        return new EditorDocument(image, new CaptureInfo(DateTime.Now, CaptureKind.Region, null, null, 144)) { };
    }

    private static void Add(EditorDocument doc, Annotation a) => doc.History.Apply(doc.State.Add(a), "test");

    [Fact]
    public void Sin_objetos_la_imagen_sale_identica()
    {
        var doc = WhiteDocument(8, 8);
        doc.BaseImage.SetPixel(3, 3, Red);
        using var device = new CanvasDevice(forceSoftwareRenderer: true);
        var output = DocumentRenderer.Render(doc, device);
        output.Data.ShouldBe(doc.BaseImage.Data);
    }

    /// <summary>El límite depende del equipo: 16384 px con casi todas las tarjetas y millones sin tarjeta, como en la CI.</summary>
    [Fact]
    public void Imagenes_que_no_caben_en_la_gpu()
    {
        int max = RenderDevice.Shared.MaximumBitmapSizeInPixels;
        RenderDevice.Fits(1920, 1080).ShouldBeTrue();
        RenderDevice.Fits(max, max).ShouldBeTrue();
        RenderDevice.Fits(max + 1, 1).ShouldBeFalse();
        RenderDevice.Fits(1, max + 1).ShouldBeFalse();
    }

    /// <summary>
    /// La capa de las censuras se reutiliza mientras no cambie nada de lo que depende. Un foco puesto
    /// encima la cambia: la capa oscura es una sola y pasa a pintarse en su posición.
    /// </summary>
    [Fact]
    public void Un_foco_encima_de_una_censura_se_ve_como_se_exporta()
    {
        var doc = WhiteDocument();
        Add(doc, new SpotlightObject(doc.NewId(), new RectF(0, 0, 40, 40), ShapeKind.Rectangle, 0.5f));
        Add(doc, new RedactionObject(doc.NewId(), new RectF(60, 60, 20, 20), RedactionKind.Pixelate, 4, ArgbColor.Black));
        using var device = new CanvasDevice(forceSoftwareRenderer: true);
        using var baseImage = RenderDevice.ToCanvasBitmap(device, doc.BaseImage);
        using var canvasCompositor = new RedactionCompositor(device); // el del lienzo, que se conserva entre fotogramas

        for (int step = 0; step < 4; step++)
        {
            if (step == 1) Add(doc, new SpotlightObject(doc.NewId(), new RectF(50, 0, 40, 40), ShapeKind.Rectangle, 0.8f));
            if (step == 2) doc.History.Undo();
            if (step == 3) doc.History.Redo();

            using var frame = new CanvasRenderTarget(device, 100, 100, 96);
            using (var ds = frame.CreateDrawingSession())
            {
                DocumentRenderer.DrawScene(ds, baseImage, doc.State.Objects, CanvasImageInterpolation.NearestNeighbor, canvasCompositor);
            }
            frame.GetPixelBytes().ShouldBe(DocumentRenderer.Render(doc, device).Data, $"paso {step}");
        }
    }

    [Fact]
    public void Rectangulo_relleno_y_contorno()
    {
        var doc = WhiteDocument();
        Add(doc, new ShapeObject(doc.NewId(), ShapeKind.Rectangle, new RectF(10, 10, 40, 40),
            new StrokeStyle(ArgbColor.Black, 4), FillMode.Both, ArgbColor.FromRgb(255, 0, 0)));

        using var device = new CanvasDevice(forceSoftwareRenderer: true);
        var output = DocumentRenderer.Render(doc, device);
        output.GetPixel(30, 30).ShouldBe(Red);   // relleno
        output.GetPixel(10, 30).ShouldBe(Black); // borde
        output.GetPixel(80, 80).ShouldBe(White); // fuera
    }

    [Fact]
    public void Recorte_y_dpi_de_origen()
    {
        var doc = WhiteDocument();
        Add(doc, new ShapeObject(doc.NewId(), ShapeKind.Rectangle, new RectF(20, 20, 10, 10),
            new StrokeStyle(ArgbColor.Black, 1), FillMode.Fill, ArgbColor.FromRgb(255, 0, 0)));
        doc.History.Apply(doc.State.WithCrop(new PixelRect(20, 20, 30, 15)), "crop");

        using var device = new CanvasDevice(forceSoftwareRenderer: true);
        var output = DocumentRenderer.Render(doc, device);
        output.Width.ShouldBe(30);
        output.Height.ShouldBe(15);
        output.GetPixel(0, 0).ShouldBe(Red);
        output.GetPixel(20, 0).ShouldBe(White);
        output.SourceDpi.ShouldBe(144);
    }

    [Fact]
    public void El_resaltador_no_tapa_el_texto_oscuro()
    {
        var doc = WhiteDocument();
        for (int x = 0; x < 100; x++) doc.BaseImage.SetPixel(x, 50, Black); // "texto"
        Add(doc, new StrokeObject(doc.NewId(), [new(0, 50), new(100, 50)],
            new StrokeStyle(ArgbColor.Yellow, 20, 1f), Highlighter: true));

        using var device = new CanvasDevice(forceSoftwareRenderer: true);
        var output = DocumentRenderer.Render(doc, device);
        output.GetPixel(50, 50).ShouldBe(Black);        // el negro sigue negro
        output.GetPixel(50, 45).ShouldBe(0xFFFFE600u);  // el blanco toma el amarillo
        output.GetPixel(50, 80).ShouldBe(White);
    }

    [Fact]
    public void Opacidad_del_resaltador_aclara_hacia_blanco()
    {
        AnnotationRenderer.HighlighterColor(new StrokeStyle(ArgbColor.FromRgb(0, 0, 0), 1, 0.5f))
            .ShouldBe(ArgbColor.FromRgb(128, 128, 128));
    }

    [Fact]
    public void Flecha_texto_y_lapiz_pintan_algo()
    {
        var doc = WhiteDocument(200, 100);
        Add(doc, new LineObject(doc.NewId(), new(10, 80), new(190, 80), new StrokeStyle(ArgbColor.FromRgb(255, 0, 0), 4), EndHead: ArrowHead.Filled));
        Add(doc, new StrokeObject(doc.NewId(), [new(10, 10), new(20, 15), new(30, 10), new(40, 20)], new StrokeStyle(ArgbColor.Black, 3), false));
        using var device = new CanvasDevice(forceSoftwareRenderer: true);
        var style = new TextStyle("Segoe UI", 20, ArgbColor.Black, Bold: true, Background: ArgbColor.FromRgb(0, 0, 255), Outline: ArgbColor.White);
        var size = AnnotationRenderer.MeasureText(device, "Hola", style);
        size.X.ShouldBeGreaterThan(20);
        size.Y.ShouldBeGreaterThan(15);
        Add(doc, new TextObject(doc.NewId(), new(100, 10), "Hola", style, size));

        var output = DocumentRenderer.Render(doc, device);
        output.GetPixel(100, 80).ShouldBe(Red);          // cuerpo de la flecha
        output.GetPixel(186, 80).ShouldBe(Red);          // punta
        output.GetPixel(100, 95).ShouldBe(White);
        output.GetPixel(98, 8).ShouldBe(0xFF0000FFu);    // fondo azul del texto
        CountNonWhite(output, new PixelRect(5, 5, 40, 20)).ShouldBeGreaterThan(20); // trazo del lápiz
    }

    private static int CountNonWhite(PixelBuffer image, PixelRect area)
    {
        int n = 0;
        for (int y = area.Top; y < area.Bottom; y++)
        {
            for (int x = area.Left; x < area.Right; x++) if (image.GetPixel(x, y) != White) n++;
        }
        return n;
    }
}
