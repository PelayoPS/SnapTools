using System.Runtime.InteropServices;
using SnapTools.Core.Geometry;
using SnapTools.Interop;

namespace SnapTools.Capture;

/// <summary>Monitor físico. Todas las coordenadas en píxeles físicos del escritorio virtual.</summary>
public sealed record MonitorInfo(
    nint Handle,
    PixelRect Bounds,
    PixelRect WorkArea,
    bool IsPrimary,
    uint Dpi)
{
    public double Scale => Dpi / 96.0;
}

public static unsafe class Monitors
{
    private const uint MONITORINFOF_PRIMARY = 1;
    private const uint MONITOR_DEFAULTTONEAREST = 2;

    public static IReadOnlyList<MonitorInfo> GetAll()
    {
        var list = new List<MonitorInfo>();
        var handle = GCHandle.Alloc(list);
        try
        {
            User32.EnumDisplayMonitors(0, null, &EnumCallback, GCHandle.ToIntPtr(handle));
        }
        finally
        {
            handle.Free();
        }
        return list;
    }

    /// <summary>Rectángulo que contiene a todos los monitores (puede empezar en negativo).</summary>
    public static PixelRect VirtualScreen(IReadOnlyList<MonitorInfo> monitors)
    {
        var r = PixelRect.Empty;
        foreach (var m in monitors) r = r.Union(m.Bounds);
        return r;
    }

    public static MonitorInfo FromPoint(IReadOnlyList<MonitorInfo> monitors, PixelPoint p)
    {
        foreach (var m in monitors)
        {
            if (m.Bounds.Contains(p)) return m;
        }
        var handle = User32.MonitorFromPoint(new POINT(p.X, p.Y), MONITOR_DEFAULTTONEAREST);
        return monitors.FirstOrDefault(m => m.Handle == handle) ?? monitors[0];
    }

    /// <summary>Monitor en el que está el ratón.</summary>
    public static MonitorInfo AtCursor() => FromPoint(GetAll(), CursorPosition());

    public static PixelPoint CursorPosition()
    {
        User32.GetCursorPos(out var pt);
        return pt.ToPixelPoint();
    }

    [UnmanagedCallersOnly]
    private static int EnumCallback(nint monitor, nint hdc, RECT* rect, nint data)
    {
        var list = (List<MonitorInfo>)GCHandle.FromIntPtr(data).Target!;
        var mi = new MONITORINFOEXW { cbSize = (uint)sizeof(MONITORINFOEXW) };
        if (User32.GetMonitorInfoW(monitor, &mi) == 0) return 1;
        uint dpi = Shcore.GetDpiForMonitor(monitor, 0 /* MDT_EFFECTIVE_DPI */, out var dx, out _) == 0 ? dx : 96;
        list.Add(new MonitorInfo(monitor, mi.rcMonitor.ToPixelRect(), mi.rcWork.ToPixelRect(),
            (mi.dwFlags & MONITORINFOF_PRIMARY) != 0, dpi));
        return 1;
    }
}
