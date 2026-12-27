using System.Runtime.InteropServices;
using SnapTools.Capture;
using SnapTools.Core.Geometry;
using SnapTools.Core.Imaging;
using SnapTools.Core.Localization;
using SnapTools.Interop;

namespace SnapTools.Overlay;

/// <summary>Lo que una imagen fijada pide al residente.</summary>
public sealed record PinActions(Action<PixelBuffer> Copy, Action<PixelBuffer> Save, Action<PixelBuffer> Edit, Action? Closed = null);

/// <summary>
/// Imagen fijada en pantalla: ventana siempre encima, sin marco, que se arrastra con el
/// ratón o con las flechas. Rueda = zoom alrededor del cursor; Ctrl+rueda = opacidad; doble clic o
/// Esc = cerrar; clic derecho = menú (copiar, guardar, editar, opacidad, tamaño real, cerrar). Viven en el
/// proceso residente: sobreviven al editor y no cargan WinUI.
/// <para>
/// La ventana nunca es mayor que la pantalla, para que ampliar no gaste memoria en lo que no se ve. Si la
/// imagen ampliada no cabe, la ventana es la parte que se ve de ella (<see cref="Frame"/>). Tampoco tapa la
/// barra de tareas (<see cref="KeepTaskbarVisible"/>).
/// </para>
/// </summary>
public sealed unsafe class PinWindow : NativeWindow
{
    private const double MinZoom = 0.1, MaxZoom = 8;
    private const int TimerLabel = 1;
    private static readonly List<PinWindow> s_all = [];

    private readonly PixelBuffer? _transparent; // la original, si no es igual que lo que se ve
    private readonly double _sourceDpi;
    private readonly DibBitmap _dib;
    private readonly PinActions _actions;
    private readonly double _scale;
    private readonly nint _labelFont;
    private double _zoom = 1;
    private PixelPoint _view; // qué punto de la imagen ampliada queda en la esquina de la ventana
    private (PixelPoint Cursor, PixelRect Frame)? _drag;
    private byte _opacity = 255;
    private string? _label;
    private PixelRect[] _clip = []; // lo que se ve de la ventana, en sus coordenadas; vacío = entera

    public static int Count => s_all.Count;

    /// <summary>Dónde está el ratón y cuánto deja libre la barra de tareas en cada monitor. Los tests ponen los suyos.</summary>
    internal Func<PixelPoint> CursorPosition { get; init; } = Monitors.CursorPosition;
    internal Func<IReadOnlyList<PixelRect>> WorkAreas { get; init; } = () => [.. Monitors.GetAll().Select(m => m.WorkArea)];

    public static void CloseAll()
    {
        foreach (var pin in s_all.ToList()) pin.Dispose();
    }

    /// <param name="screenRect">Dónde estaba la región capturada (se fija justo encima); null = centrada.</param>
    public PinWindow(PixelBuffer image, PixelRect? screenRect, PinActions actions)
    {
        GdiKit.RefreshColors();
        _sourceDpi = image.SourceDpi;
        _actions = actions;
        _dib = DibBitmap.FromPixelBuffer(image);
        // La ventana no es transparente: sin fondo, la sombra y las esquinas redondeadas saldrían negras.
        if (ImageOps.FlattenOnWhite(MemoryMarshal.AsBytes(_dib.Pixels))) _transparent = image;

        var monitors = Monitors.GetAll();
        var monitor = Monitors.FromPoint(monitors, screenRect?.Center ?? Monitors.CursorPosition());
        _scale = monitor.Scale;
        _labelFont = GdiKit.Font(_scale, 12, bold: true);
        var wa = monitor.WorkArea;
        // Si no cabe, se reduce al 80 % del área de trabajo.
        if (screenRect is null) _zoom = Math.Min(1, Math.Min(wa.Width * 0.8 / image.Width, wa.Height * 0.8 / image.Height));
        int w = Scaled(image.Width), h = Scaled(image.Height);
        int x = screenRect?.X ?? wa.X + (wa.Width - w) / 2;
        int y = screenRect?.Y ?? wa.Y + (wa.Height - h) / 2;

        CreateHandle("SnapTools.Pin", WS_EX.TOPMOST | WS_EX.TOOLWINDOW | WS_EX.LAYERED, WS.POPUP, x, y, w, h,
            cursorId: IDC.SIZEALL, classStyle: CS.DBLCLKS);
        User32.SetLayeredWindowAttributes(Handle, 0, _opacity, LWA.ALPHA);
        SetAccessibleName(Strings.PinName(image.Width, image.Height));
        Place(new PixelRect(x, y, w, h)); // una captura de la pantalla entera taparía la barra de tareas
        User32.ShowWindow(Handle, SW.SHOW);
        User32.SetForegroundWindow(Handle);
        s_all.Add(this);
        if (Filled is not null) ShowLabel(Strings.PinEscHint);
    }

