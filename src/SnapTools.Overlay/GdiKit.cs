using SnapTools.Interop;

namespace SnapTools.Overlay;

/// <summary>Colores (COLORREF) de las ventanas del residente. Cada fondo lleva su color de texto.</summary>
internal sealed record Palette
{
    /// <summary>Tema oscuro de SnapTools.</summary>
    public static readonly Palette Dark = new()
    {
        Background = ColorRef.FromRgb(0x24, 0x24, 0x24),
        Label = ColorRef.FromRgb(0x20, 0x20, 0x20),
        Button = ColorRef.FromRgb(0x32, 0x32, 0x32),
        Text = ColorRef.FromRgb(0xF0, 0xF0, 0xF0),
        TextDim = ColorRef.FromRgb(0xB0, 0xB0, 0xB0),
        Border = ColorRef.FromRgb(0x46, 0x46, 0x46),
        Hover = ColorRef.FromRgb(0x3D, 0x3D, 0x3D),
        HoverText = ColorRef.FromRgb(0xF0, 0xF0, 0xF0),
        Accent = ColorRef.FromRgb(0x4C, 0xC2, 0xFF),
        AccentHover = ColorRef.FromRgb(0x47, 0xB1, 0xE8),
        AccentText = ColorRef.FromRgb(0, 0, 0),
        AccentHoverText = ColorRef.FromRgb(0, 0, 0),
        Line = ColorRef.FromRgb(0x00, 0x78, 0xD4),
    };

    /// <summary>Tema claro: solo para los avisos. Lo que va sobre la pantalla capturada es siempre oscuro.</summary>
    public static readonly Palette Light = new()
    {
        Background = ColorRef.FromRgb(0xF9, 0xF9, 0xF9),
        Label = ColorRef.FromRgb(0xF9, 0xF9, 0xF9),
        Button = ColorRef.FromRgb(0xFE, 0xFE, 0xFE),
        Text = ColorRef.FromRgb(0x1B, 0x1B, 0x1B),
        TextDim = ColorRef.FromRgb(0x5D, 0x5D, 0x5D),
        Border = ColorRef.FromRgb(0xD6, 0xD6, 0xD6),
        Hover = ColorRef.FromRgb(0xEE, 0xEE, 0xEE),
        HoverText = ColorRef.FromRgb(0x1B, 0x1B, 0x1B),
        Accent = ColorRef.FromRgb(0x00, 0x5F, 0xB8),
        AccentHover = ColorRef.FromRgb(0x19, 0x6E, 0xBF),
        AccentText = ColorRef.FromRgb(0xFF, 0xFF, 0xFF),
        AccentHoverText = ColorRef.FromRgb(0xFF, 0xFF, 0xFF),
        Line = ColorRef.FromRgb(0x00, 0x78, 0xD4),
    };

    public required uint Background { get; init; }
    public required uint Label { get; init; }
    public required uint Button { get; init; }
    public required uint Text { get; init; }
    public required uint TextDim { get; init; }
    public required uint Border { get; init; }
    public required uint Hover { get; init; }
    public required uint HoverText { get; init; }
    public required uint Accent { get; init; }
    public required uint AccentHover { get; init; }
    public required uint AccentText { get; init; }
    public required uint AccentHoverText { get; init; }

    /// <summary>Acento sin aclarar: borde de la selección y de las imágenes fijadas, que va sobre cualquier color.</summary>
    public required uint Line { get; init; }

    /// <summary>Con un tema de contraste solo se usan los colores que ha elegido el usuario.</summary>
    private static Palette HighContrast()
    {
        uint window = Accessibility.SystemColor(COLOR.WINDOW), text = Accessibility.SystemColor(COLOR.WINDOWTEXT);
        uint highlight = Accessibility.SystemColor(COLOR.HIGHLIGHT), highlightText = Accessibility.SystemColor(COLOR.HIGHLIGHTTEXT);
        return new Palette
        {
            Background = window,
            Label = window,
            Button = window,
            Text = text,
            TextDim = text,
            Border = text,
            Hover = highlight,
            HoverText = highlightText,
            Accent = highlight,
            AccentHover = text,
            AccentText = highlightText,
            AccentHoverText = window,
            Line = highlight,
        };
    }

    public static Palette ForCurrentTheme() => Accessibility.HighContrast ? HighContrast() : Dark.WithSystemAccent(tone: 1);

    /// <param name="theme">El de la configuración: "light", "dark" o el del sistema.</param>
    public static Palette ForToast(string theme)
    {
        if (Accessibility.HighContrast) return HighContrast();
        bool light = theme == "light" || (theme != "dark" && SystemTheme.AppsUseLight);
        return light ? Light.WithSystemAccent(tone: 4) : Dark.WithSystemAccent(tone: 1);
    }

