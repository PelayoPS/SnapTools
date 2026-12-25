using System.Runtime.InteropServices;
using SnapTools.Capture;
using SnapTools.Core.Geometry;
using SnapTools.Core.Imaging;
using SnapTools.Core.Localization;
using SnapTools.Interop;

namespace SnapTools.Overlay;

/// <summary>Lo que una imagen fijada pide al residente.</summary>
public sealed record PinActions(Action<PixelBuffer> Copy, Action<PixelBuffer> Save, Action<PixelBuffer> Edit);

/// <summary>
/// Imagen fijada en pantalla: ventana siempre encima, sin marco, que se arrastra con el
/// ratón o con las flechas. Rueda = zoom alrededor del cursor; Ctrl+rueda = opacidad; doble clic o
/// Esc = cerrar; clic derecho = menú (copiar, guardar, editar, opacidad, tamaño real, cerrar). Viven en el
/// proceso residente: sobreviven al editor y no cargan WinUI.
/// </summary>
public sealed unsafe class PinWindow : NativeWindow
{
    private const double MinZoom = 0.1, MaxZoom = 8;
    private const int TimerLabel = 1;
    private static readonly List<PinWindow> s_all = [];

    private readonly PixelBuffer _image;
    private readonly DibBitmap _dib;
    private readonly PinActions _actions;
    private readonly double _scale;
    private readonly nint _labelFont;
    private double _zoom = 1;
    private byte _opacity = 255;
    private string? _label;

    public static int Count => s_all.Count;

    public static void CloseAll()
    {
        foreach (var pin in s_all.ToList()) pin.Dispose();
    }

    /// <param name="screenRect">Dónde estaba la región capturada (se fija justo encima); null = centrada.</param>
    public PinWindow(PixelBuffer image, PixelRect? screenRect, PinActions actions)
    {
        GdiKit.RefreshColors();
        _image = image;
        _actions = actions;
        _dib = DibBitmap.FromPixelBuffer(image);
        // La ventana no es transparente: sin fondo, la sombra y las esquinas redondeadas saldrían negras.
        ImageOps.FlattenOnWhite(MemoryMarshal.AsBytes(_dib.Pixels));

        var monitors = Monitors.GetAll();
        var monitor = Monitors.FromPoint(monitors, screenRect?.Center ?? Monitors.CursorPosition());
        _scale = monitor.Scale;
        _labelFont = GdiKit.Font(_scale, 12, bold: true);
        var wa = monitor.WorkArea;
        int w = image.Width, h = image.Height;
        if (screenRect is null)
        {
            // Si no cabe, se reduce al 80 % del área de trabajo.
            _zoom = Math.Min(1, Math.Min(wa.Width * 0.8 / w, wa.Height * 0.8 / h));
            w = Scaled(image.Width);
            h = Scaled(image.Height);
        }
        int x = screenRect?.X ?? wa.X + (wa.Width - w) / 2;
        int y = screenRect?.Y ?? wa.Y + (wa.Height - h) / 2;

        CreateHandle("SnapTools.Pin", WS_EX.TOPMOST | WS_EX.TOOLWINDOW | WS_EX.LAYERED, WS.POPUP, x, y, w, h,
            cursorId: IDC.SIZEALL, classStyle: 0x0008 /* CS_DBLCLKS */);
        User32.SetLayeredWindowAttributes(Handle, 0, _opacity, 2 /* LWA_ALPHA */);
        SetAccessibleName(Strings.PinName(image.Width, image.Height));
        User32.ShowWindow(Handle, SW.SHOW);
        User32.SetForegroundWindow(Handle);
        s_all.Add(this);
    }

    private int Scaled(int size) => Math.Max(8, (int)Math.Round(size * _zoom));

    private int Px(int dips) => (int)Math.Round(dips * _scale);