    /// <summary>La imagen tal como se fijó. Solo se guarda aparte si tiene transparencia: así ocupa la mitad.</summary>
    internal PixelBuffer Image()
    {
        if (_transparent is not null) return _transparent;
        var shown = _dib.ToPixelBuffer(new PixelRect(0, 0, _dib.Width, _dib.Height));
        return new PixelBuffer(shown.Width, shown.Height, shown.Data) { SourceDpi = _sourceDpi };
    }

    private int Scaled(int size) => Math.Max(8, (int)Math.Round(size * _zoom));

    private int Px(int dips) => (int)Math.Round(dips * _scale);

    protected override nint WndProc(uint msg, nint wParam, nint lParam, ref bool handled)
    {
        handled = true;
        switch (msg)
        {
            case WM.NCHITTEST:
                return HT.CAPTION; // toda la ventana se arrastra
            case WM.NCLBUTTONDOWN when !FitsInWindow:
                // Windows movería la ventana, no la parte de la imagen que se ve.
                _drag = (CursorPosition(), Frame);
                User32.SetCapture(Handle);
                return 0;
            case WM.MOUSEMOVE when _drag is { } drag:
                var cursor = CursorPosition();
                Place(drag.Frame.Offset(cursor.X - drag.Cursor.X, cursor.Y - drag.Cursor.Y));
                User32.UpdateWindow(Handle); // que siga al ratón sin esperar a que se pare
                return 0;
            case WM.LBUTTONUP when _drag is not null:
                User32.ReleaseCapture();
                return 0;
            case WM.CAPTURECHANGED:
                _drag = null;
                return 0;
            case WM.DISPLAYCHANGE:
            case WM.SETTINGCHANGE:
                Place(Frame); // la pantalla puede ser ahora más pequeña, o la barra de tareas más grande
                KeepTaskbarVisible();
                return 0;
            case WM.WINDOWPOSCHANGED:
                KeepTaskbarVisible();
                break; // Windows también tiene que recibirlo
            case WM.NCLBUTTONDBLCLK:
                Dispose();
                return 0;
            case WM.CONTEXTMENU:
                ShowMenu(LoWord(lParam), HiWord(lParam));
                return 0;
            case WM.MOUSEWHEEL:
            {
                int delta = HiWord(wParam);
                bool ctrl = (LoWord(wParam) & 0x0008) != 0; // MK_CONTROL
                if (ctrl) SetOpacity(_opacity + (delta > 0 ? 25 : -25));
                else ZoomBy(delta > 0 ? 1.1 : 1 / 1.1, new POINT(LoWord(lParam), HiWord(lParam)));
                return 0;
            }
            case WM.KEYDOWN:
                OnKey((int)wParam);
                return 0;
            case WM.PAINT:
                GdiKit.DoubleBuffered(Handle, Paint);
                return 0;
            case WM.PRINTCLIENT:
                User32.GetClientRect(Handle, out var client);
                Paint(wParam, client);
                return 0;
            case WM.ERASEBKGND:
                return 1;
            case WM.TIMER when wParam == TimerLabel:
                User32.KillTimer(Handle, TimerLabel);
                _label = null;
                Invalidate();
                return 0;
        }
        handled = false;
        return 0;
    }

    private void OnKey(int vk)
    {
        bool ctrl = User32.GetKeyState(VK.CONTROL) < 0;
        int step = User32.GetKeyState(VK.SHIFT) < 0 ? 10 : 1;
        switch (vk)
        {
            case VK.ESCAPE when _drag is { } drag: // como al arrastrar cualquier ventana: vuelve a su sitio
                User32.ReleaseCapture();
                Place(drag.Frame);
                break;
            case VK.ESCAPE:
                Dispose();
                break;
            case VK.LEFT: MoveBy(-step, 0); break;
            case VK.RIGHT: MoveBy(step, 0); break;
            case VK.UP: MoveBy(0, -step); break;
            case VK.DOWN: MoveBy(0, step); break;
            case VK.KEY_C when ctrl:
                _actions.Copy(Image());
                break;
            case VK.KEY_S when ctrl:
                _actions.Save(Image());
                break;
            case VK.KEY_0 or VK.NUMPAD0:
                SetZoom(1, null);
                break;
            case VK.ADD or VK.OEM_PLUS:
                ZoomBy(1.1, null);
                break;
            case VK.SUBTRACT or VK.OEM_MINUS:
                ZoomBy(1 / 1.1, null);
                break;
        }
    }