    /// <summary>El acento elegido en Windows, con los tonos que usa WinUI: claro sobre oscuro y oscuro sobre claro.</summary>
    /// <param name="tone">Posición en la paleta de Windows, del más claro (0) al más oscuro (6). El 3 es el elegido.</param>
    private Palette WithSystemAccent(int tone)
    {
        if (SystemTheme.AccentPalette() is not { } tones) return this;
        uint Tone(int i) => ColorRef.FromRgb(tones[i * 4], tones[i * 4 + 1], tones[i * 4 + 2]);
        uint accent = Tone(tone);
        return this with { Accent = accent, AccentHover = RoundCorners.Mix(accent, Background, 0.1), Line = Tone(3) };
    }
}

/// <summary>
/// Ayudas de pintado GDI para las ventanas pequeñas del residente (aviso, barra rápida, fijadas):
/// colores, texto y botones planos con estado "hover".
/// </summary>
internal static unsafe class GdiKit
{
    /// <summary>Paleta en uso. Cada ventana la actualiza al crearse: el tema puede cambiar con la app abierta.</summary>
    public static Palette Colors { get; private set; } = Palette.Dark;

    /// <summary>Con un tema de contraste, los bordes van más marcados.</summary>
    public static bool HighContrast { get; private set; }

    public static void RefreshColors()
    {
        Colors = Palette.ForCurrentTheme();
        HighContrast = Accessibility.HighContrast;
    }

    /// <summary>Letra de Windows 11 o, si no está, la de Windows 10.</summary>
    private static string TextFace { get; } = InstalledFace("SegUIVar.ttf", "Segoe UI Variable Text", "Segoe UI");

