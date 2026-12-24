using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.UI.Input;
using SnapTools.Core.Document;
using SnapTools.Core.Settings;
using Windows.System;
using Windows.UI;

namespace SnapTools.Editor.Tools;

/// <summary>
/// Seleccionar, mover, redimensionar y eliminar objetos (UI-02, T2.9). Mover y redimensionar se
/// aplican en vivo al documento con una clave de fusión: todo el arrastre es un solo paso de deshacer.
/// Con el teclado (NFR-09): Tab elige el objeto, las flechas lo mueven y Ctrl+flechas cambian su tamaño.
/// </summary>
internal sealed class SelectTool(EditorCanvas canvas) : EditorTool(canvas, ToolKind.Select)
{
    private enum Mode { None, Move, Resize, Marquee }

    private Mode _mode;
    private Handle _handle;
    private Vector2 _start;
    private RectF _startFrame;
    private List<Annotation> _startObjects = [];
    private RectF? _marquee;
    private bool _marqueeAdd;

    public override InputSystemCursorShape Cursor => InputSystemCursorShape.Arrow;

    public override void OnPressed(Vector2 p, Modifiers mods)
    {
        _start = p;
        _handle = EditorCanvas.HandleAt(Canvas.SelectionHandles(), p, Canvas.Tolerance(6));
        if (_handle != Handle.None)
        {
            _mode = Mode.Resize;
            _startFrame = Canvas.SelectionFrame();
            _startObjects = Canvas.SelectedObjects();
            return;
        }

        var hit = State.HitTest(p, Canvas.Tolerance());
        if (hit is null)
        {
            if (!mods.Shift) Canvas.ClearSelection();
            _mode = Mode.Marquee;
            _marqueeAdd = mods.Shift;
            _marquee = null;
            return;
        }

        if (mods.Shift)
        {
            Canvas.ToggleSelection(hit.Id);
            _mode = Mode.None;
            return;
        }
        if (!Canvas.Selection.Contains(hit.Id)) Canvas.Select(hit.Id);
        _mode = Mode.Move;
        _startObjects = Canvas.SelectedObjects();
    }

    public override void OnMoved(Vector2 p, Modifiers mods, bool pressed)
    {
        if (!pressed)
        {
            UpdateHoverCursor(p);
            return;
        }
        switch (_mode)
        {
            case Mode.Move:
                var delta = p - _start;
                if (mods.Shift) delta = MathF.Abs(delta.X) >= MathF.Abs(delta.Y) ? delta with { Y = 0 } : delta with { X = 0 };
                Canvas.Commit(State.ReplaceAll(_startObjects.Select(o => o.Offset(delta))), "Mover", "move");
                break;
            case Mode.Resize:
                Canvas.Commit(State.ReplaceAll(Resize(p, mods.Shift)), "Redimensionar", "resize");
                break;
            case Mode.Marquee:
                _marquee = RectF.FromPoints(_start, p);
                Canvas.Invalidate();
                break;
        }
    }

    public override void OnReleased(Vector2 p, Modifiers mods)
    {
        if (_mode == Mode.Marquee && _marquee is { } area && !area.IsEmpty)
        {
            Canvas.SelectMany(State.Intersecting(area).Select(o => o.Id), _marqueeAdd);
        }
    }

    public override void OnPointerEnded()
    {
        if (_mode is Mode.Move or Mode.Resize) Document.History.EndMerge();
        _mode = Mode.None;
        _marquee = null;
        Canvas.Invalidate();
    }

    public override void OnDoubleClick(Vector2 p)
    {
        if (State.HitTest(p, Canvas.Tolerance()) is TextObject text) Canvas.EditText(text);
    }

    public override bool OnKeyDown(VirtualKey key, Modifiers mods)
    {
        if (key == VirtualKey.Tab) return SelectNext(backwards: mods.Shift);
        if (Canvas.Selection.Count == 0) return false;
        float step = mods.Shift ? 10 : 1;
        Vector2? delta = key switch
        {
            VirtualKey.Left => new(-step, 0),
            VirtualKey.Right => new(step, 0),
            VirtualKey.Up => new(0, -step),
            VirtualKey.Down => new(0, step),
            _ => null,
        };
        if (delta is { } d)
        {
            var objects = Canvas.SelectedObjects();
            if (mods.Ctrl) Canvas.Commit(State.ReplaceAll(Grow(objects, d)), "Redimensionar", "grow");
            else Canvas.Commit(State.ReplaceAll(objects.Select(o => o.Offset(d))), "Mover", "nudge");
            return true;
        }
        if (key == VirtualKey.Escape)
        {
            Canvas.ClearSelection();
            return true;
        }
        return false;
    }

