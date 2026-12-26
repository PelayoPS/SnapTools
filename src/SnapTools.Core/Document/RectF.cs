using System.Numerics;
using SnapTools.Core.Geometry;

namespace SnapTools.Core.Document;

/// <summary>Rectángulo en coordenadas de la imagen (píxeles, con decimales).</summary>
public readonly record struct RectF(float X, float Y, float Width, float Height)
{
    public static readonly RectF Empty = new(0, 0, 0, 0);

    public float Left => X;
    public float Top => Y;
    public float Right => X + Width;
    public float Bottom => Y + Height;
    public Vector2 TopLeft => new(X, Y);
    public Vector2 BottomRight => new(Right, Bottom);
    public Vector2 Center => new(X + Width / 2, Y + Height / 2);
    public Vector2 Size => new(Width, Height);
    public bool IsEmpty => Width <= 0 || Height <= 0;

    public static RectF From(PixelRect r) => new(r.X, r.Y, r.Width, r.Height);

    /// <summary>Rectángulo normalizado (ancho/alto positivos) a partir de dos esquinas cualesquiera.</summary>
    public static RectF FromPoints(Vector2 a, Vector2 b) =>
        new(MathF.Min(a.X, b.X), MathF.Min(a.Y, b.Y), MathF.Abs(a.X - b.X), MathF.Abs(a.Y - b.Y));

    public static RectF FromEdges(float left, float top, float right, float bottom) =>
        new(left, top, right - left, bottom - top);

    public static RectF Bounding(ReadOnlySpan<Vector2> points)
    {
        if (points.IsEmpty) return Empty;
        var min = points[0];
        var max = points[0];
        foreach (var p in points)
        {
            min = Vector2.Min(min, p);
            max = Vector2.Max(max, p);
        }
        return FromEdges(min.X, min.Y, max.X, max.Y);
    }

    public bool Contains(Vector2 p) => p.X >= X && p.X <= Right && p.Y >= Y && p.Y <= Bottom;

    public bool IntersectsWith(RectF other) =>
        other.X <= Right && other.Right >= X && other.Y <= Bottom && other.Bottom >= Y;

    public RectF Inflate(float amount) => new(X - amount, Y - amount, Width + 2 * amount, Height + 2 * amount);

    public RectF Offset(Vector2 d) => this with { X = X + d.X, Y = Y + d.Y };

    public RectF Union(RectF other)
    {
        if (IsEmpty && Width == 0 && Height == 0) return other;
        return FromEdges(MathF.Min(X, other.X), MathF.Min(Y, other.Y), MathF.Max(Right, other.Right), MathF.Max(Bottom, other.Bottom));
    }

    public RectF Intersect(RectF other)
    {
        float l = MathF.Max(X, other.X), t = MathF.Max(Y, other.Y);
        float r = MathF.Min(Right, other.Right), b = MathF.Min(Bottom, other.Bottom);
        return r <= l || b <= t ? Empty : FromEdges(l, t, r, b);
    }

    /// <summary>Lleva un punto de este rectángulo a la posición proporcional en <paramref name="target"/>.</summary>
    public Vector2 MapTo(Vector2 p, RectF target)
    {
        float x = Width == 0 ? p.X - X + target.X : target.X + (p.X - X) * target.Width / Width;
        float y = Height == 0 ? p.Y - Y + target.Y : target.Y + (p.Y - Y) * target.Height / Height;
        return new Vector2(x, y);
    }
}

/// <summary>Cálculos geométricos para el hit-testing de los objetos.</summary>
public static class GeometryMath
{
    public static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        float len2 = ab.LengthSquared();
        if (len2 < 1e-6f) return Vector2.Distance(p, a);
        float t = Math.Clamp(Vector2.Dot(p - a, ab) / len2, 0, 1);
        return Vector2.Distance(p, a + t * ab);
    }

    public static float DistanceToPolyline(Vector2 p, ReadOnlySpan<Vector2> points)
    {
        if (points.Length == 0) return float.MaxValue;
        if (points.Length == 1) return Vector2.Distance(p, points[0]);
        float best = float.MaxValue;
        for (int i = 1; i < points.Length; i++) best = MathF.Min(best, DistanceToSegment(p, points[i - 1], points[i]));
        return best;
    }

    /// <summary>Distancia aproximada al contorno de un rectángulo (0 sobre el borde).</summary>
    public static float DistanceToRectOutline(Vector2 p, RectF r)
    {
        float dx = MathF.Max(MathF.Max(r.Left - p.X, 0), p.X - r.Right);
        float dy = MathF.Max(MathF.Max(r.Top - p.Y, 0), p.Y - r.Bottom);
        if (dx > 0 || dy > 0) return MathF.Sqrt(dx * dx + dy * dy);
        // Dentro: distancia al lado más cercano.
        return MathF.Min(MathF.Min(p.X - r.Left, r.Right - p.X), MathF.Min(p.Y - r.Top, r.Bottom - p.Y));
    }

    /// <summary>Distancia aproximada al contorno de la elipse inscrita en <paramref name="r"/>.</summary>
    public static float DistanceToEllipseOutline(Vector2 p, RectF r)
    {
        float a = r.Width / 2, b = r.Height / 2;
        if (a < 0.5f || b < 0.5f) return DistanceToSegment(p, r.TopLeft, r.BottomRight);
        var c = r.Center;
        float nx = (p.X - c.X) / a, ny = (p.Y - c.Y) / b;
        float k = MathF.Sqrt(nx * nx + ny * ny);
        return MathF.Abs(k - 1) * MathF.Min(a, b);
    }

    public static bool InsideEllipse(Vector2 p, RectF r)
    {
        float a = r.Width / 2, b = r.Height / 2;
        if (a <= 0 || b <= 0) return false;
        var c = r.Center;
        float nx = (p.X - c.X) / a, ny = (p.Y - c.Y) / b;
        return nx * nx + ny * ny <= 1;
    }

    /// <summary>Ajusta el ángulo de <paramref name="end"/> respecto a <paramref name="start"/> a múltiplos de 45°.</summary>
    public static Vector2 SnapAngle45(Vector2 start, Vector2 end)
    {
        var d = end - start;
        float len = d.Length();
        if (len < 1e-3f) return end;
        float angle = MathF.Atan2(d.Y, d.X);
        float snapped = MathF.Round(angle / (MathF.PI / 4)) * (MathF.PI / 4);
        return start + new Vector2(MathF.Cos(snapped), MathF.Sin(snapped)) * len;
    }
}
