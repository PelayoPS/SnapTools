using Shouldly;
using SnapTools.Core.Document;
using SnapTools.Core.Imaging;

namespace SnapTools.Core.Tests.Document;

public class EditHistoryTests
{
    private static ShapeObject Box(int id, float x = 0) =>
        new(id, ShapeKind.Rectangle, new RectF(x, 0, 10, 10), new StrokeStyle(ArgbColor.Red, 2), FillMode.Outline, ArgbColor.Red);

    [Fact]
    public void Deshacer_y_rehacer()
    {
        var h = new EditHistory(DocumentState.Empty);
        int changes = 0;
        h.Changed += () => changes++;

        h.Apply(h.Current.Add(Box(1)), "Añadir");
        h.Apply(h.Current.Add(Box(2)), "Añadir");
        h.Current.Objects.Count.ShouldBe(2);
        h.UndoLabel.ShouldBe("Añadir");

        h.Undo().ShouldBeTrue();
        h.Current.Objects.Count.ShouldBe(1);
        h.CanRedo.ShouldBeTrue();
        h.RedoLabel.ShouldBe("Añadir");

        h.Redo().ShouldBeTrue();
        h.Current.Objects.Count.ShouldBe(2);
        h.Redo().ShouldBeFalse();

        h.Undo(); h.Undo();
        h.Undo().ShouldBeFalse();
        h.Current.ShouldBeSameAs(DocumentState.Empty);
        changes.ShouldBe(6);
        h.Version.ShouldBe(6);
    }

    [Fact]
    public void Un_cambio_nuevo_borra_el_rehacer()
    {
        var h = new EditHistory(DocumentState.Empty);
        h.Apply(h.Current.Add(Box(1)), "a");
        h.Undo();
        h.Apply(h.Current.Add(Box(2)), "b");
        h.CanRedo.ShouldBeFalse();
    }

    [Fact]
    public void Aplicar_el_mismo_estado_no_hace_nada()
    {
        var h = new EditHistory(DocumentState.Empty);
        h.Apply(h.Current, "nada");
        h.CanUndo.ShouldBeFalse();
    }

    [Fact]
    public void Las_ediciones_continuas_se_fusionan()
    {
        var h = new EditHistory(DocumentState.Empty);
        h.Apply(h.Current.Add(Box(1)), "Añadir");
        for (int x = 1; x <= 20; x++) h.Apply(h.Current.Replace(Box(1, x)), "Mover", mergeKey: "move:1");
        h.UndoCount.ShouldBe(2);
        h.Current.Find(1)!.Frame.X.ShouldBe(20);

        h.EndMerge();
        h.Apply(h.Current.Replace(Box(1, 50)), "Mover", mergeKey: "move:1");
        h.UndoCount.ShouldBe(3);

        h.Undo();
        h.Current.Find(1)!.Frame.X.ShouldBe(20);
        h.Undo();
        h.Current.Find(1)!.Frame.X.ShouldBe(0);
    }

    [Fact]
    public void El_limite_de_memoria_descarta_los_pasos_antiguos()
    {
        var h = new EditHistory(DocumentState.Empty) { MemoryLimitBytes = 2_000 };
        for (int i = 1; i <= 50; i++) h.Apply(h.Current.Add(Box(i)), "Añadir");
        h.UndoBytes.ShouldBeLessThanOrEqualTo(2_000);
        h.UndoCount.ShouldBeLessThan(50);
        h.UndoCount.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void El_coste_cuenta_solo_lo_que_cambia()
    {
        var one = DocumentState.Empty.Add(Box(1));
        var two = one.Add(Box(2));
        EditHistory.EstimateCost(one, two).ShouldBe(64 + 128);
        EditHistory.EstimateCost(two, two.Replace(Box(1, 5))).ShouldBe(64 + 128);
    }

    [Fact]
    public void Documento_ids_recorte_y_cuentagotas()
    {
        var image = new PixelBuffer(4, 4);
        image.SetPixel(1, 1, 0xFF336699);
        image.SetPixel(2, 2, 0x80402010); // premultiplicado, alfa 128
        var doc = new EditorDocument(image, new CaptureInfo(DateTime.Now, CaptureKind.Region, null, null));

        doc.NewId().ShouldBe(1);
        doc.NewId().ShouldBe(2);
        doc.OutputBounds.ShouldBe(new Core.Geometry.PixelRect(0, 0, 4, 4));
        doc.History.Apply(doc.State.WithCrop(new Core.Geometry.PixelRect(1, 1, 2, 2)), "Recortar");
        doc.OutputBounds.ShouldBe(new Core.Geometry.PixelRect(1, 1, 2, 2));

        doc.SampleColor(1, 1).ShouldBe(ArgbColor.FromRgb(0x33, 0x66, 0x99));
        doc.SampleColor(2, 2).ShouldBe(ArgbColor.FromRgb(0x7F, 0x3F, 0x1F));
        doc.SampleColor(10, 0).ShouldBeNull();
    }
}