    /// <summary>
    /// Pasa al objeto siguiente, del fondo hacia arriba. Tras el último devuelve false: el foco sigue
    /// su camino hacia los botones y no se queda atrapado en el lienzo.
    /// </summary>
    private bool SelectNext(bool backwards)
    {
        var objects = State.Objects;
        bool Selected(Annotation o) => Canvas.Selection.Contains(o.Id);
        int current = backwards ? objects.FindIndex(Selected) : objects.FindLastIndex(Selected);
        int next = current >= 0 ? current + (backwards ? -1 : 1) : backwards ? objects.Count - 1 : 0;
        if (next < 0 || next >= objects.Count)
        {
            Canvas.ClearSelection();
            return false;
        }
        Canvas.Select(objects[next].Id);
        Canvas.EnsureVisible(objects[next].Frame);
        return true;
    }

    /// <summary>Mueve la esquina inferior derecha de la selección (o el final de una línea).</summary>
    private static IEnumerable<Annotation> Grow(List<Annotation> objects, Vector2 delta)
    {
        if (objects is [LineObject line]) return [line with { End = line.End + delta }];
        var frame = objects.Select(o => o.Frame).Aggregate((a, b) => a.Union(b));
        var target = ResizeFrame(frame, Handle.BottomRight, Vector2.Max(delta, new Vector2(1 - frame.Width, 1 - frame.Height)), keepAspect: false);
        return objects.Select(o => o.Transform(frame, target));
    }

    private void UpdateHoverCursor(Vector2 p)
    {
        var handle = EditorCanvas.HandleAt(Canvas.SelectionHandles(), p, Canvas.Tolerance(6));
        if (handle != Handle.None)
        {
            Canvas.SetCursor(EditorCanvas.CursorForHandle(handle));
            return;
        }
        Canvas.SetCursor(State.HitTest(p, Canvas.Tolerance()) is null ? InputSystemCursorShape.Arrow : InputSystemCursorShape.SizeAll);
    }

    private IEnumerable<Annotation> Resize(Vector2 p, bool keepAspect)
    {
        // Línea: se mueve el extremo (Mayús: 45° respecto al otro extremo).
        if (_handle is Handle.Start or Handle.End && _startObjects is [LineObject line])
        {
            return _handle == Handle.Start
                ? [line with { Start = keepAspect ? GeometryMath.SnapAngle45(line.End, p) : p }]
                : [line with { End = keepAspect ? GeometryMath.SnapAngle45(line.Start, p) : p }];
        }
        var frame = ResizeFrame(_startFrame, _handle, p - _start, keepAspect);
        return _startObjects.Select(o => o.Transform(_startFrame, frame));
    }

    internal static RectF ResizeFrame(RectF f, Handle h, Vector2 d, bool keepAspect)
    {
        float l = f.Left, t = f.Top, r = f.Right, b = f.Bottom;
        if (h is Handle.TopLeft or Handle.Left or Handle.BottomLeft) l += d.X;
        if (h is Handle.TopRight or Handle.Right or Handle.BottomRight) r += d.X;
        if (h is Handle.TopLeft or Handle.Top or Handle.TopRight) t += d.Y;
        if (h is Handle.BottomLeft or Handle.Bottom or Handle.BottomRight) b += d.Y;

        bool corner = h is Handle.TopLeft or Handle.TopRight or Handle.BottomLeft or Handle.BottomRight;
        if (keepAspect && corner && f.Width > 0 && f.Height > 0)
        {
            float scale = MathF.Max(MathF.Abs(r - l) / f.Width, MathF.Abs(b - t) / f.Height);
            float w = f.Width * scale, hgt = f.Height * scale;
            if (h is Handle.TopLeft or Handle.BottomLeft) l = r - w; else r = l + w;
            if (h is Handle.TopLeft or Handle.TopRight) t = b - hgt; else b = t + hgt;
        }
        var result = RectF.FromEdges(MathF.Min(l, r), MathF.Min(t, b), MathF.Max(l, r), MathF.Max(t, b));
        return result with { Width = MathF.Max(result.Width, 1), Height = MathF.Max(result.Height, 1) };
    }

    public override void DrawScreen(CanvasDrawingSession ds)
    {
        if (_marquee is not { } area) return;
        var a = Canvas.View.ToScreen(area.TopLeft);
        var b = Canvas.View.ToScreen(area.BottomRight);
        var rect = new Windows.Foundation.Rect(a.X, a.Y, b.X - a.X, b.Y - a.Y);
        ds.FillRectangle(rect, Color.FromArgb(40, 0x00, 0x78, 0xD4));
        using var dashed = new CanvasStrokeStyle { DashStyle = CanvasDashStyle.Dash };
        ds.DrawRectangle(rect, EditorCanvas.Accent, 1, dashed);
    }
}
