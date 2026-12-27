using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.Graphics.Canvas.Geometry;
using SnapTools.Core.Document;
using SnapTools.Core.Geometry;
using SnapTools.Core.Imaging;
using Windows.Foundation;
using Windows.UI;

namespace SnapTools.Effects;

/// <summary>
/// Pipeline de renderizado, único para el lienzo y la exportación:
/// <list type="number">
/// <item>Imagen base.</item>
/// <item>Objetos en orden Z. Una censura actúa sobre todo lo pintado debajo: se compone en un
/// bitmap aparte y se sustituyen sus píxeles con <see cref="RedactionFilters"/> (CPU).</item>
/// <item>Recorte.</item>
/// <item>Presentación: esquinas → borde → sombra.</item>
/// </list>
/// La exportación pinta en un bitmap nuevo: la imagen original nunca se escribe.
/// </summary>
public static class DocumentRenderer
{
    /// <summary>
    /// Pinta la escena en coordenadas de imagen; quien llama fija la transformación y el recorte.
    /// Si hay censuras hace falta <paramref name="compositor"/>, que guarda la capa compuesta.
    /// </summary>
    public static void DrawScene(CanvasDrawingSession ds, CanvasBitmap baseImage, IReadOnlyList<Annotation> objects,
        CanvasImageInterpolation interpolation = CanvasImageInterpolation.Linear, RedactionCompositor? compositor = null)
    {
        int last = LastIndexOf<RedactionObject>(objects);
        var size = baseImage.SizeInPixels;
        var source = new Rect(0, 0, size.Width, size.Height);
        if (last < 0)
        {
            ds.DrawImage(baseImage, 0, 0, source, 1f, interpolation);
            DrawObjects(ds, objects, 0, objects.Count, source);
            return;
        }

        if (compositor is null) throw new ArgumentNullException(nameof(compositor), "Las censuras necesitan un compositor.");
        var layer = compositor.Compose(baseImage, objects, last + 1);
        ds.DrawImage(layer, 0, 0, source, 1f, interpolation);
        DrawObjects(ds, objects, last + 1, objects.Count, source);
    }

    /// <summary>
    /// Pinta los objetos [from, to). El foco se pinta una sola vez, en la posición del foco
    /// más alto: una capa oscura sobre la imagen con agujeros en todas las zonas de foco.
    /// </summary>
    internal static void DrawObjects(CanvasDrawingSession ds, IReadOnlyList<Annotation> objects, int from, int to, Rect imageBounds)
    {
        int lastSpot = LastIndexOf<SpotlightObject>(objects);
        for (int i = from; i < to; i++)
        {
            if (i == lastSpot) DrawSpotlights(ds, objects, imageBounds);
            else AnnotationRenderer.Draw(ds, objects[i]);
        }
    }

    private static void DrawSpotlights(CanvasDrawingSession ds, IReadOnlyList<Annotation> objects, Rect imageBounds)
    {
        float dim = 0;
        CanvasGeometry? holes = null;
        try
        {
            foreach (var spot in objects.OfType<SpotlightObject>())
            {
                dim = MathF.Max(dim, spot.Dim);
                var r = new Rect(spot.Rect.X, spot.Rect.Y, MathF.Max(0, spot.Rect.Width), MathF.Max(0, spot.Rect.Height));
                var g = spot.Shape == ShapeKind.Ellipse
                    ? CanvasGeometry.CreateEllipse(ds, spot.Rect.Center, spot.Rect.Width / 2, spot.Rect.Height / 2)
                    : CanvasGeometry.CreateRectangle(ds, r);
                if (holes is null)
                {
                    holes = g;
                }
                else
                {
                    var union = holes.CombineWith(g, Matrix3x2.Identity, CanvasGeometryCombine.Union);
                    holes.Dispose();
                    g.Dispose();
                    holes = union;
                }
            }
            if (holes is null) return;
            using var all = CanvasGeometry.CreateRectangle(ds, imageBounds);
            using var dark = all.CombineWith(holes, Matrix3x2.Identity, CanvasGeometryCombine.Exclude);
            ds.FillGeometry(dark, Color.FromArgb((byte)Math.Clamp(dim * 255, 0, 255), 0, 0, 0));
        }
        finally
        {
            holes?.Dispose();
        }
    }

