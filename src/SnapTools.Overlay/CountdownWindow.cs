using SnapTools.Capture;
using SnapTools.Core.Localization;
using SnapTools.Interop;

namespace SnapTools.Overlay;

/// <summary>
/// Cuenta atrás del temporizador (CAP-08). No se activa ni roba el foco, para que los menús
/// desplegables que el usuario abra durante la cuenta atrás sigan abiertos, y queda excluida
/// de la captura (WDA_EXCLUDEFROMCAPTURE).
/// </summary>
public sealed unsafe class CountdownWindow : NativeWindow
{
    private readonly Action _onElapsed;
    private readonly nint _font;
    private readonly nint _bgBrush;
    private readonly nint _accentBrush;
    private int _remaining;

    public CountdownWindow(int seconds, Action onElapsed)
    {
        GdiKit.RefreshColors();
        _remaining = seconds;
        _onElapsed = onElapsed;

        var monitor = Monitors.FromPoint(Monitors.GetAll(), Monitors.CursorPosition());
        double s = monitor.Scale;
        int size = (int)(120 * s);
        _font = Gdi32.CreateFontW(-(int)(72 * s), 0, 0, 0, GDI.FW_SEMIBOLD, 0, 0, 0, 1, 0, 0, GDI.CLEARTYPE_QUALITY, 0, "Segoe UI");
        _bgBrush = Gdi32.CreateSolidBrush(GdiKit.Colors.Label);
        _accentBrush = Gdi32.CreateSolidBrush(GdiKit.Colors.Accent);

        var b = monitor.Bounds;
        CreateHandle("SnapTools.Countdown", WS_EX.TOPMOST | WS_EX.TOOLWINDOW | WS_EX.NOACTIVATE | WS_EX.TRANSPARENT | WS_EX.LAYERED,
            WS.POPUP, b.X + (b.Width - size) / 2, b.Y + (b.Height - size) / 2, size, size);
        // Capa semitransparente (85 %) para no tapar del todo lo que hay detrás.
        User32.SetLayeredWindowAttributes(Handle, 0, 217, 2 /* LWA_ALPHA */);
        User32.SetWindowDisplayAffinity(Handle, WDA.EXCLUDEFROMCAPTURE);
        SetAccessibleName(Strings.CountdownName);
        User32.ShowWindow(Handle, SW.SHOWNA);
        User32.SetTimer(Handle, 1, 1000, 0);
        Accessibility.Announce(Handle, Strings.CaptureWithTimer(seconds));
    }

    protected override nint WndProc(uint msg, nint wParam, nint lParam, ref bool handled)
    {
        switch (msg)
        {
            case WM.TIMER:
                handled = true;
                if (--_remaining <= 0)
                {
                    User32.KillTimer(Handle, 1);
                    Dispose();
                    _onElapsed();
                }
                else
                {
                    Invalidate();
                }
                return 0;
            case WM.PAINT:
                handled = true;
                PAINTSTRUCT ps;
                var hdc = User32.BeginPaint(Handle, &ps);
                User32.GetClientRect(Handle, out var rc);
                User32.FillRect(hdc, &rc, _bgBrush);
                var border = rc;
                for (int i = 0; i < 3; i++)
                {
                    User32.FrameRect(hdc, &border, _accentBrush);
                    border = new RECT(border.Left + 1, border.Top + 1, border.Right - 1, border.Bottom - 1);
                }
                var old = Gdi32.SelectObject(hdc, _font);
                Gdi32.SetBkMode(hdc, GDI.TRANSPARENT);
                Gdi32.SetTextColor(hdc, GdiKit.Colors.Text);
                var text = _remaining.ToString(System.Globalization.CultureInfo.InvariantCulture);
                User32.DrawTextW(hdc, text, text.Length, &rc, GDI.DT_CENTER | GDI.DT_VCENTER | GDI.DT_SINGLELINE);
                Gdi32.SelectObject(hdc, old);
                User32.EndPaint(Handle, &ps);
                return 0;
        }
        return 0;
    }

    protected override void OnDestroyed()
    {
        Gdi32.DeleteObject(_font);
        Gdi32.DeleteObject(_bgBrush);
        Gdi32.DeleteObject(_accentBrush);
    }
}