    protected override nint WndProc(uint msg, nint wParam, nint lParam, ref bool handled)
    {
        switch (msg)
        {
            case WM.NCHITTEST:
                handled = true;
                return HT.CAPTION; // toda la ventana se arrastra
            case WM.NCLBUTTONDBLCLK:
                handled = true;
                Dispose();
                return 0;
            case WM.CONTEXTMENU:
                handled = true;
                ShowMenu(LoWord(lParam), HiWord(lParam));
                return 0;
            case WM.MOUSEWHEEL:
            {
                handled = true;
                int delta = HiWord(wParam);
                bool ctrl = (LoWord(wParam) & 0x0008) != 0; // MK_CONTROL
                if (ctrl) SetOpacity(_opacity + (delta > 0 ? 25 : -25));
                else ZoomBy(delta > 0 ? 1.1 : 1 / 1.1, new POINT(LoWord(lParam), HiWord(lParam)));
                return 0;
            }
            case WM.KEYDOWN:
                handled = true;
                OnKey((int)wParam);
                return 0;
            case WM.PAINT:
                handled = true;
                GdiKit.DoubleBuffered(Handle, Paint);
                return 0;
            case WM.PRINTCLIENT:
                handled = true;
                User32.GetClientRect(Handle, out var client);
                Paint(wParam, client);
                return 0;
            case WM.ERASEBKGND:
                handled = true;
                return 1;
            case WM.TIMER when wParam == TimerLabel:
                handled = true;
                User32.KillTimer(Handle, TimerLabel);
                _label = null;
                Invalidate();
                return 0;
        }
        return 0;
    }

    private void OnKey(int vk)
    {
        bool ctrl = User32.GetKeyState(VK.CONTROL) < 0;
        int step = User32.GetKeyState(VK.SHIFT) < 0 ? 10 : 1;
        switch (vk)
        {
            case VK.ESCAPE:
                Dispose();
                break;
            case VK.LEFT: MoveBy(-step, 0); break;
            case VK.RIGHT: MoveBy(step, 0); break;
            case VK.UP: MoveBy(0, -step); break;
            case VK.DOWN: MoveBy(0, step); break;
            case VK.KEY_C when ctrl:
                _actions.Copy(_image);
                break;
            case VK.KEY_S when ctrl:
                _actions.Save(_image);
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

    private void MoveBy(int dx, int dy)
    {
        User32.GetWindowRect(Handle, out var wr);
        User32.SetWindowPos(Handle, 0, wr.Left + dx, wr.Top + dy, 0, 0, SWP.NOSIZE | SWP.NOZORDER | SWP.NOACTIVATE);
    }

    private void ZoomBy(double factor, POINT? screenAnchor) => SetZoom(_zoom * factor, screenAnchor);

    /// <summary>Cambia el zoom manteniendo fijo el punto bajo el cursor (o el centro).</summary>
    private void SetZoom(double zoom, POINT? screenAnchor)
    {
        zoom = Math.Clamp(zoom, MinZoom, MaxZoom);
        if (Math.Abs(zoom - 1) < 0.04) zoom = 1; // imán al 100 %
        User32.GetWindowRect(Handle, out var wr);
        var anchor = screenAnchor ?? new POINT(wr.Left + wr.Width / 2, wr.Top + wr.Height / 2);
        double fx = (anchor.X - wr.Left) / (double)Math.Max(1, wr.Width);
        double fy = (anchor.Y - wr.Top) / (double)Math.Max(1, wr.Height);
        _zoom = zoom;
        int w = Scaled(_image.Width), h = Scaled(_image.Height);
        User32.MoveWindow(Handle, anchor.X - (int)(fx * w), anchor.Y - (int)(fy * h), w, h, true);
        ShowLabel($"{_zoom * 100:0} %");
    }

    private void SetOpacity(int value)
    {
        _opacity = (byte)Math.Clamp(value, 40, 255);
        User32.SetLayeredWindowAttributes(Handle, 0, _opacity, 2);
        ShowLabel(Strings.PinOpacity((int)Math.Round(_opacity * 100 / 255.0)));
    }

    private void ShowLabel(string text)
    {
        _label = text;
        Invalidate();
        User32.SetTimer(Handle, TimerLabel, 1200, 0);
        Accessibility.Announce(Handle, text);
    }

    private void Paint(nint hdc, RECT rc)
    {
        using (var src = new MemoryDC(_dib.HBitmap, hdc))
        {
            Gdi32.SetStretchBltMode(hdc, _zoom < 1 ? GDI.HALFTONE : GDI.COLORONCOLOR);
            Gdi32.StretchBlt(hdc, 0, 0, rc.Width, rc.Height, src.Hdc, 0, 0, _image.Width, _image.Height, GDI.SRCCOPY);
        }
        GdiKit.Frame(hdc, rc, GdiKit.Colors.Accent);
        if (_label is { } label)
        {
            int edge = Px(6), width = GdiKit.MeasureWidth(hdc, label, _labelFont) + Px(16);
            var box = new RECT(edge, edge, edge + width, edge + Px(24));
            GdiKit.FillRound(hdc, box, Px(4), GdiKit.Colors.Label);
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
                case 1: _actions.Copy(_image); break;
                case 2: _actions.Save(_image); break;
                case 3: _actions.Edit(_image); break;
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
    }
}
