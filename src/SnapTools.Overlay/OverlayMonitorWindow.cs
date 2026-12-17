using SnapTools.Capture;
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
    private const int HTCLIENT = 1;
    private const uint DT_END_ELLIPSIS = 0x8000;

    private static readonly uint Accent = ColorRef.FromRgb(0x00, 0x78, 0xD4);
    private static readonly uint LabelBg = ColorRef.FromRgb(0x20, 0x20, 0x20);
    private static readonly uint White = ColorRef.FromRgb(0xFF, 0xFF, 0xFF);
    private static readonly uint Grid = ColorRef.FromRgb(0x50, 0x50, 0x50);

    private readonly SelectionOverlay _owner;
    private readonly MonitorCapture _capture;
    private readonly Action _onFirstPaint;
    private readonly DibBitmap _dimmed;
    private readonly DibBitmap _back;
    private readonly nint _srcDc, _dimDc, _backDc;
    private readonly nint _oldSrc, _oldDim, _oldBack;
    private readonly nint _font, _iconFont, _accentBrush, _labelBrush, _whiteBrush, _gridPen, _hoverBrush;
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

        _font = Gdi32.CreateFontW(-(int)Math.Round(13 * Scale), 0, 0, 0, GDI.FW_SEMIBOLD, 0, 0, 0, 1, 0, 0,
            GDI.CLEARTYPE_QUALITY, 0, "Segoe UI");
        _iconFont = Gdi32.CreateFontW(-(int)Math.Round(16 * Scale), 0, 0, 0, GDI.FW_NORMAL, 0, 0, 0, 1, 0, 0,
            GDI.CLEARTYPE_QUALITY, 0, "Segoe MDL2 Assets");
        _hoverBrush = Gdi32.CreateSolidBrush(ColorRef.FromRgb(0x3D, 0x3D, 0x3D));
        _accentBrush = Gdi32.CreateSolidBrush(Accent);
        _labelBrush = Gdi32.CreateSolidBrush(LabelBg);
        _whiteBrush = Gdi32.CreateSolidBrush(White);
        _gridPen = Gdi32.CreatePen(GDI.PS_SOLID, 1, Grid);
        Gdi32.SelectObject(_backDc, _font);
        Gdi32.SetBkMode(_backDc, GDI.TRANSPARENT);
        Gdi32.SetTextColor(_backDc, White);

        var b = capture.Monitor.Bounds;
        CreateHandle(ClassName, WS_EX.TOPMOST | WS_EX.TOOLWINDOW, WS.POPUP, b.X, b.Y, b.Width, b.Height,
            cursorId: 0, classStyle: CS_DBLCLKS);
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
        var src = source.Pixels;
        var dst = dim.Pixels;
        for (int i = 0; i < src.Length; i++) dst[i] = ((src[i] >> 1) & 0x007F7F7F) | 0xFF000000;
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
            case WM.SETCURSOR when LoWord(lParam) == HTCLIENT:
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
            int thickness = _owner.HasSelection ? Math.Max(1, (int)Math.Round(Scale)) : Math.Max(2, (int)Math.Round(2 * Scale));
            DrawFrame(local, thickness, _accentBrush);
            if (_owner.HasSelection && !_owner.IsCreating) DrawHandles(local);
        }

        // 3. Etiqueta W × H (OVL-01).
        if (_owner.HasSelection) DrawLabel(ToLocal(_owner.LabelRect()), $"{_owner.Selection.Width} × {_owner.Selection.Height}");

        // 3b. Barra de acciones rápidas (OVL-07).
        var bar = _owner.QuickBarRect();
        if (!bar.IsEmpty && bar.IntersectsWith(Bounds)) DrawQuickBar(bar);

        // 4. Lupa (OVL-02/03), solo en el monitor del cursor.
        if (Bounds.Contains(_owner.Cursor)) DrawMagnifier();

        // 5. Pistas de teclado.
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

    private void DrawFrame(PixelRect r, int thickness, nint brush)
    {
        for (int i = 0; i < thickness; i++)
        {
            var rc = RECT.From(r.Inflate(i + 1));
            User32.FrameRect(_backDc, &rc, brush);
        }
    }

    private void DrawHandles(PixelRect r)
    {
        int size = SelectionOverlay.HandleSize(Scale), half = size / 2;
        int cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
        ReadOnlySpan<(int X, int Y)> points =
        [
            (r.Left, r.Top), (cx, r.Top), (r.Right - 1, r.Top), (r.Right - 1, cy),
            (r.Right - 1, r.Bottom - 1), (cx, r.Bottom - 1), (r.Left, r.Bottom - 1), (r.Left, cy),
        ];
        foreach (var (x, y) in points)
        {
            var rc = new RECT(x - half, y - half, x - half + size, y - half + size);
            User32.FillRect(_backDc, &rc, _whiteBrush);
            User32.FrameRect(_backDc, &rc, _accentBrush);
        }
    }

    private void DrawLabel(PixelRect r, string text, bool centered = false)
    {
        if (r.IsEmpty) return;
        var rc = RECT.From(r);
        User32.FillRect(_backDc, &rc, _labelBrush);
        var textRc = RECT.From(r.Inflate(-(int)(8 * Scale)));
        uint flags = GDI.DT_SINGLELINE | GDI.DT_VCENTER | GDI.DT_NOPREFIX | DT_END_ELLIPSIS | (centered ? GDI.DT_CENTER : GDI.DT_LEFT);
        User32.DrawTextW(_backDc, text, text.Length, &textRc, flags);
    }

    private void DrawQuickBar(PixelRect bar)
    {
        var local = ToLocal(bar);
        var rc = RECT.From(local);
        User32.FillRect(_backDc, &rc, _labelBrush);
        User32.FrameRect(_backDc, &rc, _accentBrush);
        int hover = _owner.QuickHover;
        var oldFont = Gdi32.SelectObject(_backDc, _iconFont);
        for (int i = 0; i < SelectionOverlay.QuickButtons.Length; i++)
        {
            var b = RECT.From(ToLocal(_owner.QuickButtonRect(i)));
            if (i == hover) User32.FillRect(_backDc, &b, _hoverBrush);
            var glyph = SelectionOverlay.QuickButtons[i].Glyph;
            User32.DrawTextW(_backDc, glyph, glyph.Length, &b, GDI.DT_CENTER | GDI.DT_VCENTER | GDI.DT_SINGLELINE | GDI.DT_NOPREFIX);
        }
        Gdi32.SelectObject(_backDc, oldFont);
        if (hover >= 0) DrawLabel(ToLocal(_owner.QuickTipRect()), SelectionOverlay.QuickButtons[hover].Tip(), centered: true);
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

        // Píxel central y marco.
        var center = new PixelRect(zoom.X + cells / 2 * cell, zoom.Y + cells / 2 * cell, cell + 1, cell + 1);
        var cr = RECT.From(center);
        User32.FrameRect(_backDc, &cr, _whiteBrush);
        DrawFrame(zoom, Math.Max(1, (int)Math.Round(Scale)), _accentBrush);

        // Coordenadas virtuales y color HEX del píxel.
        uint bgra = _owner.Snapshot.PixelAt(_owner.Cursor);
        string hex = $"#{(bgra >> 16) & 0xFF:X2}{(bgra >> 8) & 0xFF:X2}{bgra & 0xFF:X2}";
        var info = new PixelRect(box.X, zoom.Bottom, size, box.Height - size);
        var line1 = info with { Height = info.Height / 2 };
        var line2 = new PixelRect(info.X, info.Y + line1.Height, info.Width, info.Height - line1.Height);
        DrawLabel(line1, $"{_owner.Cursor.X}, {_owner.Cursor.Y}   {hex}");
        DrawLabel(line2, $"RGB {(bgra >> 16) & 0xFF}, {(bgra >> 8) & 0xFF}, {bgra & 0xFF}   · C");
        int sw = line1.Height * 2 / 3;
        info = line1;
        var swatch = new RECT(info.Right - sw - (int)(8 * Scale), info.Y + (info.Height - sw) / 2, info.Right - (int)(8 * Scale), info.Y + (info.Height - sw) / 2 + sw);
        var brush = Gdi32.CreateSolidBrush(ColorRef.FromRgb((byte)(bgra >> 16), (byte)(bgra >> 8), (byte)bgra));
        User32.FillRect(_backDc, &swatch, brush);
        User32.FrameRect(_backDc, &swatch, _whiteBrush);
        Gdi32.DeleteObject(brush);
    }

    protected override void OnDestroyed()
    {
        Gdi32.SelectObject(_srcDc, _oldSrc);
        Gdi32.SelectObject(_dimDc, _oldDim);
        Gdi32.SelectObject(_backDc, _oldBack);
        Gdi32.DeleteDC(_srcDc);
        Gdi32.DeleteDC(_dimDc);
        Gdi32.DeleteDC(_backDc);
        foreach (var obj in new[] { _font, _iconFont, _accentBrush, _labelBrush, _whiteBrush, _gridPen, _hoverBrush }) Gdi32.DeleteObject(obj);
        _dimmed.Dispose();
        _back.Dispose();
    }
}
