using System.Collections.Immutable;
using System.Numerics;
using SnapTools.Core.Geometry;
using SnapTools.Core.Imaging;

namespace SnapTools.Core.Document;

/// <summary>
/// Estado editable del documento: objetos en orden Z (el último está encima) y recorte no
/// destructivo y presentación (borde, esquinas, sombra). Inmutable: cada operación
/// devuelve un estado nuevo.
/// </summary>
public sealed record DocumentState(ImmutableList<Annotation> Objects, PixelRect? Crop, Presentation Presentation)
{
    public static readonly DocumentState Empty = new(ImmutableList<Annotation>.Empty, null, Presentation.None);

    /// <summary>
    /// Imagen base de este estado; null = la original del documento. Cambia al rotar, voltear o
    /// redimensionar, así que también se deshace. Nunca se modifica: se sustituye.
    /// </summary>
    public PixelBuffer? Image { get; init; }

    /// <summary>True si algún objeto es una censura (exige el renderizado por capas).</summary>
    public bool HasRedactions => Objects.Any(o => o is RedactionObject);

    public Annotation? Find(int id) => Objects.Find(o => o.Id == id);

    public DocumentState Add(Annotation obj) => this with { Objects = Objects.Add(obj) };

    public DocumentState Replace(Annotation obj)
    {
        int i = Objects.FindIndex(o => o.Id == obj.Id);
        return i < 0 ? this : this with { Objects = Objects.SetItem(i, obj) };
    }

    public DocumentState ReplaceAll(IEnumerable<Annotation> updated)
    {
        var builder = Objects.ToBuilder();
        foreach (var obj in updated)
        {
            int i = builder.FindIndex(o => o.Id == obj.Id);
            if (i >= 0) builder[i] = obj;
        }
        return this with { Objects = builder.ToImmutable() };
    }

    public DocumentState Remove(IReadOnlyCollection<int> ids) =>
        ids.Count == 0 ? this : this with { Objects = Objects.RemoveAll(o => ids.Contains(o.Id)) };

    public DocumentState WithCrop(PixelRect? crop) => this with { Crop = crop };

    public DocumentState WithPresentation(Presentation presentation) => this with { Presentation = presentation.Normalize() };

    /// <summary>Objeto superior bajo el punto, o null. Un foco solo cuenta si no hay otro: rodea a los que destaca.</summary>
    public Annotation? HitTest(Vector2 p, float tolerance)
    {
        Annotation? spotlight = null;
        for (int i = Objects.Count - 1; i >= 0; i--)
        {
            if (!Objects[i].HitTest(p, tolerance)) continue;
            if (Objects[i] is not SpotlightObject) return Objects[i];
            spotlight ??= Objects[i];
        }
        return spotlight;
    }

    /// <summary>Objetos cuyo marco toca el rectángulo (selección por arrastre).</summary>
    public IEnumerable<Annotation> Intersecting(RectF area) => Objects.Where(o => o.Bounds.IntersectsWith(area));
}
