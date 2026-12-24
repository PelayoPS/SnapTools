using System.Numerics;
using SnapTools.Capture;
using SnapTools.Core.Document;
using SnapTools.Core.Geometry;
using SnapTools.Interop;

namespace SnapTools.Overlay;

/// <summary>
/// Ventana del overlay para un monitor (ADR-001). Pinta con GDI (ADR-002) sobre un back buffer:
/// imagen oscurecida → zona seleccionada sin oscurecer → borde y tiradores → etiqueta → lupa → pistas.
/// Solo repinta el rectángulo invalidado (rcPaint).
/// </summary>
internal sealed unsafe class OverlayMonitorWindow : NativeWindow
{
    private const string ClassName = "SnapTools.Overlay";
    private const uint CS_DBLCLKS = 0x0008;
    private const uint DT_END_ELLIPSIS = 0x8000;

    private readonly SelectionOverlay _owner;
    private readonly MonitorCapture _capture;
    private readonly Action _onFirstPaint;
    private readonly DibBitmap _dimmed;
    private readonly DibBitmap _back;
    private readonly nint _srcDc, _dimDc, _backDc;
    private readonly nint _oldSrc, _oldDim, _oldBack;
    private readonly nint _font, _iconFont, _accentBrush, _labelBrush, _textBrush, _gridPen, _hoverBrush;
    private readonly Palette _colors = GdiKit.Colors;
    private bool _painted;

    public OverlayMonitorWindow(SelectionOverlay owner, MonitorCapture capture, Action onFirstPaint)
    {
        _owner = owner;
        _capture = capture;
        _onFirstPaint = onFirstPaint;
        Scale = capture.Monitor.Scale;

        _dimmed = CreateDimmed(capture.Bitmap);
        _back = DibBitmap.Create(capture.Bitmap.Width, capture.Bitmap.Height);
        _srcDc = Gdi32.CreateCompatibleDC(0);
        _dimDc = Gdi32.CreateCompatibleDC(0);
        _backDc = Gdi32.CreateCompatibleDC(0);
        _oldSrc = Gdi32.SelectObject(_srcDc, capture.Bitmap.HBitmap);
        _oldDim = Gdi32.SelectObject(_dimDc, _dimmed.HBitmap);
        _oldBack = Gdi32.SelectObject(_backDc, _back.HBitmap);

        _font = GdiKit.Font(Scale, 13, bold: true);
        _iconFont = GdiKit.Font(Scale, 16, face: "Segoe MDL2 Assets");
        _hoverBrush = Gdi32.CreateSolidBrush(_colors.Hover);
        _accentBrush = Gdi32.CreateSolidBrush(_colors.Accent);
        _labelBrush = Gdi32.CreateSolidBrush(_colors.Label);
        _textBrush = Gdi32.CreateSolidBrush(_colors.Text);
        _gridPen = Gdi32.CreatePen(GDI.PS_SOLID, 1, Palette.Dark.Border); // va sobre la imagen: gris en cualquier tema
        Gdi32.SelectObject(_backDc, _font);
        Gdi32.SetBkMode(_backDc, GDI.TRANSPARENT);
        Gdi32.SetTextColor(_backDc, _colors.Text);

        var b = capture.Monitor.Bounds;
        CreateHandle(ClassName, WS_EX.TOPMOST | WS_EX.TOOLWINDOW, WS.POPUP, b.X, b.Y, b.Width, b.Height,
            cursorId: 0, classStyle: CS_DBLCLKS);
        SetAccessibleName(owner.AccessibleName());
        // Las ventanas propias nunca aparecen en las capturas (OVL-08).
        User32.SetWindowDisplayAffinity(Handle, WDA.EXCLUDEFROMCAPTURE);
    }

    public PixelRect Bounds => _capture.Monitor.Bounds;

    public double Scale { get; }

    public void ShowAndPaint(bool activate)
    {
        User32.ShowWindow(Handle, activate ? SW.SHOW : SW.SHOWNA);
        if (activate)
        {
            User32.SetForegroundWindow(Handle);
            User32.SetFocus(Handle);
        }
        User32.UpdateWindow(Handle);
    }