    private void MoveBy(int dx, int dy) => Place(Frame.Offset(dx, dy));

    private PixelRect WindowRect
    {
        get
        {
            User32.GetWindowRect(Handle, out var wr);
            return wr.ToPixelRect();
        }
    }

    /// <summary>La imagen ampliada entera, en coordenadas de pantalla. Si cabe, es la propia ventana.</summary>
    internal PixelRect Frame => new(WindowRect.X - _view.X, WindowRect.Y - _view.Y, Scaled(_dib.Width), Scaled(_dib.Height));

    private bool FitsInWindow => (WindowRect.Width, WindowRect.Height) == (Frame.Width, Frame.Height);

    /// <summary>
    /// Pone la imagen ampliada en ese sitio. Lo que no cabe en la pantalla se recorre por dentro de la ventana, que
    /// mientras se arrastra no cambia de tamaño: se mueve ella o se mueve lo de dentro, y así no parpadea.
    /// </summary>
    private void Place(PixelRect frame)
    {
        var screen = WorkAreas().Aggregate(PixelRect.Empty, (all, area) => all.Union(area));
        int w = Math.Min(frame.Width, screen.Width), h = Math.Min(frame.Height, screen.Height);
        int x = Math.Clamp(screen.X, frame.X, frame.Right - w), y = Math.Clamp(screen.Y, frame.Y, frame.Bottom - h);
        var view = new PixelPoint(x - frame.X, y - frame.Y);
        if (view != _view) Invalidate();
        _view = view;
        User32.SetWindowPos(Handle, 0, x, y, w, h, SWP.NOZORDER | SWP.NOACTIVATE);
    }

    /// <summary>
    /// Deja sin dibujar lo que caería sobre la barra de tareas de algún monitor. No se aplica a una imagen pequeña
    /// que se haya puesto encima de ella: escondida detrás, no se podría volver a coger.
    /// </summary>
    private void KeepTaskbarVisible()
    {
        var (window, frame, areas) = (WindowRect, Frame, WorkAreas());
        PixelRect[] visible = [.. areas.Select(window.Intersect).Where(r => !r.IsEmpty).Select(r => r.Offset(-window.X, -window.Y))];
        bool tooBig = areas.All(a => frame.Width > a.Width || frame.Height > a.Height);
        bool onTaskbar = !tooBig && !areas.Any(a => a.Contains(frame.Center));
        if (onTaskbar || visible.Sum(r => (long)r.Width * r.Height) == (long)window.Width * window.Height) visible = [];
        if (visible.AsSpan().SequenceEqual(_clip)) return;

        _clip = visible;
        nint region = 0; // sin región se ve entera
        foreach (var r in visible)
        {
            var part = Gdi32.CreateRectRgn(r.Left, r.Top, r.Right, r.Bottom);
            if (region == 0)
            {
                region = part;
                continue;
            }
            Gdi32.CombineRgn(region, region, part, GDI.RGN_OR);
            Gdi32.DeleteObject(part);
        }
        User32.SetWindowRgn(Handle, region, true); // la región pasa a ser de Windows
    }

    /// <summary>El monitor (sin su barra de tareas) que la imagen tapa entero, o null.</summary>
    internal PixelRect? Filled
    {
        get
        {
            var window = WindowRect;
            foreach (var area in WorkAreas())
            {
                if (window.Contains(area)) return area;
            }
            return null;
        }
    }

    private void ZoomBy(double factor, POINT? screenAnchor) => SetZoom(_zoom * factor, screenAnchor);

    /// <summary>Cambia el zoom manteniendo fijo el punto bajo el cursor (o el centro).</summary>
    private void SetZoom(double zoom, POINT? screenAnchor)
    {
        if (_drag is not null) return;
        zoom = Math.Clamp(zoom, MinZoom, MaxZoom);
        if (Math.Abs(zoom - 1) < 0.04) zoom = 1; // imán al 100 %
        var anchor = screenAnchor?.ToPixelPoint() ?? WindowRect.Center;
        var frame = Frame;
        double fx = (anchor.X - frame.X) / (double)frame.Width, fy = (anchor.Y - frame.Y) / (double)frame.Height;
        _zoom = zoom;
        int w = Scaled(_dib.Width), h = Scaled(_dib.Height);
        Place(new PixelRect(anchor.X - (int)Math.Round(fx * w), anchor.Y - (int)Math.Round(fy * h), w, h));
        ShowLabel(Filled is null ? $"{_zoom * 100:0} %" : $"{_zoom * 100:0} % · {Strings.PinEscHint}");
    }

