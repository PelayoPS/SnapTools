using System.Numerics;
using SnapTools.Core.Geometry;

namespace SnapTools.Core.Document;

/// <summary>
/// Presentación de la imagen exportada (BRD-01…03): borde, esquinas redondeadas y sombra.
/// Se aplica después del recorte (§5.3: esquinas → borde → sombra). El borde y la sombra quedan
/// <b>fuera</b> de la captura, así que nunca tapan contenido; la imagen exportada crece.
/// </summary>
public sealed record Presentation(
    float BorderWidth,
    ArgbColor BorderColor,
    float CornerRadius,
    bool Shadow,
    ArgbColor ShadowColor,
    float ShadowBlur,
    Vector2 ShadowOffset)
{
    public static readonly Presentation None = new(0, ArgbColor.Black, 0, false, ArgbColor.Black.WithAlpha(110), 16, new Vector2(0, 6));

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsNone => BorderWidth <= 0 && CornerRadius <= 0 && !Shadow;

    /// <summary>Radio exterior (incluye el borde).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public float OuterRadius => CornerRadius <= 0 ? 0 : CornerRadius + BorderWidth;

    /// <summary>Espacio que ocupa la sombra alrededor de la forma, por lado.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public EdgeInsets ShadowExtent
    {
        get
        {
            if (!Shadow) return default;
            int blur = (int)MathF.Ceiling(ShadowBlur * 1.5f);
            return new EdgeInsets(
                Math.Max(0, blur - (int)MathF.Floor(ShadowOffset.X)),
                Math.Max(0, blur - (int)MathF.Floor(ShadowOffset.Y)),
                Math.Max(0, blur + (int)MathF.Ceiling(ShadowOffset.X)),
                Math.Max(0, blur + (int)MathF.Ceiling(ShadowOffset.Y)));
        }
    }

    /// <summary>Margen total alrededor del contenido: borde + sombra.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public EdgeInsets Padding
    {
        get
        {
            int b = (int)MathF.Ceiling(MathF.Max(0, BorderWidth));
            var s = ShadowExtent;
            return new EdgeInsets(b + s.Left, b + s.Top, b + s.Right, b + s.Bottom);
        }
    }

    /// <summary>Rectángulo final (en coordenadas de documento) para un contenido dado.</summary>
    public PixelRect OuterBounds(PixelRect content)
    {
        var p = Padding;
        return PixelRect.FromEdges(content.Left - p.Left, content.Top - p.Top, content.Right + p.Right, content.Bottom + p.Bottom);
    }

    /// <summary>Forma con borde (contenido + grosor del borde).</summary>
    public RectF ShapeBounds(PixelRect content) =>
        new RectF(content.X, content.Y, content.Width, content.Height).Inflate(MathF.Max(0, BorderWidth));

    public Presentation Normalize() => this with
    {
        BorderWidth = Math.Clamp(BorderWidth, 0, 200),
        CornerRadius = Math.Clamp(CornerRadius, 0, 500),
        ShadowBlur = Math.Clamp(ShadowBlur, 0, 200),
        ShadowOffset = Vector2.Clamp(ShadowOffset, new Vector2(-200), new Vector2(200)),
    };
}

/// <summary>Grosor por lado, en píxeles.</summary>
public readonly record struct EdgeInsets(int Left, int Top, int Right, int Bottom)
{
    public int Horizontal => Left + Right;
    public int Vertical => Top + Bottom;
}
