using System.Numerics;
using Microsoft.Graphics.Canvas;
using SnapTools.Core.Document;
using SnapTools.Core.Settings;
using SnapTools.Effects;
using Windows.System;
using Windows.UI;

namespace SnapTools.Editor.Tools;

/// <summary>Cuentagotas (UI-03): toma el color de la imagen base y vuelve a la herramienta anterior.</summary>
internal sealed class EyedropperTool(EditorCanvas canvas) : EditorTool(canvas, ToolKind.Eyedropper)
{
    private Vector2? _hover;

    public override bool ShowsSelection => false;

    public override void Deactivate() => _hover = null;

    public override void OnMoved(Vector2 p, Modifiers mods, bool pressed)
    {
        _hover = p;
        Canvas.Invalidate();
    }

    public override void OnPressed(Vector2 p, Modifiers mods)
    {
        if (Sample(p) is not { } color) return;
        Canvas.RaiseColorPicked(color);
        Canvas.RestorePreviousTool();
    }

    public override bool OnKeyDown(VirtualKey key, Modifiers mods)
    {
        if (key != VirtualKey.Escape) return false;
        Canvas.RestorePreviousTool();
        return true;
    }

    private ArgbColor? Sample(Vector2 p) => Document.SampleColor((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y));

    /// <summary>Muestra del color bajo el cursor.</summary>
    public override void DrawScreen(CanvasDrawingSession ds)
    {
        if (_hover is not { } p || Sample(p) is not { } color) return;
        var center = Canvas.View.ToScreen(p) + new Vector2(22, 22);
        ds.FillCircle(center, 13, Color.FromArgb(255, 255, 255, 255));
        ds.FillCircle(center, 11, AnnotationRenderer.ToColor(color));
        ds.DrawCircle(center, 13, Color.FromArgb(160, 0, 0, 0), 1);
    }
}