    /// <summary>Oscurece al 50 % con un desplazamiento de bits (2-4 ms por monitor 4K).</summary>
    private static DibBitmap CreateDimmed(DibBitmap source)
    {
        var dim = DibBitmap.Create(source.Width, source.Height);
        Span<uint> src = source.Pixels, dst = dim.Pixels;
        int i = 0;
        if (Vector.IsHardwareAccelerated)
        {
            var mask = new Vector<uint>(0x007F7F7Fu);
            var alpha = new Vector<uint>(0xFF000000u);
            for (; i <= src.Length - Vector<uint>.Count; i += Vector<uint>.Count)
            {
                ((Vector.ShiftRightLogical(new Vector<uint>(src[i..]), 1) & mask) | alpha).CopyTo(dst[i..]);
            }
        }
        for (; i < src.Length; i++) dst[i] = ((src[i] >> 1) & 0x007F7F7F) | 0xFF000000;
        return dim;
    }

    protected override nint WndProc(uint msg, nint wParam, nint lParam, ref bool handled)
    {
        handled = true;
        switch (msg)
        {
            case WM.ERASEBKGND:
                return 1;
            case WM.PAINT:
                Paint();
                return 0;
            case WM.PRINTCLIENT:
                Gdi32.BitBlt(wParam, 0, 0, _back.Width, _back.Height, _backDc, 0, 0, GDI.SRCCOPY);
                return 0;
            case WM.MOUSEMOVE:
                _owner.OnMouseMove();
                return 0;
            case WM.LBUTTONDOWN:
                _owner.OnMouseDown(this);
                return 0;
            case WM.LBUTTONUP:
                _owner.OnMouseUp();
                return 0;
            case WM.LBUTTONDBLCLK:
                _owner.OnDoubleClick();
                return 0;
            case WM.RBUTTONUP:
                _owner.OnRightUp();
                return 0;
            case WM.KEYDOWN:
            case WM.SYSKEYDOWN:
                _owner.OnKeyDown((int)wParam);
                return 0;
            case WM.CAPTURECHANGED:
                _owner.OnCaptureLost();
                return 0;
            case WM.SETCURSOR when LoWord(lParam) == HT.CLIENT:
                User32.SetCursor(User32.LoadCursorW(0, _owner.CursorFor(_owner.Cursor)));
                return 1;
        }
        handled = false;
        return 0;
    }

    private void Paint()
    {
        PAINTSTRUCT ps;
        var hdc = User32.BeginPaint(Handle, &ps);
        var r = ps.rcPaint;

        // 1. Fondo oscurecido.
        Gdi32.BitBlt(_backDc, r.Left, r.Top, r.Width, r.Height, _dimDc, r.Left, r.Top, GDI.SRCCOPY);

        // 2. Zona activa sin oscurecer + borde.
        var active = _owner.HasSelection ? _owner.Selection : _owner.HoverRect;
        if (!active.IsEmpty)
        {
            var local = ToLocal(active);
            var clipped = local.Intersect(new PixelRect(0, 0, _back.Width, _back.Height));
            if (!clipped.IsEmpty)
            {
                Gdi32.BitBlt(_backDc, clipped.X, clipped.Y, clipped.Width, clipped.Height, _srcDc, clipped.X, clipped.Y, GDI.SRCCOPY);
            }
            DrawBorder(local, _owner.BorderThickness(Scale));
            if (_owner.HasSelection && !_owner.IsCreating) DrawHandles(local);
        }

        // 3. Etiqueta W × H (OVL-01).
        if (_owner.HasSelection) DrawLabel(ToLocal(_owner.LabelRect()), $"{_owner.Selection.Width} × {_owner.Selection.Height}");

        // 3b. Barra de acciones rápidas (OVL-07), con el nombre del botón que hay bajo el cursor.
        DrawIconBar(_owner.QuickBar(), i => SelectionOverlay.QuickButtons[i].Glyph);
        if (_owner.QuickHover is >= 0 and var quick) DrawLabel(ToLocal(_owner.QuickTipRect()), SelectionOverlay.QuickButtons[quick].Tip(), centered: true);

        // 4. Lupa (OVL-02/03), solo en el monitor del cursor.
        if (Bounds.Contains(_owner.Cursor)) DrawMagnifier();

        // 5. Barra de modos (OVL-09) y pistas de teclado.
        DrawIconBar(_owner.ModeBar(), i => _owner.ModeButtons[i].Glyph, active: (int)_owner.Mode);
        var hint = _owner.HintRect();
        if (!hint.IsEmpty && !hint.Contains(_owner.Cursor)) DrawLabel(ToLocal(hint), _owner.HintText(), centered: true);

        Gdi32.BitBlt(hdc, r.Left, r.Top, r.Width, r.Height, _backDc, r.Left, r.Top, GDI.SRCCOPY);
        User32.EndPaint(Handle, &ps);

        if (!_painted)
        {
            _painted = true;
            _onFirstPaint();
        }
    }

