namespace SnapTools.Core.Geometry;

/// <summary>
/// Rectángulo en píxeles físicos (ADR-003). En captura y overlay usa coordenadas del
/// escritorio virtual (pueden ser negativas); en el editor, coordenadas de la imagen.
/// </summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public static readonly PixelRect Empty = new(0, 0, 0, 0);

    public int Left => X;
    public int Top => Y;
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public bool IsEmpty => Width <= 0 || Height <= 0;
    public PixelPoint TopLeft => new(X, Y);
    public PixelPoint Center => new(X + Width / 2, Y + Height / 2);

    public static PixelRect FromEdges(int left, int top, int right, int bottom) =>
        new(left, top, right - left, bottom - top);

    /// <summary>Rectángulo normalizado entre dos puntos (incluye ambos extremos como bordes).</summary>
    public static PixelRect FromPoints(PixelPoint a, PixelPoint b) =>
        FromEdges(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));

    public bool Contains(PixelPoint p) => p.X >= X && p.X < Right && p.Y >= Y && p.Y < Bottom;

    public bool Contains(PixelRect r) => r.X >= X && r.Y >= Y && r.Right <= Right && r.Bottom <= Bottom;

    public bool IntersectsWith(PixelRect r) => r.X < Right && X < r.Right && r.Y < Bottom && Y < r.Bottom;

    public PixelRect Intersect(PixelRect r)
    {
        int l = Math.Max(X, r.X), t = Math.Max(Y, r.Y);
        int rr = Math.Min(Right, r.Right), b = Math.Min(Bottom, r.Bottom);
        return rr > l && b > t ? FromEdges(l, t, rr, b) : Empty;
    }

    public PixelRect Union(PixelRect r)
    {
        if (IsEmpty) return r;
        if (r.IsEmpty) return this;
        return FromEdges(Math.Min(X, r.X), Math.Min(Y, r.Y), Math.Max(Right, r.Right), Math.Max(Bottom, r.Bottom));
    }

    public PixelRect Offset(int dx, int dy) => this with { X = X + dx, Y = Y + dy };

    public PixelRect Inflate(int d) => new(X - d, Y - d, Width + 2 * d, Height + 2 * d);

    public override string ToString() => $"{X},{Y} {Width}×{Height}";
}

public readonly record struct PixelPoint(int X, int Y)
{
    public PixelPoint Offset(int dx, int dy) => new(X + dx, Y + dy);
    public override string ToString() => $"{X},{Y}";
}
