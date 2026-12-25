namespace SnapTools.Core.Document;

/// <summary>Cuentas del recorte con proporción fija.</summary>
public static class CropGeometry
{
    /// <summary>
    /// Ajusta a la proporción lo que se está arrastrando, sin salirse de la imagen: si no cabe, se hace más
    /// pequeño entero. Cortar solo lo que sobra rompería la proporción junto al borde.
    /// </summary>
    /// <param name="start">Rectángulo al empezar a arrastrar; su lado contrario al tirador no se mueve.</param>
    /// <param name="dragged">Rectángulo que marca el ratón, sin proporción.</param>
    /// <param name="sideX">Lado que se mueve: -1 el izquierdo, 1 el derecho, 0 ninguno.</param>
    /// <param name="sideY">Lado que se mueve: -1 el de arriba, 1 el de abajo, 0 ninguno.</param>
    /// <param name="aspect">Ancho / alto.</param>
    public static RectF WithAspect(RectF start, RectF dragged, int sideX, int sideY, float aspect, RectF bounds)
    {
        var (anchorX, toRight, spaceX) = Anchor(sideX, start.Left, start.Right, dragged.Left, dragged.Right, bounds.Left, bounds.Right);
        var (anchorY, toBottom, spaceY) = Anchor(sideY, start.Top, start.Bottom, dragged.Top, dragged.Bottom, bounds.Top, bounds.Bottom);

        float width = sideX == 0 ? dragged.Height * aspect
            : sideY == 0 ? dragged.Width
            : MathF.Max(dragged.Width, dragged.Height * aspect);
        width = MathF.Min(width, MathF.Min(spaceX, spaceY * aspect));
        float height = width / aspect;
        return new RectF(
            Position(sideX, anchorX, toRight, width, bounds.Left, bounds.Right),
            Position(sideY, anchorY, toBottom, height, bounds.Top, bounds.Bottom),
            width, height);
    }

    /// <summary>
    /// Píxeles enteros dentro de la imagen. Se redondea el tamaño y no los bordes: redondeando cada borde
    /// por su lado, un cuadrado puede salir con un píxel más de ancho que de alto.
    /// </summary>
    public static Geometry.PixelRect ToPixels(RectF r, int imageWidth, int imageHeight)
    {
        int w = Math.Clamp((int)MathF.Round(r.Width), 1, imageWidth), h = Math.Clamp((int)MathF.Round(r.Height), 1, imageHeight);
        return new Geometry.PixelRect(
            Math.Clamp((int)MathF.Round(r.X), 0, imageWidth - w),
            Math.Clamp((int)MathF.Round(r.Y), 0, imageHeight - h), w, h);
    }

    /// <summary>En un eje: el punto fijo, hacia dónde crece (al cruzar el lado contrario se da la vuelta) y cuánto sitio hay.</summary>
    private static (float Anchor, bool Forward, float Space) Anchor(int side, float startLow, float startHigh, float low, float high, float min, float max)
    {
        if (side == 0) return (startLow, true, max - min);
        float anchor = side < 0 ? startHigh : startLow;
        bool forward = MathF.Abs(low - anchor) <= MathF.Abs(high - anchor);
        anchor = Math.Clamp(anchor, min, max);
        return (anchor, forward, forward ? max - anchor : anchor - min);
    }

    private static float Position(int side, float anchor, bool forward, float size, float min, float max) =>
        side == 0 ? Math.Clamp(anchor, min, MathF.Max(min, max - size)) : forward ? anchor : anchor - size;
}
