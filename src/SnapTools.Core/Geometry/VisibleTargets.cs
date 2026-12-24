namespace SnapTools.Core.Geometry;

/// <summary>
/// Objetivos que se pueden recorrer con el teclado en el overlay (NFR-09): de una lista de ventanas
/// en orden Z, las que se ven de verdad en la pantalla congelada.
/// </summary>
public static class VisibleTargets
{
    /// <summary>Área visible mínima, en píxeles: menos que esto es un resto que asoma entre dos ventanas.</summary>
    public const long MinArea = 24 * 24;

    /// <summary>Índices de los rectángulos que se ven, en el mismo orden (el primero es el de más arriba).</summary>
    public static List<int> Find(IReadOnlyList<PixelRect> zOrdered, long minArea = MinArea)
    {
        var result = new List<int>();
        for (int i = 0; i < zOrdered.Count; i++)
        {
            if (VisibleArea(zOrdered, i) >= minArea) result.Add(i);
        }
        return result;
    }

    /// <summary>Píxeles del rectángulo <paramref name="index"/> que no tapa ninguno de los anteriores.</summary>
    public static long VisibleArea(IReadOnlyList<PixelRect> zOrdered, int index)
    {
        var pieces = new List<PixelRect> { zOrdered[index] };
        for (int above = 0; above < index && pieces.Count > 0; above++)
        {
            var remaining = new List<PixelRect>(pieces.Count + 3);
            foreach (var piece in pieces) Subtract(piece, zOrdered[above], remaining);
            pieces = remaining;
        }
        return pieces.Where(p => !p.IsEmpty).Sum(p => (long)p.Width * p.Height);
    }

    /// <summary>Añade a <paramref name="output"/> lo que queda de <paramref name="r"/> al quitarle <paramref name="cut"/> (hasta 4 trozos).</summary>
    private static void Subtract(PixelRect r, PixelRect cut, List<PixelRect> output)
    {
        var hole = r.Intersect(cut);
        if (hole.IsEmpty)
        {
            output.Add(r);
            return;
        }
        Add(PixelRect.FromEdges(r.Left, r.Top, r.Right, hole.Top));
        Add(PixelRect.FromEdges(r.Left, hole.Bottom, r.Right, r.Bottom));
        Add(PixelRect.FromEdges(r.Left, hole.Top, hole.Left, hole.Bottom));
        Add(PixelRect.FromEdges(hole.Right, hole.Top, r.Right, hole.Bottom));

        void Add(PixelRect part)
        {
            if (!part.IsEmpty) output.Add(part);
        }
    }

    /// <summary>Siguiente posición al pulsar Tab (o Mayús+Tab), en círculo. Con <paramref name="current"/> negativo empieza por un extremo.</summary>
    public static int Next(int count, int current, bool backwards)
    {
        if (count <= 0) return -1;
        if (current < 0) return backwards ? count - 1 : 0;
        return (current + (backwards ? count - 1 : 1)) % count;
    }
}
