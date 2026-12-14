using SnapTools.Capture;
using SnapTools.Interop;

namespace SnapTools.Overlay;

/// <summary>
/// Ventana de overlay de un monitor (ADR-001): muestra la imagen congelada oscurecida.
/// Versión del spike de la fase 0; la fase 1 añade selección, lupa y modos.
/// </summary>
internal sealed unsafe class FrozenMonitorWindow : NativeWindow
{
    private const string ClassName = "SnapTools.Overlay";

    private readonly MonitorCapture _capture;
    private readonly DibBitmap _dimmed;
    private readonly Action<FrozenMonitorWindow> _onFirstPaint;
    private readonly Action _onCancel;
    private bool _painted;

    public FrozenMonitorWindow(MonitorCapture capture, Action<FrozenMonitorWindow> onFirstPaint, Action onCancel)
    {
        _capture = capture;
        _onFirstPaint = onFirstPaint;
        _onCancel = onCancel;
        _dimmed = CreateDimmed(capture.Bitmap);

        var b = capture.Monitor.Bounds;
        CreateHandle(ClassName, WS_EX.TOPMOST | WS_EX.TOOLWINDOW, WS.POPUP, b.X, b.Y, b.Width, b.Height, cursorId: IDC.CROSS);
        // Las ventanas propias nunca aparecen en capturas (OVL-08).
        User32.SetWindowDisplayAffinity(Handle, WDA.EXCLUDEFROMCAPTURE);
    }

    public MonitorInfo Monitor => _capture.Monitor;

    public void ShowAndPaint(bool activate)
    {
        User32.ShowWindow(Handle, activate ? SW.SHOW : SW.SHOWNA);
        if (activate) User32.SetForegroundWindow(Handle);
        User32.UpdateWindow(Handle); // fuerza WM_PAINT síncrono para medir el primer frame
    }

    /// <summary>Oscurece al 50 % con un desplazamiento de bits (≈ 2-4 ms por monitor 4K).</summary>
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
        switch (msg)
        {
            case WM.ERASEBKGND:
                handled = true;
                return 1;
            case WM.PAINT:
                Paint();
                handled = true;
                return 0;
            case WM.KEYDOWN when wParam == VK.ESCAPE:
            case WM.RBUTTONUP:
                _onCancel();
                handled = true;
                return 0;
        }
        return 0;
    }

    private void Paint()
    {
        PAINTSTRUCT ps;
        var hdc = User32.BeginPaint(Handle, &ps);
        var r = ps.rcPaint;
        using (var mem = new MemoryDC(_dimmed.HBitmap, hdc))
        {
            Gdi32.BitBlt(hdc, r.Left, r.Top, r.Width, r.Height, mem.Hdc, r.Left, r.Top, GDI.SRCCOPY);
        }
        User32.EndPaint(Handle, &ps);
        if (!_painted)
        {
            _painted = true;
            _onFirstPaint(this);
        }
    }

    protected override void OnDestroyed() => _dimmed.Dispose();
}
