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

    private static EditorDocument WhiteDocument(int w = 100, int h = 100) =>
        new(TestImages.Solid(w, h, White), new CaptureInfo(DateTime.Now, CaptureKind.Region, null, null, 144));

    private static void Add(EditorDocument doc, Annotation a) => doc.History.Apply(doc.State.Add(a));

    [Fact]
    public void Sin_objetos_la_imagen_sale_identica()
    {
        var doc = WhiteDocument(8, 8);
        doc.BaseImage.SetPixel(3, 3, Red);
        using var device = new CanvasDevice(forceSoftwareRenderer: true);
        var output = DocumentRenderer.Render(doc, device);
        output.Data.ShouldBe(doc.BaseImage.Data);
    }

    /// <summary>Con una ruta como fuente, Win2D lanzaría una excepción (o conectaría con otro equipo) al dibujar.</summary>
    [Fact]
    public void Una_fuente_con_ruta_se_dibuja_con_la_normal()
    {
        byte[] Render(string font)
        {
            var doc = WhiteDocument();
            Add(doc, new TextObject(doc.NewId(), new Vector2(10, 10), "Hola", new TextStyle(font, 24, ArgbColor.Black), new Vector2(60, 30)));
            using var device = new CanvasDevice(forceSoftwareRenderer: true);
            return DocumentRenderer.Render(doc, device).Data;
        }
        Render(@"C:\no-existe\a.ttf#Impact").ShouldBe(Render("Segoe UI"));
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

    /// <summary>
    /// Lo que se ve al editar con varias censuras, que reutiliza lo ya compuesto, es lo mismo que se exporta,
    /// que parte siempre de cero: también al mover, tapar, quitar o deshacer cualquiera de ellas.
    /// </summary>
    [Fact]
    public void Editing_several_redactions_looks_like_the_export()
    {
        var doc = WhiteDocument();
        for (int i = 0; i < 100; i++) doc.BaseImage.SetPixel(i, i, Black);
        RedactionObject Redact(int id, float x, RedactionKind kind) => new(id, new RectF(x, x, 30, 30), kind, 5, ArgbColor.Black);
        ShapeObject Box(int id, float x) => new(id, ShapeKind.Rectangle, new RectF(x, 20, 20, 60), new StrokeStyle(ArgbColor.Black, 2), FillMode.Both, ArgbColor.Red);
        SpotlightObject Spot(int id, float x) => new(id, new RectF(x, 0, 40, 60), ShapeKind.Rectangle, 0.5f);
        (string Step, Annotation[] Objects)[] steps =
        [
            ("una", [Box(1, 10), Redact(2, 5, RedactionKind.Pixelate)]),
            ("dos", [Box(1, 10), Redact(2, 5, RedactionKind.Pixelate), Box(3, 40), Redact(4, 40, RedactionKind.Blur)]),
            ("mover la última", [Box(1, 10), Redact(2, 5, RedactionKind.Pixelate), Box(3, 40), Redact(4, 50, RedactionKind.Blur)]),
            ("mover la primera", [Box(1, 10), Redact(2, 15, RedactionKind.Pixelate), Box(3, 40), Redact(4, 50, RedactionKind.Blur)]),
            ("mover lo de debajo", [Box(1, 20), Redact(2, 15, RedactionKind.Pixelate), Box(3, 40), Redact(4, 50, RedactionKind.Blur)]),
            ("tres", [Box(1, 20), Redact(2, 15, RedactionKind.Pixelate), Box(3, 40), Redact(4, 50, RedactionKind.Blur), Redact(5, 30, RedactionKind.Solid)]),
            ("un foco encima", [Box(1, 20), Redact(2, 15, RedactionKind.Pixelate), Box(3, 40), Redact(4, 50, RedactionKind.Blur), Spot(6, 0)]),
            ("un foco entre medias", [Box(1, 20), Redact(2, 15, RedactionKind.Pixelate), Spot(6, 10), Redact(4, 50, RedactionKind.Blur)]),
            ("otro foco encima", [Box(1, 20), Redact(2, 15, RedactionKind.Pixelate), Spot(6, 10), Redact(4, 50, RedactionKind.Blur), Spot(7, 60)]),
            ("quitar la primera", [Box(1, 20), Box(3, 40), Redact(4, 50, RedactionKind.Blur)]),
            ("ninguna", [Box(1, 20)]),
        ];
        using var device = new CanvasDevice(forceSoftwareRenderer: true);
        using var baseImage = RenderDevice.ToCanvasBitmap(device, doc.BaseImage);
        using var compositor = new RedactionCompositor(device); // el del lienzo, que se conserva entre fotogramas

        // Los objetos son los mismos de un paso a otro si no cambian, como en el documento.
        var known = new Dictionary<Annotation, Annotation>();
        foreach (var (step, objects) in steps.Concat(steps.Reverse()))
        {
            var state = DocumentState.Empty;
            foreach (var o in objects) state = state.Add(known.TryGetValue(o, out var same) ? same : known[o] = o);
            doc.History.Apply(state);
            using var frame = new CanvasRenderTarget(device, 100, 100, 96);
            using (var ds = frame.CreateDrawingSession())
            {
                DocumentRenderer.DrawScene(ds, baseImage, doc.State.Objects, CanvasImageInterpolation.NearestNeighbor, compositor);
            }
            frame.GetPixelBytes().ShouldBe(DocumentRenderer.Render(doc, device).Data, step);
            frame.GetPixelBytes().ShouldBe(FromScratch(device, baseImage, doc.State.Objects), $"{step}, paso a paso");
        }
    }

    /// <summary>La misma escena sin reutilizar nada: tras cada censura, el resultado pasa a ser la imagen base.</summary>
    private static byte[] FromScratch(CanvasDevice device, CanvasBitmap baseImage, IReadOnlyList<Annotation> objects)
    {
        var target = new CanvasRenderTarget(device, 100, 100, 96);
        using (var ds = target.CreateDrawingSession()) ds.DrawImage(baseImage);
        int from = 0;
        for (int i = 0; i <= objects.Count; i++)
        {
            if (i < objects.Count && objects[i] is not RedactionObject) continue;
            using (var ds = target.CreateDrawingSession()) DocumentRenderer.DrawObjects(ds, objects, from, i, new Windows.Foundation.Rect(0, 0, 100, 100));
            if (i < objects.Count)
            {
                var redaction = (RedactionObject)objects[i];
                var image = new PixelBuffer(100, 100, target.GetPixelBytes());
                RedactionFilters.Apply(image, redaction.PixelArea, redaction.Kind, redaction.Strength, redaction.Color);
                target.SetPixelBytes(image.Data);
            }
            from = i + 1;
        }
        using (target) return target.GetPixelBytes();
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
        doc.History.Apply(doc.State.WithCrop(new PixelRect(20, 20, 30, 15)));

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
