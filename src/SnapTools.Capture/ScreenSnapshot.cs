using SnapTools.Core.Diagnostics;
using SnapTools.Core.Geometry;
using SnapTools.Core.Imaging;
using SnapTools.Interop;

namespace SnapTools.Capture;

/// <summary>Imagen congelada de un monitor.</summary>
public sealed class MonitorCapture(MonitorInfo monitor, DibBitmap bitmap) : IDisposable
{
    public MonitorInfo Monitor { get; } = monitor;
    public DibBitmap Bitmap { get; } = bitmap;
    public void Dispose() => Bitmap.Dispose();
}

/// <summary>
/// Estado congelado del escritorio en el instante del atajo: imagen de cada monitor y
/// lista de ventanas en orden Z. El overlay trabaja siempre sobre este snapshot.
/// </summary>
public sealed class ScreenSnapshot : IDisposable
{
    public IReadOnlyList<MonitorCapture> Monitors { get; }
    public IReadOnlyList<WindowInfo> Windows { get; }
    public PixelRect VirtualBounds { get; }
    public DateTime Timestamp { get; } = DateTime.Now;

    public ScreenSnapshot(IReadOnlyList<MonitorCapture> monitors, IReadOnlyList<WindowInfo> windows)
    {
        Monitors = monitors;
        Windows = windows;
        VirtualBounds = Capture.Monitors.VirtualScreen(monitors.Select(m => m.Monitor).ToList());
    }

    /// <summary>Ventana visible más alta bajo el punto, ignorando el fondo de escritorio.</summary>
    public WindowInfo? WindowAt(PixelPoint p)
    {
        foreach (var w in Windows)
        {
            if (w.IsMinimized || !w.Bounds.Contains(p)) continue;
            return WindowEnumerator.IsDesktopBackground(w) ? null : w;
        }
        return null;
    }

    /// <summary>
    /// Si otra aplicación tapaba parte de la ventana. Lo que abre ella misma, como un menú, no cuenta: se quiere en la captura.
    /// </summary>
    public bool IsCovered(WindowInfo window)
    {
        foreach (var w in Windows)
        {
            if (w.Handle == window.Handle) return false; // las siguientes están debajo
            if (!w.IsMinimized && w.ProcessId != window.ProcessId && w.Bounds.IntersectsWith(window.Bounds)) return true;
        }
        return false;
    }

    /// <summary>
    /// El monitor de ese punto o, en los huecos que dejan los de distinto tamaño, el más cercano: ahí puede caer la
    /// esquina de una selección que cruza varios.
    /// </summary>
    // Se llama decenas de veces por cada movimiento del ratón en el overlay: bucle sin asignaciones.
    public MonitorCapture MonitorAt(PixelPoint p)
    {
        int nearest = 0;
        long distance = long.MaxValue;
        for (int i = 0; i < Monitors.Count; i++)
        {
            var b = Monitors[i].Monitor.Bounds;
            if (b.Contains(p)) return Monitors[i];
            long dx = p.X - Math.Clamp(p.X, b.Left, b.Right - 1), dy = p.Y - Math.Clamp(p.Y, b.Top, b.Bottom - 1);
            long d = dx * dx + dy * dy;
            if (d < distance) (nearest, distance) = (i, d);
        }
        return Monitors[nearest];
    }

    /// <summary>Lee el color de un píxel del escritorio congelado (BGRA). El alfa no vale: BitBlt no lo rellena.</summary>
    public unsafe uint PixelAt(PixelPoint p)
    {
        var m = MonitorAt(p);
        int x = Math.Clamp(p.X - m.Monitor.Bounds.X, 0, m.Bitmap.Width - 1);
        int y = Math.Clamp(p.Y - m.Monitor.Bounds.Y, 0, m.Bitmap.Height - 1);
        return m.Bitmap.Pixels[y * m.Bitmap.Width + x];
    }

