using System.Collections.Immutable;
using System.Numerics;
using Microsoft.Graphics.Canvas;
using SnapTools.Core.Document;
using SnapTools.Core.Imaging;

namespace SnapTools.Effects;

/// <summary>
/// Prepara un proyecto <c>.snapt</c> para compartirlo (§12.1 del plan, R-08). El proyecto normal lleva
/// la imagen original, sin censurar y sin recortar, para poder seguir editándola; este documento, no:
/// <list type="bullet">
/// <item>La imagen base pasa a ser lo ya compuesto hasta la última censura, limitado al recorte.</item>
/// <item>Lo que estaba debajo de una censura (imagen, textos, dibujos) deja de existir como objeto.</item>
/// <item>Lo dibujado encima sigue siendo editable, y el resultado exportado es el mismo.</item>
/// <item>El título de la ventana capturada también se quita: puede llevar un nombre o un asunto.</item>
/// </list>
/// </summary>
public static class RedactionFlattener
{
    public static EditorDocument Flatten(EditorDocument document, ICanvasResourceCreator? device = null)
    {
        var state = document.State;
        var area = document.OutputBounds;
        int flattened = DocumentRenderer.LastRedaction(state.Objects) + 1;

        var above = state.Objects.Skip(flattened).ToList();
        // El foco es una sola capa pintada en la posición del más alto (DRW-08). Si esa capa queda por
        // encima, los focos de abajo siguen haciendo falta: aportan sus huecos y no llevan contenido.
        if (above.Any(o => o is SpotlightObject)) above.InsertRange(0, state.Objects.Take(flattened).Where(o => o is SpotlightObject));

        var visible = new RectF(area.X, area.Y, area.Width, area.Height);
        var toNewOrigin = new Vector2(-area.X, -area.Y);
        var objects = above
            .Where(o => o is SpotlightObject || o.Bounds.IntersectsWith(visible)) // un foco fuera del recorte también oscurece
            .Select(o => o.Offset(toNewOrigin))
            .ToImmutableList();

        var image = Compose(document, flattened, device ?? RenderDevice.Shared);
        return new EditorDocument(image, document.Info with { WindowTitle = null },
            DocumentState.Empty with { Objects = objects, Presentation = state.Presentation });
    }

    private static PixelBuffer Compose(EditorDocument document, int count, ICanvasResourceCreator device)
    {
        var area = document.OutputBounds;
        if (count == 0) return document.BaseImage.Crop(area);
        using var baseImage = RenderDevice.ToCanvasBitmap(device, document.BaseImage);
        using var compositor = new RedactionCompositor(device);
        var layer = compositor.Compose(baseImage, document.State.Objects, count);
        return new PixelBuffer(area.Width, area.Height, layer.GetPixelBytes(area.X, area.Y, area.Width, area.Height))
        {
            SourceDpi = document.BaseImage.SourceDpi,
        };
    }
}
