using SnapTools.Interop;

namespace SnapTools.Overlay;

/// <summary>
/// Ayudas de pintado GDI para las ventanas pequeñas del residente (aviso, barra rápida, fijadas):
/// colores del tema oscuro de SnapTools, texto y botones planos con estado "hover".
/// </summary>
internal static unsafe class GdiKit
{
    public static readonly uint Background = ColorRef.FromRgb(0x2B, 0x2B, 0x2B);
    public static readonly uint BackgroundHover = ColorRef.FromRgb(0x3D, 0x3D, 0x3D);
    public static readonly uint Border = ColorRef.FromRgb(0x50, 0x50, 0x50);
    public static readonly uint TextColor = ColorRef.FromRgb(0xF0, 0xF0, 0xF0);
    public static readonly uint TextDim = ColorRef.FromRgb(0xB0, 0xB0, 0xB0);
    public static readonly uint Accent = ColorRef.FromRgb(0x00, 0x78, 0xD4);
    public static readonly uint AccentHover = ColorRef.FromRgb(0x1A, 0x8A, 0xE0);

    public static nint Font(double scale, int sizeDip, bool bold = false, string face = "Segoe UI") =>
        Gdi32.CreateFontW(-(int)Math.Round(sizeDip * scale), 0, 0, 0, bold ? GDI.FW_SEMIBOLD : GDI.FW_NORMAL,
            0, 0, 0, 1, 0, 0, GDI.CLEARTYPE_QUALITY, 0, face);

    public static void Fill(nint hdc, RECT r, uint color)
    {
        var brush = Gdi32.CreateSolidBrush(color);
        User32.FillRect(hdc, &r, brush);
        Gdi32.DeleteObject(brush);
    }

    public static void FillRound(nint hdc, RECT r, int radius, uint fill, uint? border = null)
    {
        var brush = Gdi32.CreateSolidBrush(fill);
        var pen = Gdi32.CreatePen(GDI.PS_SOLID, 1, border ?? fill);
        var oldBrush = Gdi32.SelectObject(hdc, brush);
        var oldPen = Gdi32.SelectObject(hdc, pen);
        Gdi32.RoundRect(hdc, r.Left, r.Top, r.Right, r.Bottom, radius * 2, radius * 2);
        Gdi32.SelectObject(hdc, oldBrush);
        Gdi32.SelectObject(hdc, oldPen);
        Gdi32.DeleteObject(brush);
        Gdi32.DeleteObject(pen);
    }

    public static void Frame(nint hdc, RECT r, uint color, int width = 1)
    {
        var brush = Gdi32.CreateSolidBrush(color);
        for (int i = 0; i < width; i++)
        {
            var f = new RECT(r.Left + i, r.Top + i, r.Right - i, r.Bottom - i);
            User32.FrameRect(hdc, &f, brush);
        }
        Gdi32.DeleteObject(brush);
    }

    public static void Text(nint hdc, string text, RECT r, nint font, uint color, uint format)
    {
        var old = Gdi32.SelectObject(hdc, font);
        Gdi32.SetBkMode(hdc, GDI.TRANSPARENT);
        Gdi32.SetTextColor(hdc, color);
        User32.DrawTextW(hdc, text, text.Length, &r, format | GDI.DT_NOPREFIX);
        Gdi32.SelectObject(hdc, old);
    }

    public static int MeasureWidth(nint hdc, string text, nint font)
    {
        var old = Gdi32.SelectObject(hdc, font);
        var r = new RECT(0, 0, 10000, 1000);
        User32.DrawTextW(hdc, text, text.Length, &r, GDI.DT_CALCRECT | GDI.DT_SINGLELINE | GDI.DT_NOPREFIX);
        Gdi32.SelectObject(hdc, old);
        return r.Width;
    }

