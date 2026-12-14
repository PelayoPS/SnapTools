using System.Runtime.InteropServices;
using SnapTools.Core.Geometry;
using SnapTools.Interop;

namespace SnapTools.Capture;

/// <summary>Ventana de nivel superior capturable, con sus límites visibles reales.</summary>
public sealed record WindowInfo(nint Handle, string Title, string ClassName, uint ProcessId, PixelRect Bounds, bool IsMinimized);

/// <summary>
/// Enumera las ventanas visibles en orden Z (la primera es la de más arriba), filtrando
/// invisibles, "cloaked" (otro escritorio virtual, apps UWP suspendidas), de tamaño cero
/// y las propias de SnapTools. Usa DWMWA_EXTENDED_FRAME_BOUNDS para excluir el borde invisible.
/// </summary>
public static unsafe class WindowEnumerator
{
    private const long WS_EX_TRANSPARENT_LAYERED = 0x00000020 | 0x00080000;

    /// <summary>Clases del fondo de escritorio: al pasar por encima se usa el monitor completo.</summary>
    public static bool IsDesktopBackground(WindowInfo w) => w.ClassName is "Progman" or "WorkerW";

    public static string? GetProcessName(uint processId)
    {
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById((int)processId);
            return p.ProcessName;
        }
        catch (Exception)
        {
            return null; // proceso terminado o protegido
        }
    }

    public static IReadOnlyList<WindowInfo> Snapshot(bool includeMinimized = false)
    {
        var handles = new List<nint>(256);
        var gc = GCHandle.Alloc(handles);
        try
        {
            User32.EnumWindows(&Callback, GCHandle.ToIntPtr(gc));
        }
        finally
        {
            gc.Free();
        }

        uint ownPid = Kernel32.GetCurrentProcessId();
        var result = new List<WindowInfo>(handles.Count);
        foreach (var hwnd in handles)
        {
            if (!User32.IsWindowVisible(hwnd)) continue;
            User32.GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == ownPid) continue;
            if (IsCloaked(hwnd)) continue;
            bool minimized = User32.IsIconic(hwnd);
            if (minimized && !includeMinimized) continue;

            // Ventanas "atravesables" (superposiciones de GPU, efectos): no son un objetivo de captura.
            long exStyle = User32.GetWindowLongPtrW(hwnd, GWL.EXSTYLE);
            if ((exStyle & WS_EX_TRANSPARENT_LAYERED) == WS_EX_TRANSPARENT_LAYERED) continue;

            var bounds = GetVisibleBounds(hwnd);
            if (!minimized && (bounds.Width < 2 || bounds.Height < 2)) continue;

            var className = GetClassName(hwnd);
            // El escritorio y la barra de tareas se tratan como ventanas normales para el modo ventana;
            // "Progman"/"WorkerW" representan el fondo de escritorio.
            result.Add(new WindowInfo(hwnd, GetTitle(hwnd), className, pid, bounds, minimized));
        }
        return result;
    }

    /// <summary>Límites visibles sin la sombra/borde invisible de Windows 10/11.</summary>
    public static PixelRect GetVisibleBounds(nint hwnd)
    {
        RECT r;
        if (Dwmapi.DwmGetWindowAttribute(hwnd, DWMWA.EXTENDED_FRAME_BOUNDS, &r, (uint)sizeof(RECT)) == 0)
        {
            return r.ToPixelRect();
        }
        User32.GetWindowRect(hwnd, out r);
        return r.ToPixelRect();
    }

    public static bool IsCloaked(nint hwnd)
    {
        int cloaked = 0;
        return Dwmapi.DwmGetWindowAttribute(hwnd, DWMWA.CLOAKED, &cloaked, sizeof(int)) == 0 && cloaked != 0;
    }

    public static string GetTitle(nint hwnd)
    {
        int len = User32.GetWindowTextLengthW(hwnd);
        if (len <= 0) return string.Empty;
        var buffer = stackalloc char[Math.Min(len + 1, 512)];
        int n = User32.GetWindowTextW(hwnd, buffer, Math.Min(len + 1, 512));
        return new string(buffer, 0, n);
    }

    public static string GetClassName(nint hwnd)
    {
        var buffer = stackalloc char[256];
        int n = User32.GetClassNameW(hwnd, buffer, 256);
        return new string(buffer, 0, n);
    }

    [UnmanagedCallersOnly]
    private static int Callback(nint hwnd, nint data)
    {
        ((List<nint>)GCHandle.FromIntPtr(data).Target!).Add(hwnd);
        return 1;
    }
}
