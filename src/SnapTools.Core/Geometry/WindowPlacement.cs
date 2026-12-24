namespace SnapTools.Core.Geometry;

/// <summary>Tamaño y posición con los que se abre una ventana, en píxeles físicos.</summary>
public static class WindowPlacement
{
    /// <summary>
    /// Ventana centrada, del tamaño pedido y sin pasar del 90 % del área de trabajo. Solo pasa de ahí si hace
    /// falta para llegar al mínimo, y nunca se sale del área: con una pantalla pequeña o muy ampliada, el
    /// mínimo puede no caber.
    /// </summary>
    public static PixelRect Center(PixelRect workArea, double width, double height, double minWidth = 0, double minHeight = 0)
    {
        int w = Fit(width, minWidth, workArea.Width), h = Fit(height, minHeight, workArea.Height);
        return new PixelRect(workArea.X + (workArea.Width - w) / 2, workArea.Y + (workArea.Height - h) / 2, w, h);
    }

    // No es un Math.Clamp: lanza una excepción cuando el mínimo es mayor que el máximo.
    private static int Fit(double wanted, double min, int available) =>
        (int)Math.Min(available, Math.Max(min, Math.Min(wanted, available * 0.9)));
}
