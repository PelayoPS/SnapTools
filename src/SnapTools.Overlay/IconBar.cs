using SnapTools.Core.Geometry;

namespace SnapTools.Overlay;

/// <summary>
/// Fila de botones con icono del overlay (barra de modos y barra rápida): dónde está cada botón y cuál hay
/// bajo un punto, en coordenadas virtuales. El valor por defecto es una barra que no se ve.
/// </summary>
internal readonly record struct IconBar(PixelRect Bounds, int ButtonSize, int Count)
{
    /// <summary>Barra para un monitor con esa escala, colocada en el origen: después se mueve con <see cref="At"/>.</summary>
    public static IconBar Measure(int count, double scale)
    {
        int size = (int)Math.Round(34 * scale), padding = (int)Math.Round(4 * scale);
        return new IconBar(new PixelRect(0, 0, count * size + 2 * padding, size + 2 * padding), size, count);
    }

    public IconBar At(int x, int y) => this with { Bounds = Bounds with { X = x, Y = y } };

    private int Padding => (Bounds.Height - ButtonSize) / 2;

    public PixelRect ButtonRect(int index) => new(Bounds.X + Padding + index * ButtonSize, Bounds.Y + Padding, ButtonSize, ButtonSize);

    /// <summary>Botón bajo el punto, o -1. El margen es del botón más cercano: un clic en la barra nunca llega a lo que hay detrás.</summary>
    public int IndexAt(PixelPoint p) =>
        Bounds.Contains(p) ? Math.Clamp((p.X - Bounds.X - Padding) / ButtonSize, 0, Count - 1) : -1;
}
