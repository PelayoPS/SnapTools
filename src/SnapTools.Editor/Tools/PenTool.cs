using System.Collections.Immutable;
using System.Numerics;
using SnapTools.Core.Document;
using SnapTools.Core.Settings;
using Windows.System;

namespace SnapTools.Editor.Tools;

/// <summary>
/// Lápiz y resaltador. Se descartan los puntos a menos de 1,5 píxeles de pantalla del
/// anterior; el suavizado lo hace el renderizador. Resaltador con Mayús: línea recta.
/// </summary>
internal sealed class PenTool(EditorCanvas canvas, ToolKind kind) : EditorTool(canvas, kind)
{
    private readonly List<Vector2> _points = [];
    private StrokeObject? _preview;

    private bool IsHighlighter => Kind == ToolKind.Highlighter;

    public override Annotation? Preview => _preview;

    public override void OnPressed(Vector2 p, Modifiers mods)
    {
        Canvas.ClearSelection();
        _points.Clear();
        _points.Add(p);
        UpdatePreview();
    }

    public override void OnMoved(Vector2 p, Modifiers mods, bool pressed)
    {
        if (!pressed || _points.Count == 0) return;
        if (IsHighlighter && mods.Shift)
        {
            var first = _points[0];
            _points.Clear();
            _points.Add(first);
            _points.Add(p);
        }
        else if (Vector2.Distance(p, _points[^1]) >= Canvas.View.ToDocumentLength(1.5f))
        {
            _points.Add(p);
        }
        else
        {
            return;
        }
        UpdatePreview();
    }

    public override void OnReleased(Vector2 p, Modifiers mods)
    {
        if (_points.Count == 0) return;
        if (_points.Count == 1 || p != _points[^1]) OnMoved(p, mods, true);
        var stroke = new StrokeObject(Document.NewId(), [.. _points], StyleFactory.Stroke(Style), IsHighlighter);
        Canvas.Commit(State.Add(stroke), IsHighlighter ? "Resaltador" : "Lápiz");
        _points.Clear();
        _preview = null;
    }

    public override bool OnKeyDown(VirtualKey key, Modifiers mods)
    {
        if (key != VirtualKey.Escape || _points.Count == 0) return false;
        Cancel();
        return true;
    }

    /// <summary>Si se pierde el ratón a medio trazo no se crea nada: tampoco puede quedarse a la vista.</summary>
    public override void OnPointerEnded() => Cancel();

    public override void Deactivate() => Cancel();

    private void Cancel()
    {
        _points.Clear();
        if (_preview is null) return;
        _preview = null;
        Canvas.Invalidate();
    }

    private void UpdatePreview()
    {
        _preview = new StrokeObject(-1, _points.ToImmutableArray(), StyleFactory.Stroke(Style), IsHighlighter);
        Canvas.Invalidate();
    }
}
