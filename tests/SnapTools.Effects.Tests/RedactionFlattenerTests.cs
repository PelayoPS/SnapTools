using System.IO.Compression;
using System.Numerics;
using System.Text;
using Microsoft.Graphics.Canvas;
using Shouldly;
using SnapTools.Core.Document;
using SnapTools.Core.Geometry;
using SnapTools.Core.Imaging;

namespace SnapTools.Effects.Tests;

/// <summary>
/// "Guardar proyecto con la censura aplicada" (§12.1, R-08): el archivo que se comparte no lleva nada
/// de lo censurado ni de lo recortado, y al abrirlo se ve igual que el original.
/// </summary>
public class RedactionFlattenerTests
{
    private static readonly PixelRect Secret = new(40, 30, 80, 40);
    private static readonly PixelRect Crop = new(20, 10, 150, 90);
    private const string SecretText = "IBAN ES00 1234", WindowTitle = "Nómina de Ana";

    /// <summary>Ruido determinista: cada fila es única, así que cualquier resto se reconoce.</summary>
    private static PixelBuffer Noise(int width, int height)
    {
        var image = new PixelBuffer(width, height);
        var random = new Random(4242);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++) image.SetPixel(x, y, 0xFF000000u | (uint)random.Next(0x1000000));
        }
        return image;
    }

    private static EditorDocument Document(RedactionKind kind = RedactionKind.Pixelate, bool spotlightAbove = false, bool crop = true)
    {
        var red = ArgbColor.FromRgb(255, 0, 0);
        var doc = new EditorDocument(Noise(200, 120), new CaptureInfo(new DateTime(2026, 5, 4), CaptureKind.Window, "excel", WindowTitle, 144));
        var state = doc.State
            .Add(new SpotlightObject(doc.NewId(), new RectF(30, 20, 60, 60), ShapeKind.Rectangle, 0.5f))
            .Add(new TextObject(doc.NewId(), new Vector2(45, 35), SecretText, new TextStyle("Segoe UI", 14, red), new Vector2(70, 20)))
            .Add(new RedactionObject(doc.NewId(), new RectF(Secret.X, Secret.Y, Secret.Width, Secret.Height), kind, 12, ArgbColor.Black))
            .Add(new ShapeObject(doc.NewId(), ShapeKind.Rectangle, new RectF(100, 50, 40, 30), new StrokeStyle(red, 3), FillMode.Outline, red))
            .Add(new LineObject(doc.NewId(), new Vector2(180, 105), new Vector2(195, 115), new StrokeStyle(red, 2))); // fuera del recorte
        if (spotlightAbove) state = state.Add(new SpotlightObject(doc.NewId(), new RectF(110, 40, 50, 50), ShapeKind.Ellipse, 0.5f));
        if (crop) state = state.WithCrop(Crop);
        doc.History.Apply(state.WithPresentation(Presentation.None with { CornerRadius = 10, Shadow = true }), "prueba");
        return doc;
    }

    public static TheoryData<RedactionKind, bool, bool> Cases()
    {
        var data = new TheoryData<RedactionKind, bool, bool>();
        foreach (var kind in Enum.GetValues<RedactionKind>())
        {
            data.Add(kind, false, true);
            data.Add(kind, true, true);
            data.Add(kind, true, false);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void El_proyecto_aplanado_se_ve_igual_que_el_original(RedactionKind kind, bool spotlightAbove, bool crop)
    {
        using var device = new CanvasDevice(forceSoftwareRenderer: true);
        var doc = Document(kind, spotlightAbove, crop);
        var before = DocumentRenderer.Render(doc, device);
        var after = DocumentRenderer.Render(Reopen(RedactionFlattener.Flatten(doc, device)), device);

        after.Width.ShouldBe(before.Width);
        after.Height.ShouldBe(before.Height);
        int worst = 0;
        for (int i = 0; i < before.Data.Length; i++) worst = Math.Max(worst, Math.Abs(before.Data[i] - after.Data[i]));
        worst.ShouldBeLessThanOrEqualTo(2); // redondeo del suavizado de bordes
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void El_archivo_no_contiene_lo_censurado_ni_lo_recortado(RedactionKind kind, bool spotlightAbove, bool crop)
    {
        using var device = new CanvasDevice(forceSoftwareRenderer: true);
        var doc = Document(kind, spotlightAbove, crop);
        var original = doc.BaseImage;
        var (image, json) = Contents(RedactionFlattener.Flatten(doc, device));

        // Ninguna fila de la zona censurada (en trozos de 8 píxeles, para que valga con cualquier alineación).
        for (int y = Secret.Top; y < Secret.Bottom; y++)
        {
            for (int x = Secret.Left; x + 8 <= Secret.Right; x += 8) Search(original, x, y, image).ShouldBeFalse($"quedan píxeles originales en {x},{y}");
        }
        if (crop) Search(original, 2, 2, image).ShouldBeFalse("quedan píxeles de fuera del recorte");
        Search(original, 32, 22, image).ShouldBeTrue("la zona visible junto a la censura (dentro del foco) se conserva intacta");

        json.ShouldNotContain("IBAN");
        json.ShouldNotContain("redaction");
        json.ShouldNotContain(WindowTitle);
        json.ShouldContain("excel");
        doc.BaseImage.ShouldBeSameAs(original); // el documento abierto no cambia
        doc.State.HasRedactions.ShouldBeTrue();
    }

    [Fact]
    public void Lo_dibujado_encima_sigue_siendo_editable_y_lo_que_no_se_ve_desaparece()
    {
        using var device = new CanvasDevice(forceSoftwareRenderer: true);
        var flat = RedactionFlattener.Flatten(Document(), device);
        var shape = flat.State.Objects.ShouldHaveSingleItem().ShouldBeOfType<ShapeObject>();
        shape.Rect.ShouldBe(new RectF(100 - Crop.X, 50 - Crop.Y, 40, 30));
        flat.State.Crop.ShouldBeNull();
        flat.State.Presentation.CornerRadius.ShouldBe(10);
        flat.BaseImage.Width.ShouldBe(Crop.Width);
        flat.BaseImage.SourceDpi.ShouldBe(96); // el de la imagen, no el de la captura
        flat.Info.AppName.ShouldBe("excel");
    }

    [Fact]
    public void Sin_censuras_solo_se_aplica_el_recorte()
    {
        var doc = new EditorDocument(Noise(60, 40), new CaptureInfo(DateTime.Now, CaptureKind.Region));
        doc.History.Apply(doc.State.WithCrop(new PixelRect(5, 6, 20, 10)), "recorte");
        var flat = RedactionFlattener.Flatten(doc);
        flat.BaseImage.Data.ShouldBe(doc.BaseImage.Crop(new PixelRect(5, 6, 20, 10)).Data);
        flat.State.ShouldBe(DocumentState.Empty with { Objects = flat.State.Objects });
    }

    private static EditorDocument Reopen(EditorDocument document)
    {
        using var file = new MemoryStream();
        ProjectFile.Save(file, document);
        file.Position = 0;
        return ProjectFile.Load(file);
    }

    private static (byte[] Image, string Json) Contents(EditorDocument document)
    {
        using var file = new MemoryStream();
        ProjectFile.Save(file, document);
        using var zip = new ZipArchive(file, ZipArchiveMode.Read);
        byte[] Read(string name)
        {
            using var entry = zip.GetEntry(name).ShouldNotBeNull().Open();
            using var copy = new MemoryStream();
            entry.CopyTo(copy);
            return copy.ToArray();
        }
        zip.Entries.Count.ShouldBe(2);
        return (Read("image.bgra"), Encoding.UTF8.GetString(Read("document.json")));
    }

    private static bool Search(PixelBuffer original, int x, int y, byte[] haystack) =>
        haystack.AsSpan().IndexOf(original.Data.AsSpan(y * original.Stride + x * 4, 8 * 4)) >= 0;
}
