using System.Numerics;
using Microsoft.Graphics.Canvas;
using SnapTools.Core.Document;
using SnapTools.Core.Geometry;
using SnapTools.Core.Settings;
using Windows.Foundation;
using Windows.System;
using Windows.UI;

namespace SnapTools.Editor.Tools;

/// <summary>
/// Recorte no destructivo. Mientras la herramienta está activa se ve la imagen
/// entera con la zona exterior oscurecida; Enter aplica el recorte (deshacible), Esc lo cancela.
/// Proporciones fijas (libre, 1:1, 4:3, 16:9) y tamaño exacto en píxeles.
/// </summary>
internal sealed class CropTool(EditorCanvas canvas) : EditorTool(canvas, ToolKind.Crop)
{
    private enum Mode { None, Resize, Move, Create }

    private RectF _rect;
    private Mode _mode;
    private Handle _handle;
    private Vector2 _start;
    private RectF _startRect;

    /// <summary>Ancho/alto; null = libre.</summary>
    public float? Aspect { get; private set; }

    public PixelRect PendingRect => CropGeometry.ToPixels(_rect, Document.BaseImage.Width, Document.BaseImage.Height);

    public event Action? RectChanged;

    public override bool ShowsSelection => false;

    public override bool ShowsFullImage => true;

    private RectF ImageRect => new(0, 0, Document.BaseImage.Width, Document.BaseImage.Height);

    public override void Activate()
    {
        base.Activate();
        var crop = Document.State.Crop ?? Document.ImageBounds;
        _rect = new RectF(crop.X, crop.Y, crop.Width, crop.Height);
        RectChanged?.Invoke();
    }

    public override void OnPressed(Vector2 p, Modifiers mods)
    {
        _start = p;
        _startRect = _rect;
        _handle = EditorCanvas.HandleAt(EditorCanvas.FrameHandles(_rect), p, Canvas.Tolerance(8));
        // Si el área aún es la imagen entera, moverla no tiene sentido: arrastrar dentro dibuja un área nueva.
        var coversImage = _rect == ImageRect;
        _mode = _handle != Handle.None ? Mode.Resize : _rect.Contains(p) && !coversImage ? Mode.Move : Mode.Create;
    }

    public override void OnMoved(Vector2 p, Modifiers mods, bool pressed)
    {
        if (!pressed)
        {
            var hover = EditorCanvas.HandleAt(EditorCanvas.FrameHandles(_rect), p, Canvas.Tolerance(8));
            Canvas.SetCursor(hover != Handle.None ? EditorCanvas.CursorForHandle(hover)
                : _rect.Contains(p) && _rect != ImageRect ? Microsoft.UI.Input.InputSystemCursorShape.SizeAll : Microsoft.UI.Input.InputSystemCursorShape.Cross);
            return;
        }
        var image = ImageRect;
        switch (_mode)
        {
            case Mode.Move:
                var moved = _startRect.Offset(p - _start);
                float x = Math.Clamp(moved.X, 0, image.Width - moved.Width);
                float y = Math.Clamp(moved.Y, 0, image.Height - moved.Height);
                _rect = moved with { X = x, Y = y };
                break;
            case Mode.Resize:
                var resized = SelectTool.ResizeFrame(_startRect, _handle, p - _start, keepAspect: false);
                var (sideX, sideY) = SidesOf(_handle);
                _rect = Aspect is { } ratio
                    ? CropGeometry.WithAspect(_startRect, resized, sideX, sideY, ratio, image)
                    : resized.Intersect(image);
                break;
            case Mode.Create:
                var created = RectF.FromPoints(_start, p);
                _rect = Aspect is { } a
                    ? CropGeometry.WithAspect(new RectF(_start.X, _start.Y, 0, 0), created, 1, 1, a, image)
                    : created.Intersect(image);
                break;
        }
        if (_rect.Width < 1 || _rect.Height < 1) _rect = _rect with { Width = MathF.Max(1, _rect.Width), Height = MathF.Max(1, _rect.Height) };
        Canvas.Invalidate();
        RectChanged?.Invoke();
    }

