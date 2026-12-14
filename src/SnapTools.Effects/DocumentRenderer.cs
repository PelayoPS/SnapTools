using System.Numerics;
using Microsoft.Graphics.Canvas;
using SnapTools.Core.Document;
using SnapTools.Core.Imaging;
using Windows.Foundation;
using Windows.UI;

namespace SnapTools.Effects;

/// <summary>
/// Pipeline de renderizado (§5.3 del plan): imagen base → objetos en orden Z → recorte.
/// La exportación pinta en un bitmap nuevo: la imagen original nunca se modifica (CEN-04).
/// </summary>
public static class DocumentRenderer
{
    /// <summary>Pinta la escena en coordenadas de imagen; quien llama fija la transformación y el recorte.</summary>
    public static void DrawScene(CanvasDrawingSession ds, CanvasBitmap baseImage, IEnumerable<Annotation> objects,
        CanvasImageInterpolation interpolation = CanvasImageInterpolation.Linear)
    {
        var size = baseImage.SizeInPixels;
        ds.DrawImage(baseImage, 0, 0, new Rect(0, 0, size.Width, size.Height), 1f, interpolation);
        foreach (var obj in objects) AnnotationRenderer.Draw(ds, obj);
    }

    /// <summary>Imagen final (lo que se copia o se guarda).</summary>
    public static PixelBuffer Render(EditorDocument document, ICanvasResourceCreator? device = null, CanvasBitmap? cachedBase = null)
    {
        device ??= RenderDevice.Shared;
        var output = document.OutputBounds;
        var ownedBase = cachedBase is null ? RenderDevice.ToCanvasBitmap(device, document.BaseImage) : null;
        try
        {
            using var target = new CanvasRenderTarget(device, output.Width, output.Height, 96);
            using (var ds = target.CreateDrawingSession())
            {
                ds.Clear(Color.FromArgb(0, 0, 0, 0));
                ds.Transform = Matrix3x2.CreateTranslation(-output.X, -output.Y);
                DrawScene(ds, cachedBase ?? ownedBase!, document.State.Objects);
            }
            return new PixelBuffer(output.Width, output.Height, target.GetPixelBytes()) { SourceDpi = document.Info.SourceDpi };
        }
        finally
        {
            ownedBase?.Dispose();
        }
    }
}