    /// <summary>
    /// Presentación alrededor de <paramref name="content"/> (coordenadas de documento): sombra, borde
    /// y contenido recortado con esquinas redondeadas. <paramref name="drawContent"/> pinta el contenido.
    /// </summary>
    public static void DrawPresentation(CanvasDrawingSession ds, ICanvasResourceCreator device, PixelRect content,
        Presentation presentation, Action<CanvasDrawingSession> drawContent)
    {
        var contentRect = new Rect(content.X, content.Y, content.Width, content.Height);
        if (presentation.IsNone)
        {
            using (ds.CreateLayer(1f, contentRect)) drawContent(ds);
            return;
        }

        var shape = presentation.ShapeBounds(content);
        var shapeRect = new Rect(shape.X, shape.Y, shape.Width, shape.Height);
        float outer = presentation.OuterRadius;

        if (presentation.Shadow)
        {
            using var silhouette = new CanvasCommandList(device);
            using (var cl = silhouette.CreateDrawingSession())
            {
                cl.FillRoundedRectangle(shapeRect, outer, outer, AnnotationRenderer.ToColor(presentation.ShadowColor.WithAlpha(255)));
            }
            using var shadow = new ShadowEffect
            {
                Source = silhouette,
                BlurAmount = MathF.Max(0.01f, presentation.ShadowBlur / 2),
                ShadowColor = AnnotationRenderer.ToColor(presentation.ShadowColor),
                Optimization = EffectOptimization.Quality,
            };
            ds.DrawImage(shadow, presentation.ShadowOffset);
        }

        if (presentation.BorderWidth > 0)
        {
            ds.FillRoundedRectangle(shapeRect, outer, outer, AnnotationRenderer.ToColor(presentation.BorderColor.WithAlpha(255)));
        }

        float inner = MathF.Max(0, presentation.CornerRadius);
        if (inner > 0)
        {
            using var clip = CanvasGeometry.CreateRoundedRectangle(device, contentRect, inner, inner);
            using (ds.CreateLayer(1f, clip)) drawContent(ds);
        }
        else
        {
            using (ds.CreateLayer(1f, contentRect)) drawContent(ds);
        }
    }

    /// <summary>Imagen final (lo que se copia, se arrastra o se guarda).</summary>
    /// <param name="compositor">El que ya tenga hechas las censuras de este documento, en el mismo dispositivo; null = uno propio.</param>
    public static PixelBuffer Render(EditorDocument document, ICanvasResourceCreator? device = null, CanvasBitmap? cachedBase = null,
        RedactionCompositor? compositor = null)
    {
        device ??= RenderDevice.Shared;
        var content = document.OutputBounds;
        var presented = document.PresentedBounds;
        var objects = document.State.Objects;
        var ownedBase = cachedBase is null ? RenderDevice.ToCanvasBitmap(device, document.BaseImage) : null;
        var baseImage = cachedBase ?? ownedBase!;
        using var ownedCompositor = compositor is null ? new RedactionCompositor(device) : null;
        compositor ??= ownedCompositor;
        try
        {
            using var target = new CanvasRenderTarget(device, presented.Width, presented.Height, 96);
            using (var ds = target.CreateDrawingSession())
            {
                ds.Clear(Color.FromArgb(0, 0, 0, 0));
                ds.Transform = Matrix3x2.CreateTranslation(-presented.X, -presented.Y);
                DrawPresentation(ds, device, content, document.State.Presentation,
                    inner => DrawScene(inner, baseImage, objects, CanvasImageInterpolation.NearestNeighbor, compositor));
            }
            return new PixelBuffer(presented.Width, presented.Height, target.GetPixelBytes()) { SourceDpi = document.Info.SourceDpi };
        }
        finally
        {
            ownedBase?.Dispose();
        }
    }

    /// <summary>Posición del objeto más alto de un tipo, o -1.</summary>
    /// <param name="count">Mira solo los primeros; null = todos.</param>
    internal static int LastIndexOf<T>(IReadOnlyList<Annotation> objects, int? count = null) where T : Annotation
    {
        for (int i = (count ?? objects.Count) - 1; i >= 0; i--)
        {
            if (objects[i] is T) return i;
        }
        return -1;
    }
}

/// <summary>
/// Capa compuesta para las censuras: imagen base + objetos hasta la última censura, con los píxeles
/// de cada zona censurada sustituidos en la CPU. Se reutiliza mientras esos objetos no cambien
/// (se comparan por referencia: el documento es inmutable). Con varias censuras se guarda también la
/// capa hasta la penúltima: dibujar o mover la última no rehace las anteriores.
/// </summary>
public sealed class RedactionCompositor(ICanvasResourceCreator device) : IDisposable
{
    private readonly Layer _top = new(device), _below = new(device);