    private PixelRect ToLocal(PixelRect virtualRect) => virtualRect.Offset(-Bounds.X, -Bounds.Y);

    /// <summary>Borde por fuera de la zona activa: no tapa nada de lo que se va a capturar.</summary>
    private void DrawBorder(PixelRect r, int thickness)
    {
        for (int i = 0; i < thickness; i++)
        {
            var rc = RECT.From(r.Inflate(i + 1));
            User32.FrameRect(_backDc, &rc, _accentBrush);
        }
    }

    private void DrawHandles(PixelRect r)
    {
        int size = SelectionOverlay.HandleSize(Scale), half = size / 2;
        var (cx, cy) = r.Center;
        ReadOnlySpan<(int X, int Y)> points =
        [
            (r.Left, r.Top), (cx, r.Top), (r.Right - 1, r.Top), (r.Right - 1, cy),
            (r.Right - 1, r.Bottom - 1), (cx, r.Bottom - 1), (r.Left, r.Bottom - 1), (r.Left, cy),
        ];
        foreach (var (x, y) in points)
        {
            var rc = new RECT(x - half, y - half, x - half + size, y - half + size);
            User32.FillRect(_backDc, &rc, _textBrush);
            User32.FrameRect(_backDc, &rc, _accentBrush);
        }
    }

    private void DrawLabel(PixelRect r, string text, bool centered = false)
    {
        if (r.IsEmpty) return;
        var rc = RECT.From(r);
        User32.FillRect(_backDc, &rc, _labelBrush);
        DrawText(r, text, centered);
    }

    private int TextMargin => (int)(8 * Scale);

    /// <summary>Ancho de una etiqueta en la que ese texto cabe entero.</summary>
    public int LabelWidth(string text) => GdiKit.MeasureWidth(_backDc, text, _font) + 2 * TextMargin;

    /// <summary>Una línea de texto con margen a los lados. Arriba y abajo no: cortaría las letras.</summary>
    private void DrawText(PixelRect r, string text, bool centered = false)
    {
        int margin = TextMargin;
        var rc = new RECT(r.Left + margin, r.Top, r.Right - margin, r.Bottom);
        uint flags = GDI.DT_SINGLELINE | GDI.DT_VCENTER | GDI.DT_NOPREFIX | DT_END_ELLIPSIS | (centered ? GDI.DT_CENTER : GDI.DT_LEFT);
        User32.DrawTextW(_backDc, text, text.Length, &rc, flags);
    }

    /// <param name="glyphOf">Icono (Segoe MDL2) de cada botón.</param>
    /// <param name="active">Botón marcado como elegido, o -1.</param>
    private void DrawIconBar(IconBar bar, Func<int, string> glyphOf, int active = -1)
    {
        if (!bar.Bounds.IntersectsWith(Bounds)) return; // no se ve o está en otro monitor
        var rc = RECT.From(ToLocal(bar.Bounds));
        User32.FillRect(_backDc, &rc, _labelBrush);
        User32.FrameRect(_backDc, &rc, _accentBrush);
        int hover = bar.IndexAt(_owner.Cursor);
        var oldFont = Gdi32.SelectObject(_backDc, _iconFont);
        for (int i = 0; i < bar.Count; i++)
        {
            var b = RECT.From(ToLocal(bar.ButtonRect(i)));
            if (i == active) User32.FillRect(_backDc, &b, _accentBrush);
            else if (i == hover) User32.FillRect(_backDc, &b, _hoverBrush);
            Gdi32.SetTextColor(_backDc, i == active ? _colors.AccentText : i == hover ? _colors.HoverText : _colors.Text);
            var glyph = glyphOf(i);
            User32.DrawTextW(_backDc, glyph, glyph.Length, &b, GDI.DT_CENTER | GDI.DT_VCENTER | GDI.DT_SINGLELINE | GDI.DT_NOPREFIX);
        }
        Gdi32.SelectObject(_backDc, oldFont);
        Gdi32.SetTextColor(_backDc, _colors.Text);
    }