    /// <summary>Pinta en un búfer y lo vuelca de una vez (sin parpadeo).</summary>
    public static void DoubleBuffered(nint hwnd, Action<nint, RECT> paint)
    {
        PAINTSTRUCT ps;
        var hdc = User32.BeginPaint(hwnd, &ps);
        User32.GetClientRect(hwnd, out var rc);
        if (rc.Width > 0 && rc.Height > 0)
        {
            var memDc = Gdi32.CreateCompatibleDC(hdc);
            var bmp = Gdi32.CreateCompatibleBitmap(hdc, rc.Width, rc.Height);
            var old = Gdi32.SelectObject(memDc, bmp);
            paint(memDc, rc);
            Gdi32.BitBlt(hdc, 0, 0, rc.Width, rc.Height, memDc, 0, 0, GDI.SRCCOPY);
            Gdi32.SelectObject(memDc, old);
            Gdi32.DeleteObject(bmp);
            Gdi32.DeleteDC(memDc);
        }
        User32.EndPaint(hwnd, &ps);
    }

    /// <summary>Pide WM_MOUSELEAVE para quitar el estado "hover" al salir.</summary>
    public static void TrackLeave(nint hwnd)
    {
        var tme = new TRACKMOUSEEVENT { cbSize = (uint)sizeof(TRACKMOUSEEVENT), dwFlags = TME.LEAVE, hwndTrack = hwnd };
        User32.TrackMouseEvent(&tme);
    }
}

/// <summary>Fila de botones planos (texto) con "hover" y pulsación, para ventanas GDI.</summary>
internal sealed class ButtonStrip
{
    public sealed record Item(string Label, Action OnClick, bool Primary = false, string? Tooltip = null);

    private readonly List<Item> _items;
    private RECT[] _rects = [];

    public ButtonStrip(IEnumerable<Item> items) => _items = items.ToList();

    public int Hover { get; private set; } = -1;

    public IReadOnlyList<Item> Items => _items;

    /// <summary>Coloca los botones de izquierda a derecha en <paramref name="area"/>; devuelve el ancho usado.</summary>
    public int Layout(nint hdc, RECT area, nint font, int padX, int gap)
    {
        _rects = new RECT[_items.Count];
        int x = area.Left;
        for (int i = 0; i < _items.Count; i++)
        {
            int w = GdiKit.MeasureWidth(hdc, _items[i].Label, font) + 2 * padX;
            _rects[i] = new RECT(x, area.Top, x + w, area.Bottom);
            x += w + gap;
        }
        return x - gap - area.Left;
    }

    /// <summary>Desplaza los botones (para alinearlos a la derecha tras medir).</summary>
    public void Offset(int dx)
    {
        for (int i = 0; i < _rects.Length; i++)
        {
            var r = _rects[i];
            _rects[i] = new RECT(r.Left + dx, r.Top, r.Right + dx, r.Bottom);
        }
    }

    public void Paint(nint hdc, nint font, int radius)
    {
        for (int i = 0; i < _rects.Length; i++)
        {
            var item = _items[i];
            bool hover = i == Hover;
            uint fill = item.Primary ? (hover ? GdiKit.AccentHover : GdiKit.Accent) : (hover ? GdiKit.BackgroundHover : ColorRef.FromRgb(0x35, 0x35, 0x35));
            GdiKit.FillRound(hdc, _rects[i], radius, fill, item.Primary ? null : GdiKit.Border);
            GdiKit.Text(hdc, item.Label, _rects[i], font, GdiKit.TextColor, GDI.DT_CENTER | GDI.DT_VCENTER | GDI.DT_SINGLELINE);
        }
    }

    public int HitTest(int x, int y)
    {
        for (int i = 0; i < _rects.Length; i++)
        {
            var r = _rects[i];
            if (x >= r.Left && x < r.Right && y >= r.Top && y < r.Bottom) return i;
        }
        return -1;
    }

    /// <summary>Actualiza el "hover"; devuelve true si ha cambiado (hay que repintar).</summary>
    public bool SetHover(int index)
    {
        if (index == Hover) return false;
        Hover = index;
        return true;
    }

    public RECT RectOf(int index) => _rects[index];
}