    /// <summary>
    /// Extrae una región en coordenadas del escritorio virtual, aunque cruce varios monitores.
    /// Las zonas sin monitor (disposiciones irregulares) quedan transparentes.
    /// </summary>
    public unsafe PixelBuffer Extract(PixelRect virtualRegion)
    {
        var region = virtualRegion.Intersect(VirtualBounds);
        if (region.IsEmpty) throw new ArgumentException("La región está fuera de los monitores.", nameof(virtualRegion));

        // Si cruza varios monitores, los DPI son los del primero.
        var source = Monitors.FirstOrDefault(m => m.Monitor.Bounds.Contains(region)) ?? Monitors[0];
        var result = new PixelBuffer(region.Width, region.Height) { SourceDpi = source.Monitor.Dpi };
        fixed (byte* dst = result.Data)
        {
            foreach (var m in Monitors)
            {
                var part = m.Monitor.Bounds.Intersect(region);
                if (part.IsEmpty) continue;
                int rowBytes = part.Width * 4;
                for (int y = 0; y < part.Height; y++)
                {
                    int srcX = part.X - m.Monitor.Bounds.X, srcY = part.Y - m.Monitor.Bounds.Y + y;
                    int dstX = part.X - region.X, dstY = part.Y - region.Y + y;
                    byte* row = dst + (dstY * region.Width + dstX) * 4;
                    Buffer.MemoryCopy(m.Bitmap.Bits + (srcY * m.Bitmap.Width + srcX) * 4, row, rowBytes, rowBytes);
                    DibBitmap.MakeOpaque(new Span<uint>(row, part.Width)); // BitBlt no rellena el alfa
                }
            }
        }
        return result;
    }

    public void Dispose()
    {
        foreach (var m in Monitors) m.Dispose();
    }
}

public static class ScreenCapturer
{
    /// <summary>
    /// Captura todos los monitores con BitBlt. <paramref name="captureBlt"/> incluye
    /// ventanas por capas antiguas pero puede ser más lento: se mide en el spike.
    /// </summary>
    public static ScreenSnapshot CaptureAll(bool captureBlt = false, bool includeWindows = true, bool includeCursor = false)
    {
        var timer = PerfTimer.Start();
        var monitors = Capture.Monitors.GetAll();
        var windows = includeWindows ? WindowEnumerator.Snapshot() : [];
        double tWindows = timer.ElapsedMs;

        var captures = new List<MonitorCapture>(monitors.Count);
        var screenDc = User32.GetDC(0);
        try
        {
            foreach (var m in monitors)
            {
                var dib = DibBitmap.Create(m.Bounds.Width, m.Bounds.Height);
                captures.Add(new MonitorCapture(m, dib));
                using var mem = new MemoryDC(dib.HBitmap, screenDc);
                Gdi32.BitBlt(mem.Hdc, 0, 0, m.Bounds.Width, m.Bounds.Height, screenDc, m.Bounds.X, m.Bounds.Y,
                    GDI.SRCCOPY | (captureBlt ? GDI.CAPTUREBLT : 0));
                if (includeCursor) DrawCursor(mem.Hdc, m.Bounds);
            }
            Gdi32.GdiFlush();
        }
        catch
        {
            foreach (var c in captures) c.Dispose(); // sin memoria para un monitor: se sueltan los anteriores
            throw;
        }
        finally
        {
            User32.ReleaseDC(0, screenDc);
        }

        Log.Debug($"CaptureAll: {monitors.Count} monitores, ventanas {tWindows:F1} ms, total {timer.ElapsedMs:F1} ms");
        return new ScreenSnapshot(captures, windows);
    }

    /// <summary>Pinta el puntero del ratón en su posición; BitBlt no lo incluye.</summary>
    private static unsafe void DrawCursor(nint hdc, PixelRect monitor)
    {
        var info = new CURSORINFO { cbSize = (uint)sizeof(CURSORINFO) };
        if (!User32.GetCursorInfo(&info) || (info.flags & 1 /* CURSOR_SHOWING */) == 0 || info.hCursor == 0) return;
        if (!monitor.Contains(new PixelPoint(info.ptScreenPos.X, info.ptScreenPos.Y))) return;
        int hx = 0, hy = 0;
        if (User32.GetIconInfo(info.hCursor, out var icon))
        {
            hx = icon.xHotspot;
            hy = icon.yHotspot;
            if (icon.hbmMask != 0) Gdi32.DeleteObject(icon.hbmMask);
            if (icon.hbmColor != 0) Gdi32.DeleteObject(icon.hbmColor);
        }
        User32.DrawIconEx(hdc, info.ptScreenPos.X - hx - monitor.X, info.ptScreenPos.Y - hy - monitor.Y, info.hCursor, 0, 0, 0, 0, 3 /* DI_NORMAL */);
    }
}