    private void SetOpacity(int value)
    {
        _opacity = (byte)Math.Clamp(value, 40, 255);
        User32.SetLayeredWindowAttributes(Handle, 0, _opacity, LWA.ALPHA);
        ShowLabel(Strings.PinOpacity((int)Math.Round(_opacity * 100 / 255.0)));
    }

    private void ShowLabel(string text)
    {
        _label = text;
        Invalidate();
        User32.SetTimer(Handle, TimerLabel, Filled is null ? 1200u : 4000u, 0); // si lo tapa todo, da tiempo a leer cómo quitarla
        Accessibility.Announce(Handle, text);
    }

    private void Paint(nint hdc, RECT rc)
    {
        // Más grande que la ventana si la imagen no cabe: GDI solo dibuja lo que se ve.
        var image = RECT.From(new PixelRect(-_view.X, -_view.Y, Scaled(_dib.Width), Scaled(_dib.Height)));
        using (var src = new MemoryDC(_dib.HBitmap, hdc))
        {
            Gdi32.SetStretchBltMode(hdc, _zoom < 1 ? GDI.HALFTONE : GDI.COLORONCOLOR);
            Gdi32.StretchBlt(hdc, image.Left, image.Top, image.Width, image.Height, src.Hdc, 0, 0, _dib.Width, _dib.Height, GDI.SRCCOPY);
        }
        GdiKit.Frame(hdc, image, GdiKit.Colors.Line);
        if (_label is { } label)
        {
            var window = WindowRect;
            var corner = Filled ?? window; // la esquina de la ventana puede quedar fuera de la pantalla
            int left = corner.X - window.X + Px(6), top = corner.Y - window.Y + Px(6);
            int width = GdiKit.MeasureWidth(hdc, label, _labelFont) + Px(16);
            var box = new RECT(left, top, left + width, top + Px(24));
            GdiKit.FillRound(hdc, box, Px(4), GdiKit.Colors.Label, GdiKit.Colors.Border);
            GdiKit.Text(hdc, label, box, _labelFont, GdiKit.Colors.Text, GDI.DT_CENTER | GDI.DT_VCENTER | GDI.DT_SINGLELINE);
        }
    }

    private void ShowMenu(int x, int y)
    {
        if (x == -1 && y == -1)
        {
            User32.GetWindowRect(Handle, out var wr);
            x = wr.Left + 8;
            y = wr.Top + 8;
        }
        var menu = User32.CreatePopupMenu();
        var opacityMenu = User32.CreatePopupMenu();
        try
        {
            User32.AppendMenuW(menu, MF.STRING, 1, Strings.PinCopy + "\tCtrl+C");
            User32.AppendMenuW(menu, MF.STRING, 2, Strings.PinSave + "\tCtrl+S");
            User32.AppendMenuW(menu, MF.STRING, 3, Strings.PinEdit);
            User32.AppendMenuW(menu, MF.SEPARATOR, 0, null);
            foreach (int percent in new[] { 100, 80, 60, 40 })
            {
                uint flags = MF.STRING | (Math.Abs(_opacity * 100 / 255 - percent) <= 2 ? MF.CHECKED : 0);
                User32.AppendMenuW(opacityMenu, flags, (nuint)(100 + percent), $"{percent} %");
            }
            User32.AppendMenuW(menu, MF.POPUP, (nuint)opacityMenu, Strings.PinOpacity((int)Math.Round(_opacity * 100 / 255.0)));
            User32.AppendMenuW(menu, MF.STRING, 4, Strings.PinZoomReset);
            User32.AppendMenuW(menu, MF.SEPARATOR, 0, null);
            User32.AppendMenuW(menu, MF.STRING, 5, Strings.PinClose);
            if (s_all.Count > 1) User32.AppendMenuW(menu, MF.STRING, 6, Strings.PinCloseAll);

            User32.SetForegroundWindow(Handle);
            int cmd = User32.TrackPopupMenuEx(menu, TPM.RETURNCMD | TPM.RIGHTBUTTON, x, y, Handle, 0);
            switch (cmd)
            {
                case 1: _actions.Copy(Image()); break;
                case 2: _actions.Save(Image()); break;
                case 3: _actions.Edit(Image()); break;
                case 4: SetZoom(1, null); break;
                case 5: Dispose(); break;
                case 6: CloseAll(); break;
                case > 100: SetOpacity((cmd - 100) * 255 / 100); break;
            }
        }
        finally
        {
            User32.DestroyMenu(menu); // destruye también el submenú
        }
    }

    protected override void OnDestroyed()
    {
        s_all.Remove(this);
        _dib.Dispose();
        Gdi32.DeleteObject(_labelFont);
        _actions.Closed?.Invoke();
    }
}
