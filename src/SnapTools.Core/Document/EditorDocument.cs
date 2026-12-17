using SnapTools.Core.Geometry;
using SnapTools.Core.Imaging;

namespace SnapTools.Core.Document;

/// <summary>
/// Una captura abierta en el editor: imagen original (nunca se modifica), metadatos e historial.
/// La imagen actual es la del estado (rotada, redimensionada…) o, si no, la original.
/// </summary>
public sealed class EditorDocument
{
    private int _nextId = 1;

    public EditorDocument(PixelBuffer baseImage, CaptureInfo info, DocumentState? initialState = null)
    {
        OriginalImage = baseImage;
        Info = info;
        var state = initialState ?? DocumentState.Empty;
        History = new EditHistory(state);
        _nextId = state.Objects.Select(o => o.Id).DefaultIfEmpty(0).Max() + 1;
    }

    /// <summary>Imagen con la que se abrió el documento.</summary>
    public PixelBuffer OriginalImage { get; }

    /// <summary>Imagen base actual (la del estado, si se ha rotado o redimensionado).</summary>
    public PixelBuffer BaseImage => State.Image ?? OriginalImage;

    public CaptureInfo Info { get; }

    public EditHistory History { get; }

    public DocumentState State => History.Current;

    public PixelRect ImageBounds => new(0, 0, BaseImage.Width, BaseImage.Height);

    /// <summary>Zona que se exporta: el recorte si lo hay, si no la imagen entera.</summary>
    public PixelRect OutputBounds => State.Crop ?? ImageBounds;

    /// <summary>Zona final con la presentación (borde y sombra crecen hacia fuera del recorte).</summary>
    public PixelRect PresentedBounds => State.Presentation.OuterBounds(OutputBounds);

    public int NewId() => _nextId++;

    /// <summary>Color de la imagen base en un punto (cuentagotas, UI-03).</summary>
    public ArgbColor? SampleColor(int x, int y) =>
        x >= 0 && y >= 0 && x < BaseImage.Width && y < BaseImage.Height
            ? Unpremultiply(BaseImage.GetPixel(x, y))
            : null;

    private static ArgbColor Unpremultiply(uint bgra)
    {
        var c = ArgbColor.FromBgra(bgra);
        if (c.A is 0 or 255) return c.WithAlpha(255);
        return new ArgbColor(255, (byte)(c.R * 255 / c.A), (byte)(c.G * 255 / c.A), (byte)(c.B * 255 / c.A));
    }
}
