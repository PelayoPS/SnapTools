using System.Numerics;
using SnapTools.Core.Document;
using SnapTools.Core.Settings;
using Windows.System;

namespace SnapTools.Editor.Tools;

/// <summary>
/// Flecha, línea, rectángulo, elipse, censura y foco: se dibujan arrastrando de esquina a esquina.
/// </summary>
internal sealed class ShapeTool(EditorCanvas canvas, ToolKind kind) : EditorTool(canvas, kind)
{
    private Vector2 _start;
    private bool _down;
    private Annotation? _preview;

    public override Annotation? Preview => _preview;

    public override void OnPressed(Vector2 p, Modifiers mods)
    {
        Canvas.ClearSelection();
        _start = p;
        _down = true;
        _preview = null;
    }

    public override void OnMoved(Vector2 p, Modifiers mods, bool pressed)
    {
        if (!_down) return;
        var end = Constrain(_start, p, mods.Shift);
        // Un clic sin arrastrar (menos de 3 DIPs) no crea nada.
        _preview = Vector2.Distance(Canvas.View.ToScreen(_start), Canvas.View.ToScreen(end)) < 3 ? null : Build(_start, end);
        Canvas.Invalidate();
    }

    public override void OnReleased(Vector2 p, Modifiers mods)
    {
        OnMoved(p, mods, true);
        if (_preview is { } obj)
        {
            var created = obj with { Id = Document.NewId() };
            Canvas.Commit(State.Add(created), Label);
            Canvas.Select(created.Id); // queda seleccionado: cambiar el color o el grosor le afecta
        }
        _preview = null;
        _down = false;
    }

    /// <summary>Si se pierde el ratón a medio dibujar no se crea nada: tampoco puede quedarse a la vista.</summary>
    public override void OnPointerEnded() => Cancel();

    public override void Deactivate() => Cancel();

    public override bool OnKeyDown(VirtualKey key, Modifiers mods)
    {
        if (key != VirtualKey.Escape || _preview is null) return false;
        Cancel();
        return true;
    }

    private void Cancel()
    {
        _down = false;
        if (_preview is null) return;
        _preview = null;
        Canvas.Invalidate();
    }

    private string Label => Kind switch
    {
        ToolKind.Arrow => "Flecha",
        ToolKind.Line => "Línea",
        ToolKind.Rectangle => "Rectángulo",
        ToolKind.Redact => "Censura",
        ToolKind.Spotlight => "Foco",
        _ => "Elipse",
    };

    /// <summary>Mayús: 45° para líneas, cuadrado/círculo para formas.</summary>
    private Vector2 Constrain(Vector2 start, Vector2 end, bool shift)
    {
        if (!shift) return end;
        if (Kind is ToolKind.Arrow or ToolKind.Line) return GeometryMath.SnapAngle45(start, end);
        var d = end - start;
        float s = MathF.Max(MathF.Abs(d.X), MathF.Abs(d.Y));
        return start + new Vector2(MathF.CopySign(s, d.X == 0 ? 1 : d.X), MathF.CopySign(s, d.Y == 0 ? 1 : d.Y));
    }

    private Annotation Build(Vector2 a, Vector2 b)
    {
        var stroke = StyleFactory.Stroke(Style);
        var fill = ArgbColor.Parse(Style.FillColor, stroke.Color);
        switch (Kind)
        {
            case ToolKind.Arrow:
                var (startHead, endHead) = StyleFactory.Heads(Style);
                return new LineObject(-1, a, b, stroke, startHead, endHead);
            case ToolKind.Line:
                return new LineObject(-1, a, b, stroke);
            case ToolKind.Ellipse:
                return new ShapeObject(-1, ShapeKind.Ellipse, RectF.FromPoints(a, b), stroke, Style.Fill, fill);
            case ToolKind.Redact:
                return StyleFactory.Redaction(-1, RectF.FromPoints(a, b), Style);
            case ToolKind.Spotlight:
                return StyleFactory.Spotlight(-1, RectF.FromPoints(a, b), Style);
            default:
                return new ShapeObject(-1, ShapeKind.Rectangle, RectF.FromPoints(a, b), stroke, Style.Fill, fill);
        }
    }
}