    private static string InstalledFace(string file, string face, string fallback) =>
        File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), file)) ? face : fallback;

    public static nint Font(double scale, int sizeDip, bool bold = false, string? face = null) =>
        Gdi32.CreateFontW(-(int)Math.Round(sizeDip * scale), 0, 0, 0, bold ? GDI.FW_SEMIBOLD : GDI.FW_NORMAL,
            0, 0, 0, 1, 0, 0, GDI.CLEARTYPE_QUALITY, 0, face ?? TextFace);

    public static void Fill(nint hdc, RECT r, uint color)
    {
        var brush = Gdi32.CreateSolidBrush(color);
        User32.FillRect(hdc, &r, brush);
        Gdi32.DeleteObject(brush);
    }

    public static void FillRound(nint hdc, RECT r, int radius, uint fill, uint? border = null)
    {
        var corners = new RoundCorners(hdc, r, radius);
        Fill(hdc, r, fill);
        corners.Finish(border);
    }

    /// <summary>Fuente de iconos de Windows 11 o, si no está, la de Windows 10: comparten los códigos que se usan aquí.</summary>
    public static string IconFace { get; } = InstalledFace("SegoeIcons.ttf", "Segoe Fluent Icons", "Segoe MDL2 Assets");

    /// <summary>
    /// Esquinas redondeadas y borde fino de una ventana sin marco. Windows 11 los dibuja él, con sombra;
    /// en Windows 10 se recorta la ventana.
    /// </summary>
    public static void RoundWindow(nint hwnd, int width, int height, int radius, uint border)
    {
        int round = 2; // DWMWCP_ROUND
        if (Dwmapi.DwmSetWindowAttribute(hwnd, DWMWA.WINDOW_CORNER_PREFERENCE, &round, sizeof(int)) == 0)
        {
            Dwmapi.DwmSetWindowAttribute(hwnd, DWMWA.BORDER_COLOR, &border, sizeof(uint));
            return;
        }
        User32.SetWindowRgn(hwnd, Gdi32.CreateRoundRectRgn(0, 0, width + 1, height + 1, 2 * radius, 2 * radius), true);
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
            var bmp = Gdi32.CreateCompatibleBitmap(hdc, rc.Width, rc.Height);
            using (var mem = new MemoryDC(bmp, hdc))
            {
                paint(mem.Hdc, rc);
                Gdi32.BitBlt(hdc, 0, 0, rc.Width, rc.Height, mem.Hdc, 0, 0, GDI.SRCCOPY);
            }
            Gdi32.DeleteObject(bmp);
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

/// <summary>
/// Redondea, con el borde suavizado, lo que se dibuje dentro de un rectángulo: guarda los píxeles que
/// quedarán fuera de las esquinas y, al terminar, los devuelve mezclados. GDI solo dibuja curvas dentadas.
/// </summary>
internal readonly struct RoundCorners
{
    private readonly nint _hdc;
    private readonly RECT _rect;
    private readonly int _radius;
    private readonly uint[] _behind; // 4 por posición: una de cada esquina

    public RoundCorners(nint hdc, RECT rect, int radius)
    {
        (_hdc, _rect) = (hdc, rect);
        _radius = Math.Max(0, Math.Min(radius, Math.Min(rect.Width, rect.Height) / 2));
        _behind = new uint[_radius * _radius * 4];
        for (int y = 0; y < _radius; y++)
        {
            for (int x = 0; x < _radius; x++)
            {
                if (Coverage(x, y, _radius) >= 1) continue;
                for (int corner = 0; corner < 4; corner++)
                {
                    var (px, py) = Corner(corner, x, y);
                    _behind[(y * _radius + x) * 4 + corner] = Gdi32.GetPixel(hdc, px, py);
                }
            }
        }
    }

    /// <summary>Redondea lo dibujado y, si se indica, le pone un borde de un píxel.</summary>
    public void Finish(uint? border = null)
    {
        if (border is { } line) GdiKit.Frame(_hdc, _rect, line);
        for (int y = 0; y < _radius; y++)
        {
            for (int x = 0; x < _radius; x++)
            {
                double outer = Coverage(x, y, _radius), inner = border is null ? 1 : Coverage(x, y, _radius - 1);
                bool onFrame = border is not null && (x == 0 || y == 0); // aquí ya está el borde, no el contenido
                if (outer >= 1 && (inner >= 1 || onFrame)) continue;
                for (int corner = 0; corner < 4; corner++)
                {
                    var (px, py) = Corner(corner, x, y);
                    uint color = Gdi32.GetPixel(_hdc, px, py);
                    if (color == CLR_INVALID) continue; // fuera del monitor
                    if (border is { } edge && !onFrame) color = Mix(edge, color, inner);
                    if (outer < 1) color = Mix(_behind[(y * _radius + x) * 4 + corner], color, outer);
                    Gdi32.SetPixelV(_hdc, px, py, color);
                }
            }
        }
    }

    private const uint CLR_INVALID = 0xFFFFFFFF;

    private (int X, int Y) Corner(int corner, int x, int y) =>
        ((corner & 1) == 0 ? _rect.Left + x : _rect.Right - 1 - x, (corner & 2) == 0 ? _rect.Top + y : _rect.Bottom - 1 - y);

    /// <summary>Parte del píxel que queda dentro de un círculo de ese radio, centrado donde acaba la esquina.</summary>
    private double Coverage(int x, int y, int radius)
    {
        double dx = _radius - x - 0.5, dy = _radius - y - 0.5;
        return Math.Clamp(radius - Math.Sqrt(dx * dx + dy * dy) + 0.5, 0, 1);
    }

    internal static uint Mix(uint from, uint to, double amount)
    {
        uint result = 0;
        for (int shift = 0; shift < 24; shift += 8)
        {
            double a = from >> shift & 0xFF, b = to >> shift & 0xFF;
            result |= (uint)Math.Round(a + (b - a) * amount) << shift;
        }
        return result;
    }
}

/// <summary>Fila de botones planos (texto) con "hover" y pulsación, para ventanas GDI.</summary>
internal sealed class ButtonStrip
{
    private readonly List<ActionToast.Action> _items;
    private RECT[] _rects = [];

    public ButtonStrip(IEnumerable<ActionToast.Action> items) => _items = items.ToList();

    public int Hover { get; private set; } = -1;

    public IReadOnlyList<ActionToast.Action> Items => _items;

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

    public void Paint(nint hdc, nint font, int radius, Palette colors)
    {
        for (int i = 0; i < _rects.Length; i++)
        {
            var item = _items[i];
            bool hover = i == Hover;
            var (fill, text) = (item.Primary, hover) switch
            {
                (true, false) => (colors.Accent, colors.AccentText),
                (true, true) => (colors.AccentHover, colors.AccentHoverText),
                (false, false) => (colors.Button, colors.Text),
                (false, true) => (colors.Hover, colors.HoverText),
            };
            GdiKit.FillRound(hdc, _rects[i], radius, fill, item.Primary ? null : colors.Border);
            GdiKit.Text(hdc, item.Label, _rects[i], font, text, GDI.DT_CENTER | GDI.DT_VCENTER | GDI.DT_SINGLELINE);
        }
    }

    public int HitTest(int x, int y)
    {
        for (int i = 0; i < _rects.Length; i++)
        {
            if (_rects[i].Contains(x, y)) return i;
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
}
