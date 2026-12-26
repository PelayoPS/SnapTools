using SnapTools.Capture;
using SnapTools.Core.Localization;
using SnapTools.Interop;

namespace SnapTools.Overlay;

/// <summary>
/// Cuenta atrás del temporizador. No se activa ni roba el foco, para que los menús
/// desplegables que el usuario abra durante la cuenta atrás sigan abiertos, y queda excluida
/// de la captura (WDA_EXCLUDEFROMCAPTURE).
/// </summary>
public sealed class CountdownWindow : NativeWindow
{
    private readonly Action _onElapsed;
    private readonly nint _font;
    private int _remaining;

    public CountdownWindow(int seconds, Action onElapsed)
    {
        GdiKit.RefreshColors();
        _remaining = seconds;
        _onElapsed = onElapsed;

        var monitor = Monitors.FromPoint(Monitors.GetAll(), Monitors.CursorPosition());
        double s = monitor.Scale;
        int size = (int)(120 * s);
        _font = GdiKit.Font(s, 72, bold: true);

        var b = monitor.Bounds;
        CreateHandle("SnapTools.Countdown", WS_EX.TOPMOST | WS_EX.TOOLWINDOW | WS_EX.NOACTIVATE | WS_EX.TRANSPARENT | WS_EX.LAYERED,
            WS.POPUP, b.X + (b.Width - size) / 2, b.Y + (b.Height - size) / 2, size, size);
        // Capa semitransparente (85 %) para no tapar del todo lo que hay detrás.
        User32.SetLayeredWindowAttributes(Handle, 0, 217, LWA.ALPHA);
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
                GdiKit.DoubleBuffered(Handle, Paint);
                return 0;
        }
        return 0;
    }

    private void Paint(nint hdc, RECT rc)
    {
        GdiKit.Fill(hdc, rc, GdiKit.Colors.Label);
        GdiKit.Frame(hdc, rc, GdiKit.Colors.Accent, width: 3);
        var text = _remaining.ToString(System.Globalization.CultureInfo.InvariantCulture);
        GdiKit.Text(hdc, text, rc, _font, GdiKit.Colors.Text, GDI.DT_CENTER | GDI.DT_VCENTER | GDI.DT_SINGLELINE);
    }

    protected override void OnDestroyed() => Gdi32.DeleteObject(_font);
}
