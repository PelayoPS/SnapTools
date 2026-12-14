using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;
using SnapTools.Core.Document;
using SnapTools.Core.Settings;
using Windows.UI;

namespace SnapTools.Editor.Tools;

/// <summary>
/// Borrador de objetos (DRW-12): elimina los objetos que toca. Un arrastre que borra varios
/// objetos es un solo paso de deshacer.
/// </summary>
internal sealed class EraserTool(EditorCanvas canvas) : EditorTool(canvas, ToolKind.Eraser)
{
    private Annotation? _hover;

    public override bool ShowsSelection => false;

    public override void OnPressed(Vector2 p, Modifiers mods) => EraseAt(p);

    public override void OnMoved(Vector2 p, Modifiers mods, bool pressed)
    {
        if (pressed)
        {
            EraseAt(p);
            return;
        }
        var hover = State.HitTest(p, Canvas.Tolerance(6));
        if (!ReferenceEquals(hover, _hover))
        {
            _hover = hover;
            Canvas.Invalidate();
        }
    }

    public override void OnPointerEnded() => Document.History.EndMerge();

    public override void Deactivate() => _hover = null;

    private void EraseAt(Vector2 p)
    {
        var hit = State.HitTest(p, Canvas.Tolerance(6));
        if (hit is null) return;
        Canvas.Commit(State.Remove([hit.Id]), "Borrar", mergeKey: "erase");
        _hover = null;
    }

    public override void DrawScreen(CanvasDrawingSession ds)
    {
        if (_hover is null || State.Find(_hover.Id) is null) return;
        using var dashed = new CanvasStrokeStyle { DashStyle = CanvasDashStyle.Dash };
        Canvas.DrawScreenRect(ds, _hover.Bounds, Color.FromArgb(255, 0xE8, 0x11, 0x23), 1.5f, dashed);
    }
}
