using SnapTools.Core.Geometry;
using SnapTools.Core.Imaging;
using SnapTools.Interop;

namespace SnapTools.Capture;

/// <summary>
/// Captura directa de una ventana con PrintWindow (PW_RENDERFULLCONTENT funciona con
/// contenido acelerado por GPU). Fallback de WGC para ventanas tapadas (CAP-07, fase 4).
/// </summary>
public static class WindowCapturer
{
    public static PixelBuffer CaptureWithPrintWindow(nint hwnd)
    {
        User32.GetWindowRect(hwnd, out var windowRect);
        var visible = WindowEnumerator.GetVisibleBounds(hwnd);
        int w = windowRect.Width, h = windowRect.Height;
        if (w <= 0 || h <= 0) throw new InvalidOperationException("La ventana no tiene tamaño.");

        using var dib = DibBitmap.Create(w, h);
        using (var mem = new MemoryDC(dib.HBitmap))
        {
            if (!User32.PrintWindow(hwnd, mem.Hdc, PW.RENDERFULLCONTENT))
            {
                throw new InvalidOperationException("PrintWindow falló.");
            }
        }
        Gdi32.GdiFlush();
        dib.MakeOpaque();

        // Recorta el borde invisible: los límites visibles relativos al rectángulo de ventana.
        var crop = visible.Offset(-windowRect.Left, -windowRect.Top).Intersect(new PixelRect(0, 0, w, h));
        return dib.ToPixelBuffer(crop.IsEmpty ? new PixelRect(0, 0, w, h) : crop);
    }
}