    /// <param name="count">Cuántos objetos entran: hasta la última censura, incluida.</param>
    public CanvasBitmap Compose(CanvasBitmap baseImage, IReadOnlyList<Annotation> objects, int count)
    {
        int below = DocumentRenderer.LastIndexOf<RedactionObject>(objects, count - 1) + 1;
        if (below == 0) _below.Dispose(); // no hace falta: libera su memoria
        return _top.Compose(baseImage, objects, count, below == 0 ? null : (_below, below));
    }

    public void Dispose()
    {
        _top.Dispose();
        _below.Dispose();
    }

    private sealed class Layer(ICanvasResourceCreator device) : IDisposable
    {
        private CanvasRenderTarget? _target;
        private CanvasBitmap? _base;
        private Annotation[] _key = [];
        private int _count;

        /// <param name="start">Capa de la que se parte y cuántos objetos lleva; null = la imagen base.</param>
        public CanvasRenderTarget Compose(CanvasBitmap baseImage, IReadOnlyList<Annotation> objects, int count, (Layer Layer, int Count)? start = null)
        {
            if (_target is not null && ReferenceEquals(_base, baseImage) && SameKey(objects, count)) return _target;

            _base = null; // si algo falla a medias, esta capa no vale: podría faltar una censura
            var size = baseImage.SizeInPixels;
            if (_target is null || _target.SizeInPixels != size)
            {
                _target?.Dispose();
                _target = new CanvasRenderTarget(device, size.Width, size.Height, 96);
            }

            int from = 0;
            if (start is { } below)
            {
                _target.CopyPixelsFromBitmap(below.Layer.Compose(baseImage, objects, below.Count));
                from = below.Count;
            }
            for (int i = from; i < count; i++)
            {
                if (objects[i] is not RedactionObject redaction) continue;
                DrawSegment(_target, baseImage, objects, from, i);
                ApplyRedaction(_target, redaction);
                from = i + 1;
            }

            _count = count;
            _key = [.. KeyOf(objects, count)];
            _base = baseImage;
            return _target;
        }

        private bool SameKey(IReadOnlyList<Annotation> objects, int count) =>
            _count == count && _key.SequenceEqual(KeyOf(objects, count), ReferenceEqualityComparer.Instance);

        /// <summary>Libera la imagen. La capa se puede volver a usar.</summary>
        public void Dispose()
        {
            _target?.Dispose();
            _target = null;
            _base = null;
            _key = [];
        }
    }

    private static void DrawSegment(CanvasRenderTarget target, CanvasBitmap baseImage, IReadOnlyList<Annotation> objects, int from, int to)
    {
        using var ds = target.CreateDrawingSession();
        if (from == 0)
        {
            ds.Clear(Color.FromArgb(0, 0, 0, 0));
            ds.Blend = CanvasBlend.Copy;
            ds.DrawImage(baseImage);
            ds.Blend = CanvasBlend.SourceOver;
        }
        var size = baseImage.SizeInPixels;
        DocumentRenderer.DrawObjects(ds, objects, from, to, new Rect(0, 0, size.Width, size.Height));
    }

    private static void ApplyRedaction(CanvasRenderTarget target, RedactionObject redaction)
    {
        var size = target.SizeInPixels;
        var area = redaction.PixelArea.Intersect(new PixelRect(0, 0, (int)size.Width, (int)size.Height));
        if (area.IsEmpty) return;
        var bytes = new byte[area.Width * area.Height * PixelBuffer.BytesPerPixel]; // la censura no lee lo que tapa
        RedactionFilters.Apply(bytes, area.Width, area.Height, area.Width * 4, redaction.Kind, redaction.Strength, redaction.Color);
        target.SetPixelBytes(bytes, area.X, area.Y, area.Width, area.Height);
    }

    /// <summary>
    /// De lo que depende la capa: los objetos hasta la última censura y también los focos de más arriba,
    /// porque la capa oscura se pinta una sola vez, en la posición del más alto y con los huecos de todos.
    /// </summary>
    private static IEnumerable<Annotation> KeyOf(IReadOnlyList<Annotation> objects, int count)
    {
        for (int i = 0; i < objects.Count; i++)
        {
            if (i < count || objects[i] is SpotlightObject) yield return objects[i];
        }
    }
}