    private void DrawMagnifier()
    {
        var rect = _owner.MagnifierRect();
        if (rect.IsEmpty) return;
        var box = ToLocal(rect);
        int cells = SelectionOverlay.MagnifierCells, cell = _owner.MagnifierCellSize(), size = cells * cell;
        var zoom = new PixelRect(box.X, box.Y, size, size);

        // Fondo negro por si el área de origen sale del monitor.
        var zr = RECT.From(zoom);
        User32.FillRect(_backDc, &zr, (nint)Gdi32.GetStockObject(4 /* BLACK_BRUSH */));

        var cursor = _owner.Cursor.Offset(-Bounds.X, -Bounds.Y);
        var src = new PixelRect(cursor.X - cells / 2, cursor.Y - cells / 2, cells, cells);
        var valid = src.Intersect(new PixelRect(0, 0, _back.Width, _back.Height));
        if (!valid.IsEmpty)
        {
            Gdi32.SetStretchBltMode(_backDc, GDI.COLORONCOLOR);
            Gdi32.StretchBlt(_backDc,
                zoom.X + (valid.X - src.X) * cell, zoom.Y + (valid.Y - src.Y) * cell, valid.Width * cell, valid.Height * cell,
                _srcDc, valid.X, valid.Y, valid.Width, valid.Height, GDI.SRCCOPY);
        }

        // Cuadrícula de píxeles.
        var oldPen = Gdi32.SelectObject(_backDc, _gridPen);
        for (int i = 1; i < cells; i++)
        {
            Gdi32.MoveToEx(_backDc, zoom.X + i * cell, zoom.Y, null);
            Gdi32.LineTo(_backDc, zoom.X + i * cell, zoom.Bottom);
            Gdi32.MoveToEx(_backDc, zoom.X, zoom.Y + i * cell, null);
            Gdi32.LineTo(_backDc, zoom.Right, zoom.Y + i * cell);
        }
        Gdi32.SelectObject(_backDc, oldPen);

        // Píxel central (en blanco y negro, para que se vea sobre cualquier imagen) y marco, por dentro: fuera de
        // MagnifierRect dejaría un rastro al mover el ratón.
        var center = new PixelRect(zoom.X + cells / 2 * cell, zoom.Y + cells / 2 * cell, cell + 1, cell + 1);
        RECT inner = RECT.From(center), outer = RECT.From(center.Inflate(1));
        User32.FrameRect(_backDc, &outer, Gdi32.GetStockObject(4 /* BLACK_BRUSH */));
        User32.FrameRect(_backDc, &inner, Gdi32.GetStockObject(0 /* WHITE_BRUSH */));
        GdiKit.Frame(_backDc, zr, _colors.Accent, Math.Max(1, (int)Math.Round(Scale)));

        // Debajo: coordenadas virtuales, color del píxel (con la tecla que lo copia) y sus componentes.
        var color = ArgbColor.FromBgra(_owner.Snapshot.PixelAt(_owner.Cursor)).WithAlpha(255);
        var info = RECT.From(new PixelRect(box.X, zoom.Bottom, size, box.Height - size));
        User32.FillRect(_backDc, &info, _labelBrush);
        int height = info.Height / 3, margin = (int)(8 * Scale), icon = (int)(15 * Scale);
        PixelRect Line(int i) => new(box.X, zoom.Bottom + i * height, size, height);

        DrawText(Line(0), $"{_owner.Cursor.X}, {_owner.Cursor.Y}");
        var hex = Line(1);
        int top = hex.Y + (height - icon) / 2;
        var swatch = new RECT(hex.Left + margin, top, hex.Left + margin + icon, top + icon);
        var brush = Gdi32.CreateSolidBrush(ColorRef.FromRgb(color.R, color.G, color.B));
        User32.FillRect(_backDc, &swatch, brush);
        User32.FrameRect(_backDc, &swatch, _textBrush);
        Gdi32.DeleteObject(brush);
        DrawText(hex with { X = hex.X + icon + margin / 2, Width = hex.Width - icon - margin / 2 }, color.ToString());
        var key = new RECT(hex.Right - margin - icon, top, hex.Right - margin, top + icon);
        User32.FrameRect(_backDc, &key, _textBrush);
        User32.DrawTextW(_backDc, "C", 1, &key, GDI.DT_SINGLELINE | GDI.DT_VCENTER | GDI.DT_CENTER);
        DrawText(Line(2), $"{color.R}, {color.G}, {color.B}");
    }

    protected override void OnDestroyed()
    {
        Gdi32.SelectObject(_srcDc, _oldSrc);
        Gdi32.SelectObject(_dimDc, _oldDim);
        Gdi32.SelectObject(_backDc, _oldBack);
        Gdi32.DeleteDC(_srcDc);
        Gdi32.DeleteDC(_dimDc);
        Gdi32.DeleteDC(_backDc);
        foreach (var obj in new[] { _font, _iconFont, _accentBrush, _labelBrush, _textBrush, _gridPen, _hoverBrush }) Gdi32.DeleteObject(obj);
        _dimmed.Dispose();
        _back.Dispose();
    }
}
