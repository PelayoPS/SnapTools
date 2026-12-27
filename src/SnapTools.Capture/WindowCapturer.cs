using SnapTools.Core.Geometry;
using SnapTools.Core.Imaging;
using SnapTools.Core.Localization;
using SnapTools.Interop;

namespace SnapTools.Capture;

/// <summary>
/// Captura directa de una ventana con PrintWindow (PW_RENDERFULLCONTENT funciona con
/// contenido acelerado por GPU), aunque esté tapada por otras. Ni PrintWindow ni WGC
/// obtienen imagen de una ventana minimizada: se restaura sin activarla, se captura y se vuelve a
/// minimizar.
/// </summary>
public static class WindowCapturer
{
    public static async Task<PixelBuffer> CaptureWindowAsync(nint hwnd)
    {
        if (!User32.IsWindow(hwnd)) throw new InvalidOperationException(Strings.WindowGone);
        bool minimized = User32.IsIconic(hwnd);
        if (minimized)
        {
            User32.ShowWindow(hwnd, SW.SHOWNOACTIVATE);
            await Task.Delay(350); // la animación de restaurar y el primer repintado
        }
        try
        {
            return CaptureWithPrintWindow(hwnd);
        }
        finally
        {
            if (minimized) User32.ShowWindow(hwnd, SW.SHOWMINNOACTIVE);
        }
    }

    public static PixelBuffer CaptureWithPrintWindow(nint hwnd)
    {
        User32.GetWindowRect(hwnd, out var windowRect);
        var visible = WindowEnumerator.GetVisibleBounds(hwnd);
        int w = windowRect.Width, h = windowRect.Height;
        if (w <= 0 || h <= 0) throw new InvalidOperationException(Strings.WindowEmpty);

        using var dib = DibBitmap.Create(w, h);
        using (var mem = new MemoryDC(dib.HBitmap))
        {
            if (!User32.PrintWindow(hwnd, mem.Hdc, PW.RENDERFULLCONTENT))
            {
                throw new InvalidOperationException(Strings.WindowCaptureFailed);
            }
        }
        Gdi32.GdiFlush();
        dib.MakeOpaque();

        // Recorta el borde invisible: los límites visibles relativos al rectángulo de ventana.
        var crop = visible.Offset(-windowRect.Left, -windowRect.Top).Intersect(new PixelRect(0, 0, w, h));
        var image = dib.ToPixelBuffer(crop.IsEmpty ? new PixelRect(0, 0, w, h) : crop);
        return new PixelBuffer(image.Width, image.Height, image.Data) { SourceDpi = User32.GetDpiForWindow(hwnd) };
    }
}
