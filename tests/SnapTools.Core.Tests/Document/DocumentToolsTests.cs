using System.Collections.Immutable;
using System.Numerics;
using Shouldly;
using SnapTools.Core.Document;
using SnapTools.Core.Geometry;
using SnapTools.Core.Imaging;

namespace SnapTools.Core.Tests.Document;

/// <summary>Contador, foco, rotar/voltear/redimensionar y proyecto .snapt.</summary>
public class DocumentToolsTests
{
    private static PixelBuffer Numbered(int w, int h)
    {
        var image = new PixelBuffer(w, h);
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++) image.SetPixel(x, y, 0xFF000000u | (uint)(y * w + x));
        }
        return image;
    }

    private static EditorDocument Doc(int w = 40, int h = 20) =>
        new(Numbered(w, h), new CaptureInfo(new DateTime(2026, 12, 17, 9, 0, 0), CaptureKind.Window, "app", "título", 144));

    [Theory]
    [InlineData(OrientationOp.RotateRight, 0, 0, 2, 0)]   // (0,0) → (h-1, 0)
    [InlineData(OrientationOp.RotateLeft, 0, 0, 0, 3)]    // (0,0) → (0, w-1)
    [InlineData(OrientationOp.Rotate180, 0, 0, 3, 2)]
    [InlineData(OrientationOp.FlipHorizontal, 0, 0, 3, 0)]
    [InlineData(OrientationOp.FlipVertical, 0, 0, 0, 2)]
    public void Orientation_moves_pixels(OrientationOp op, int x, int y, int nx, int ny)
    {
        var image = Numbered(4, 3);
        var result = ImageOps.Apply(image, op);
        result.GetPixel(nx, ny).ShouldBe(image.GetPixel(x, y));
        bool swap = op is OrientationOp.RotateRight or OrientationOp.RotateLeft;
        result.Width.ShouldBe(swap ? 3 : 4);
    }

    [Fact]
    public void Four_right_rotations_return_the_original()
    {
        var image = Numbered(5, 3);
        var r = image;
        for (int i = 0; i < 4; i++) r = ImageOps.Apply(r, OrientationOp.RotateRight);
        r.Data.ShouldBe(image.Data);
    }

    [Fact]
    public void Resize_keeps_flat_colors_and_premultiplication()
    {
        var image = new PixelBuffer(10, 10);
        for (int y = 0; y < 10; y++)
        {
            for (int x = 0; x < 10; x++) image.SetPixel(x, y, x < 5 ? 0xFF2040A0u : 0x80400000u);
        }
        foreach (var (w, h) in new[] { (5, 5), (3, 7), (25, 25) })
        {
            var r = ImageOps.Resize(image, w, h);
            r.Width.ShouldBe(w);
            r.GetPixel(0, 0).ShouldBe(0xFF2040A0u); // zonas planas intactas
            for (int i = 0; i < r.Data.Length; i += 4)
            {
                r.Data[i].ShouldBeLessThanOrEqualTo(r.Data[i + 3]);
                r.Data[i + 2].ShouldBeLessThanOrEqualTo(r.Data[i + 3]);
            }
        }
        ImageOps.Resize(image, 10, 10).Data.ShouldBe(image.Data);
    }

    [Fact]
    public void Shrinking_averages_exactly_the_pixels_each_one_covers()
    {
        var random = new Random(7);
        var image = new PixelBuffer(60, 90);
        random.NextBytes(image.Data);
        for (int i = 3; i < image.Data.Length; i += 4) image.Data[i] = 255;

        var small = ImageOps.Resize(image, 20, 30); // cada píxel cubre 3 × 3

        for (int y = 0; y < 30; y++)
        {
            for (int x = 0; x < 20; x++)
            {
                for (int channel = 0; channel < 4; channel++)
                {
                    double sum = 0;
                    for (int j = 0; j < 9; j++) sum += image.Data[((y * 3 + j / 3) * 60 + x * 3 + j % 3) * 4 + channel];
                    ((double)small.Data[(y * 20 + x) * 4 + channel]).ShouldBe(sum / 9, tolerance: 0.51);
                }
            }
        }
    }

    [Fact]
    public void Rotating_the_document_moves_annotations_and_crop_and_can_be_undone()
    {
        var doc = Doc(40, 20);
        var arrow = new LineObject(doc.NewId(), new Vector2(0, 0), new Vector2(10, 5), new StrokeStyle(ArgbColor.Red, 4), ArrowHead.None, ArrowHead.Filled);
        var text = new TextObject(doc.NewId(), new Vector2(30, 2), "Hola", new TextStyle("Segoe UI", 12, ArgbColor.Black), new Vector2(8, 4));
        doc.History.Apply(doc.State.Add(arrow).Add(text).WithCrop(new PixelRect(0, 0, 20, 10)));

        doc.History.Apply(DocumentOperations.Orient(doc, OrientationOp.RotateRight));
        doc.BaseImage.Width.ShouldBe(20);
        doc.BaseImage.Height.ShouldBe(40);
        var rotated = (LineObject)doc.State.Find(arrow.Id)!;
        rotated.Start.ShouldBe(new Vector2(20, 0));
        rotated.End.ShouldBe(new Vector2(15, 10));
        doc.State.Crop.ShouldBe(new PixelRect(10, 0, 10, 20));

        // El texto no se gira: conserva su tamaño y se mueve su centro.
        var t = (TextObject)doc.State.Find(text.Id)!;
        t.Size.ShouldBe(text.Size);
        (t.Frame.Center - new Vector2(20 - text.Frame.Center.Y, text.Frame.Center.X)).Length().ShouldBeLessThan(0.01f);

        doc.History.Undo();
        doc.BaseImage.ShouldBeSameAs(doc.OriginalImage);
        doc.State.Find(arrow.Id).ShouldBe(arrow);
    }

    [Fact]
    public void Resizing_scales_geometry_and_stroke_widths()
    {
        var doc = Doc(40, 20);
        var shape = new ShapeObject(doc.NewId(), ShapeKind.Rectangle, new RectF(4, 4, 10, 6), new StrokeStyle(ArgbColor.Red, 4), FillMode.Outline, ArgbColor.Red);
        doc.History.Apply(doc.State.Add(shape));
        doc.History.Apply(DocumentOperations.Resize(doc, 20, 10));
        var s = (ShapeObject)doc.State.Find(shape.Id)!;
        s.Rect.ShouldBe(new RectF(2, 2, 5, 3));
        s.Style.Width.ShouldBe(2);
        DocumentOperations.KeepAspect(20, 40, 20).ShouldBe(10);
        doc.History.UndoBytes.ShouldBeGreaterThan(20 * 10 * 4); // la imagen cuenta para el límite del historial
    }

    [Fact]
    public void Counter_numbering_and_geometry()
    {
        var c = new CounterObject(1, new Vector2(50, 50), 3, 12, ArgbColor.Red, ArgbColor.White);
        CounterObject.NextNumber([c, c with { Id = 2, Number = 7 }]).ShouldBe(8);
        CounterObject.NextNumber([]).ShouldBe(1);
        c.HitTest(new Vector2(58, 50), 0).ShouldBeTrue();
        c.HitTest(new Vector2(70, 50), 2).ShouldBeFalse();
        var t = (CounterObject)c.Transform(c.Frame, new RectF(0, 0, 48, 96));
        t.Radius.ShouldBe(24);
        ((CounterObject)c.Remap(p => p * 2, 2)).Center.ShouldBe(new Vector2(100, 100));
    }

    [Fact]
    public void Spotlight_hit_test_by_shape()
    {
        var rect = new SpotlightObject(1, new RectF(0, 0, 20, 20), ShapeKind.Rectangle, 0.6f);
        var ellipse = rect with { Shape = ShapeKind.Ellipse };
        rect.HitTest(new Vector2(1, 1), 0).ShouldBeTrue();
        ellipse.HitTest(new Vector2(1, 1), 0).ShouldBeFalse();
        ellipse.HitTest(new Vector2(10, 10), 0).ShouldBeTrue();
    }

    [Fact]
    public void Objects_inside_a_spotlight_can_still_be_selected()
    {
        var doc = Doc(100, 100);
        var counter = new CounterObject(doc.NewId(), new Vector2(50, 50), 1, 12, ArgbColor.Red, ArgbColor.Red);
        var spotlight = new SpotlightObject(doc.NewId(), new RectF(10, 10, 80, 80), ShapeKind.Rectangle, 0.6f);
        var state = doc.State.Add(counter).Add(spotlight);
        state.HitTest(new Vector2(50, 50), 0).ShouldBe(counter);
        state.HitTest(new Vector2(20, 20), 0).ShouldBe(spotlight);
        state.HitTest(new Vector2(5, 5), 0).ShouldBeNull();
    }

    [Fact]
    public void Project_round_trip_keeps_every_annotation_type()
    {
        var doc = Doc(30, 20);
        var objects = new Annotation[]
        {
            new StrokeObject(doc.NewId(), [new Vector2(1, 2), new Vector2(3.5f, 4)], new StrokeStyle(ArgbColor.Red, 3, 0.5f, DashStyle.Dot), true),
            new LineObject(doc.NewId(), new Vector2(0, 0), new Vector2(9, 9), new StrokeStyle(ArgbColor.Black, 2), ArrowHead.Open, ArrowHead.Filled),
            new ShapeObject(doc.NewId(), ShapeKind.Ellipse, new RectF(1, 1, 5, 6), new StrokeStyle(ArgbColor.Yellow, 1), FillMode.Both, ArgbColor.FromRgb(1, 2, 3).WithAlpha(128)),
            new TextObject(doc.NewId(), new Vector2(2, 3), "Línea 1\n\"comillas\"", new TextStyle("Consolas", 18, ArgbColor.White, Bold: true, Background: ArgbColor.Black, Outline: null), new Vector2(40, 22)),
            new RedactionObject(doc.NewId(), new RectF(4, 4, 8, 8), RedactionKind.Blur, 9, ArgbColor.Black),
            new CounterObject(doc.NewId(), new Vector2(15, 10), 2, 9, ArgbColor.Red, ArgbColor.White),
            new SpotlightObject(doc.NewId(), new RectF(5, 5, 10, 5), ShapeKind.Ellipse, 0.7f),
        };
        var state = doc.State;
        foreach (var o in objects) state = state.Add(o);
        doc.History.Apply(state.WithCrop(new PixelRect(1, 1, 20, 15)).WithPresentation(Presentation.None with { BorderWidth = 3, Shadow = true }));

        using var ms = new MemoryStream();
        ProjectFile.Save(ms, doc);
        ms.Position = 0;
        using (var zip = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Read, leaveOpen: true))
        using (var reader = new StreamReader(zip.GetEntry("document.json")!.Open()))
        {
            var json = reader.ReadToEnd();
            json.ShouldNotContain("\"frame\"");   // propiedades calculadas: no se guardan
            json.ShouldNotContain("\"bounds\"");
            json.ShouldNotContain("estimatedBytes");
        }
        ms.Position = 0;
        var loaded = ProjectFile.Load(ms);

        loaded.BaseImage.Data.ShouldBe(doc.BaseImage.Data);
        loaded.BaseImage.SourceDpi.ShouldBe(doc.BaseImage.SourceDpi);
        loaded.Info.ShouldBe(doc.Info);
        loaded.State.Crop.ShouldBe(doc.State.Crop);
        loaded.State.Presentation.ShouldBe(doc.State.Presentation);
        loaded.State.Objects.Count.ShouldBe(objects.Length);
        for (int i = 0; i < objects.Length; i++)
        {
            var a = objects[i];
            var b = loaded.State.Objects[i];
            b.GetType().ShouldBe(a.GetType());
            if (a is StrokeObject sa)
            {
                var sb = (StrokeObject)b;
                sb.Points.ShouldBe(sa.Points);
                sb.Style.ShouldBe(sa.Style);
            }
            else
            {
                b.ShouldBe(a);
            }
        }
        loaded.NewId().ShouldBe(objects.Length + 1); // los IDs nuevos no chocan con los cargados
    }

    [Fact]
    public void Project_saves_the_rotated_image()
    {
        var doc = Doc(6, 4);
        doc.History.Apply(DocumentOperations.Orient(doc, OrientationOp.RotateLeft));
        using var ms = new MemoryStream();
        ProjectFile.Save(ms, doc);
        ms.Position = 0;
        var loaded = ProjectFile.Load(ms);
        loaded.BaseImage.Width.ShouldBe(4);
        loaded.BaseImage.Data.ShouldBe(doc.BaseImage.Data);
    }

    /// <summary>La copia de recuperación cambia las anotaciones una y otra vez sin volver a comprimir la imagen.</summary>
    [Fact]
    public void Updating_a_project_changes_the_annotations_and_keeps_the_image()
    {
        var doc = Doc(6, 4);
        var folder = Directory.CreateTempSubdirectory("snaptools-");
        try
        {
            var path = Path.Combine(folder.FullName, "copia.snapt");
            ProjectFile.Save(path, doc);
            for (int count = 1; count <= 3; count++)
            {
                doc.History.Apply(doc.State.Add(new CounterObject(doc.NewId(), new Vector2(2, 2), count, 9, ArgbColor.Red, ArgbColor.White)));
                ProjectFile.UpdateDocument(path, doc.BaseImage, doc.Info, doc.State);

                var loaded = ProjectFile.Load(path);
                loaded.State.Objects.ShouldBe(doc.State.Objects);
                loaded.BaseImage.Data.ShouldBe(doc.BaseImage.Data);
            }

            File.WriteAllBytes(path, [1, 2, 3]);
            Should.Throw<InvalidDataException>(() => ProjectFile.UpdateDocument(path, doc.BaseImage, doc.Info, doc.State));
            folder.GetFiles().Length.ShouldBe(1, "no queda ningún temporal");
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void Corrupt_projects_are_rejected()
    {
        Should.Throw<InvalidDataException>(() => ProjectFile.Load(new MemoryStream([1, 2, 3])));

        using var ms = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var w = new StreamWriter(zip.CreateEntry("document.json").Open()))
            {
                w.Write("""{"version":1,"width":100000,"height":100000,"sourceDpi":96,"info":{"timestamp":"2026-01-01T00:00:00","kind":"File"},"presentation":{"borderWidth":0,"borderColor":"#000000","cornerRadius":0,"shadow":false,"shadowColor":"#000000","shadowBlur":0,"shadowOffset":[0,0]},"objects":[]}""");
            }
            zip.CreateEntry("image.bgra").Open().Dispose();
        }
        ms.Position = 0;
        Should.Throw<InvalidDataException>(() => ProjectFile.Load(ms));
        ProjectFile.IsProject("a.SNAPT").ShouldBeTrue();
    }

    private const string Stroke = "\"style\":{\"color\":\"#FF0000\",\"width\":3,\"opacity\":1,\"dash\":\"Solid\"}";
    private const string Line = "{\"type\":\"line\",\"id\":1,\"start\":[0,0],\"end\":[5,5]," + Stroke + "}";

    /// <summary>JSON correcto con objetos que el editor nunca crea: dibujarlos lo cerraría.</summary>
    [Theory]
    [InlineData("null")]
    [InlineData("{\"id\":1}")]                                                                      // sin tipo
    [InlineData("{\"type\":\"stroke\",\"id\":1,\"highlighter\":false," + Stroke + "}")]             // sin puntos
    [InlineData("{\"type\":\"stroke\",\"id\":1,\"points\":[],\"highlighter\":false," + Stroke + "}")]
    [InlineData("{\"type\":\"line\",\"id\":1,\"start\":[0,0],\"end\":[5,5]}")]                      // sin estilo
    [InlineData("{\"type\":\"line\",\"id\":1,\"start\":[0,0],\"end\":[1e999,5]," + Stroke + "}")]
    [InlineData("{\"type\":\"line\",\"id\":2147483647,\"start\":[0,0],\"end\":[5,5]," + Stroke + "}")]
    [InlineData(Line + "," + Line)]                                                                 // mismo id
    [InlineData("{\"type\":\"text\",\"id\":1,\"position\":[0,0],\"text\":\"a\",\"size\":[1,1],\"style\":{\"fontFamily\":\"Arial\",\"fontSize\":0,\"color\":\"#FF0000\"}}")]
    [InlineData("{\"type\":\"redaction\",\"id\":1,\"rect\":[0,0,-5,5],\"kind\":\"Solid\",\"strength\":5,\"color\":\"#000000\"}")]
    [InlineData("{\"type\":\"redaction\",\"id\":1,\"rect\":[0,0,5,5],\"kind\":77,\"strength\":5,\"color\":\"#000000\"}")]
    public void Projects_with_invalid_objects_are_rejected(string objects)
    {
        var error = Should.Throw<InvalidDataException>(() => ProjectFile.Load(ProjectWith(objects)));
        error.Message.ShouldBe(SnapTools.Core.Localization.Strings.ProjectDamaged);
    }

    [Fact]
    public void The_sample_used_for_invalid_projects_is_valid() =>
        ProjectFile.Load(ProjectWith(Line)).State.Objects.Count.ShouldBe(1);

    /// <summary>Win2D abriría estas rutas al dibujar: con una de red, conectaría con otro equipo.</summary>
    [Theory]
    [InlineData(@"\\equipo\carpeta\a.ttf#Impact")]
    [InlineData("//equipo/carpeta/a.ttf#Impact")]
    [InlineData(@"C:\carpeta\a.ttf#Impact")]
    [InlineData("file://equipo/a.ttf#Impact")]
    [InlineData(@"Arial, \\equipo\a.ttf#Impact")]
    [InlineData("a#b")]
    [InlineData(" ")]
    public void A_font_that_is_not_a_plain_name_is_replaced(string font)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(font);
        var text = "{\"type\":\"text\",\"id\":1,\"position\":[0,0],\"text\":\"a\",\"size\":[1,1],\"style\":{\"fontFamily\":" + json + ",\"fontSize\":12,\"color\":\"#FF0000\"}}";
        var loaded = ProjectFile.Load(ProjectWith(text)).State.Objects[0].ShouldBeOfType<TextObject>();
        loaded.Style.FontFamily.ShouldBe("Segoe UI");
        (new TextStyle("Arial", 12, ArgbColor.Black) with { FontFamily = font }).FontFamily.ShouldBe("Segoe UI");
        new SnapTools.Core.Settings.ToolStyleSettings { FontFamily = font }.Normalize().FontFamily.ShouldBe("Segoe UI");
    }

    [Theory]
    [InlineData("Consolas")]
    [InlineData("Comic Sans MS")]
    [InlineData("Segoe UI Variable Display")]
    [InlineData("游ゴシック")]
    public void Installed_font_names_are_kept(string font) => new TextStyle(font, 12, ArgbColor.Black).FontFamily.ShouldBe(font);

    [Fact]
    public void A_document_that_decompresses_to_too_much_is_rejected()
    {
        using var bomb = ProjectWith(Line + new string(' ', ProjectFile.MaxDocumentBytes));
        bomb.Length.ShouldBeLessThan(1 << 20);
        Should.Throw<InvalidDataException>(() => ProjectFile.Load(bomb)).Message.ShouldBe(SnapTools.Core.Localization.Strings.ProjectDamaged);
        ProjectFile.Load(ProjectWith(Line + new string(' ', 1 << 20))).State.Objects.Count.ShouldBe(1);
    }

    private static MemoryStream ProjectWith(string objects)
    {
        var ms = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var w = new StreamWriter(zip.CreateEntry("document.json").Open()))
            {
                w.Write("{\"version\":1,\"width\":2,\"height\":2,\"sourceDpi\":96,\"objects\":[" + objects + "]}");
            }
            using var image = zip.CreateEntry("image.bgra").Open();
            image.Write(new byte[16]);
        }
        ms.Position = 0;
        return ms;
    }
}
