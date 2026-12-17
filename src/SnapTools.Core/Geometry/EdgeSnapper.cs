namespace SnapTools.Core.Geometry;

/// <summary>
/// Imán a bordes (OVL-05): acerca un borde de la selección al borde de ventana o control más
/// próximo si está a menos de <c>threshold</c> píxeles. Los bordes son exclusivos por la derecha y
/// por abajo, como en <see cref="PixelRect"/>. Solo cuentan los rectángulos que están a la altura
/// (o anchura) del punto de referencia, para no saltar a ventanas lejanas alineadas por casualidad.
/// </summary>
public static class EdgeSnapper
{
    /// <summary>Borde vertical (x) más cercano a <paramref name="x"/> entre los rectángulos que cruzan la fila <paramref name="y"/>.</summary>
    public static int SnapX(int x, int y, IEnumerable<PixelRect> rects, int threshold)
    {
        int best = x, bestDist = threshold + 1;
        foreach (var r in rects)
        {
            if (r.IsEmpty || y < r.Top - threshold || y > r.Bottom + threshold) continue;
            Consider(r.Left, x, ref best, ref bestDist);
            Consider(r.Right, x, ref best, ref bestDist);
        }
        return best;
    }

    /// <summary>Borde horizontal (y) más cercano a <paramref name="y"/> entre los rectángulos que cruzan la columna <paramref name="x"/>.</summary>
    public static int SnapY(int x, int y, IEnumerable<PixelRect> rects, int threshold)
    {
        int best = y, bestDist = threshold + 1;
        foreach (var r in rects)
        {
            if (r.IsEmpty || x < r.Left - threshold || x > r.Right + threshold) continue;
            Consider(r.Top, y, ref best, ref bestDist);
            Consider(r.Bottom, y, ref best, ref bestDist);
        }
        return best;
    }

    /// <summary>
    /// Desplazamiento que pega un rectángulo que se mueve: el borde (izquierdo/derecho, superior/inferior)
    /// que esté más cerca de algún borde decide.
    /// </summary>
    public static (int Dx, int Dy) SnapMove(PixelRect moving, IEnumerable<PixelRect> rects, int threshold)
    {
        var list = rects as IReadOnlyCollection<PixelRect> ?? rects.ToList();
        int cy = moving.Y + moving.Height / 2, cx = moving.X + moving.Width / 2;
        int dl = SnapX(moving.Left, cy, list, threshold) - moving.Left;
        int dr = SnapX(moving.Right, cy, list, threshold) - moving.Right;
        int dt = SnapY(cx, moving.Top, list, threshold) - moving.Top;
        int db = SnapY(cx, moving.Bottom, list, threshold) - moving.Bottom;
        return (Closest(dl, dr), Closest(dt, db));
    }

    private static int Closest(int a, int b) =>
        a == 0 ? b : b == 0 ? a : Math.Abs(a) <= Math.Abs(b) ? a : b;

    private static void Consider(int edge, int value, ref int best, ref int bestDist)
    {
        int d = Math.Abs(edge - value);
        if (d < bestDist)
        {
            best = edge;
            bestDist = d;
        }
    }
}