    public override bool OnKeyDown(VirtualKey key, Modifiers mods)
    {
        switch (key)
        {
            case VirtualKey.Enter:
                Apply();
                return true;
            case VirtualKey.Escape:
                Canvas.RestorePreviousTool();
                return true;
            default:
                return false;
        }
    }

    public void Apply()
    {
        var rect = PendingRect;
        PixelRect? crop = rect == Document.ImageBounds ? null : rect;
        if (crop != Document.State.Crop) Canvas.Commit(State.WithCrop(crop), "Recortar");
        Canvas.RestorePreviousTool();
    }

    public void Reset()
    {
        if (Document.State.Crop is not null) Canvas.Commit(State.WithCrop(null), "Quitar recorte");
        _rect = ImageRect;
        Canvas.Invalidate();
        RectChanged?.Invoke();
    }

    public void SetAspect(float? aspect)
    {
        Aspect = aspect;
        if (aspect is { } a)
        {
            // Mayor rectángulo con esa proporción dentro del actual, centrado.
            float w = _rect.Width, h = w / a;
            if (h > _rect.Height)
            {
                h = _rect.Height;
                w = h * a;
            }
            var c = _rect.Center;
            _rect = new RectF(c.X - w / 2, c.Y - h / 2, w, h);
        }
        Canvas.Invalidate();
        RectChanged?.Invoke();
    }

    /// <summary>Tamaño exacto en píxeles, anclado a la esquina superior izquierda.</summary>
    public void SetSize(int width, int height)
    {
        var image = ImageRect;
        width = Math.Clamp(width, 1, (int)image.Width);
        height = Math.Clamp(height, 1, (int)image.Height);
        float x = Math.Clamp(_rect.X, 0, image.Width - width);
        float y = Math.Clamp(_rect.Y, 0, image.Height - height);
        _rect = new RectF(x, y, width, height);
        Canvas.Invalidate();
        RectChanged?.Invoke();
    }

    /// <summary>Lados que mueve un tirador: -1 izquierda o arriba, 1 derecha o abajo, 0 ninguno.</summary>
    private static (int X, int Y) SidesOf(Handle h) => (
        h is Handle.TopLeft or Handle.Left or Handle.BottomLeft ? -1 : h is Handle.Top or Handle.Bottom ? 0 : 1,
        h is Handle.TopLeft or Handle.Top or Handle.TopRight ? -1 : h is Handle.Left or Handle.Right ? 0 : 1);

    public override void DrawDocument(CanvasDrawingSession ds)
    {
        var img = ImageRect;
        var dim = Color.FromArgb(140, 0, 0, 0);
        var r = _rect;
        ds.FillRectangle(new Rect(img.X, img.Y, img.Width, r.Top - img.Y), dim);
        ds.FillRectangle(new Rect(img.X, r.Bottom, img.Width, img.Bottom - r.Bottom), dim);
        ds.FillRectangle(new Rect(img.X, r.Top, r.Left - img.X, r.Height), dim);
        ds.FillRectangle(new Rect(r.Right, r.Top, img.Right - r.Right, r.Height), dim);
    }

    public override void DrawScreen(CanvasDrawingSession ds)
    {
        Canvas.DrawScreenRect(ds, _rect, Color.FromArgb(255, 255, 255, 255), 1, null);
        // Regla de tercios como guía de composición.
        var a = Canvas.View.ToScreen(_rect.TopLeft);
        var b = Canvas.View.ToScreen(_rect.BottomRight);
        var guide = Color.FromArgb(90, 255, 255, 255);
        for (int i = 1; i <= 2; i++)
        {
            float x = a.X + (b.X - a.X) * i / 3, y = a.Y + (b.Y - a.Y) * i / 3;
            ds.DrawLine(x, a.Y, x, b.Y, guide);
            ds.DrawLine(a.X, y, b.X, y, guide);
        }
        foreach (var (_, point) in EditorCanvas.FrameHandles(_rect)) EditorCanvas.DrawHandle(ds, Canvas.View.ToScreen(point));
    }
}
