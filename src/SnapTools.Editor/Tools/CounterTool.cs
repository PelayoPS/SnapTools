using System.Numerics;
using SnapTools.Core.Document;
using SnapTools.Core.Settings;
using Windows.System;

namespace SnapTools.Editor.Tools;

/// <summary>
/// Contador numerado: cada clic coloca el siguiente número. Se ve una vista previa
/// bajo el cursor. Para cambiar un número basta con seleccionarlo y usar el campo «Número».
/// </summary>
internal sealed class CounterTool(EditorCanvas canvas) : EditorTool(canvas, ToolKind.Counter)
{
    private CounterObject? _preview;
    private bool _down;

    public override Annotation? Preview => _preview;

    public override void OnPressed(Vector2 p, Modifiers mods)
    {
        _down = true;
        Canvas.ClearSelection();
    }

    public override void OnMoved(Vector2 p, Modifiers mods, bool pressed)
    {
        _preview = StyleFactory.Counter(-1, p, CounterObject.NextNumber(State.Objects), Style);
        Canvas.Invalidate();
    }

    public override void OnReleased(Vector2 p, Modifiers mods)
    {
        if (!_down) return; // cancelado con Esc
        _down = false;
        var created = StyleFactory.Counter(Document.NewId(), p, CounterObject.NextNumber(State.Objects), Style);
        Canvas.Commit(State.Add(created));
        _preview = null;
        Canvas.Invalidate();
    }

    public override void OnPointerExited() => Deactivate();

    public override void Deactivate()
    {
        _preview = null;
        Canvas.Invalidate();
    }

    public override bool OnKeyDown(VirtualKey key, Modifiers mods)
    {
        if (key != VirtualKey.Escape || (_preview is null && !_down)) return false;
        _down = false;
        _preview = null;
        Canvas.Invalidate();
        return true;
    }
}
