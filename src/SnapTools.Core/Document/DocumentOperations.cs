using System.Numerics;
using SnapTools.Core.Geometry;
using SnapTools.Core.Imaging;

namespace SnapTools.Core.Document;

/// <summary>
/// Operaciones sobre la imagen entera (EDT-02/03) que también mueven las anotaciones y el recorte.
/// Devuelven un estado nuevo, deshacible como cualquier otra edición.
/// </summary>
public static class DocumentOperations
{
    public static DocumentState Orient(EditorDocument document, OrientationOp op)
    {
        var image = document.BaseImage;
        float w = image.Width, h = image.Height;
        Func<Vector2, Vector2> map = op switch
        {
            OrientationOp.RotateRight => p => new Vector2(h - p.Y, p.X),
            OrientationOp.RotateLeft => p => new Vector2(p.Y, w - p.X),
            OrientationOp.Rotate180 => p => new Vector2(w - p.X, h - p.Y),
            OrientationOp.FlipHorizontal => p => new Vector2(w - p.X, p.Y),
            _ => p => new Vector2(p.X, h - p.Y),
        };
        return Remap(document.State, ImageOps.Apply(image, op), map, 1f);
    }

    /// <summary>Redimensiona la imagen; anotaciones, grosores y recorte se escalan igual.</summary>
    public static DocumentState Resize(EditorDocument document, int width, int height)
    {
        var image = document.BaseImage;
        float sx = (float)width / image.Width, sy = (float)height / image.Height;
        return Remap(document.State, ImageOps.Resize(image, width, height), p => new Vector2(p.X * sx, p.Y * sy), (sx + sy) / 2);
    }

    /// <summary>Tamaño que conserva la proporción al cambiar un lado.</summary>
    public static int KeepAspect(int changed, int changedOriginal, int otherOriginal) =>
        Math.Max(1, (int)Math.Round((double)changed * otherOriginal / changedOriginal));

    private static DocumentState Remap(DocumentState state, PixelBuffer image, Func<Vector2, Vector2> map, float scale)
    {
        var objects = state.Objects.ConvertAll(o => o.Remap(map, scale));
        PixelRect? crop = null;
        if (state.Crop is { } c)
        {
            var r = RectF.FromPoints(map(new Vector2(c.Left, c.Top)), map(new Vector2(c.Right, c.Bottom)));
            var px = PixelRect.FromEdges((int)MathF.Round(r.Left), (int)MathF.Round(r.Top), (int)MathF.Round(r.Right), (int)MathF.Round(r.Bottom))
                .Intersect(image.Bounds);
            crop = px.IsEmpty || px == image.Bounds ? null : px;
        }
        return state with { Objects = objects, Crop = crop, Image = image };
    }
}
