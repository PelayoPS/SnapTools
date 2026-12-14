using SnapTools.Capture;
using SnapTools.Core.Diagnostics;

namespace SnapTools.Overlay;

/// <summary>
/// Controlador del overlay: crea una ventana por monitor sobre un <see cref="ScreenSnapshot"/>
/// y mide el tiempo desde el atajo hasta que todos los monitores han pintado su primer frame.
/// </summary>
public sealed class SelectionOverlay : IDisposable
{
    private readonly List<FrozenMonitorWindow> _windows = [];
    private PerfTimer _sinceHotkey;
    private int _pendingFirstPaint;

    /// <summary>Se invoca con los milisegundos desde el atajo hasta el primer frame completo.</summary>
    public event Action<double>? FirstFrameShown;

    public event Action? Closed;

    public bool IsOpen => _windows.Count > 0;

    public void Show(ScreenSnapshot snapshot, PerfTimer sinceHotkey)
    {
        if (IsOpen) return;
        _sinceHotkey = sinceHotkey;
        var cursor = Monitors.CursorPosition();
        _pendingFirstPaint = snapshot.Monitors.Count;
        foreach (var m in snapshot.Monitors)
        {
            _windows.Add(new FrozenMonitorWindow(m, OnFirstPaint, Close));
        }
        // Primero el monitor del cursor (activo, recibe teclado); luego el resto sin activar.
        foreach (var w in _windows.OrderByDescending(w => w.Monitor.Bounds.Contains(cursor)))
        {
            w.ShowAndPaint(activate: w.Monitor.Bounds.Contains(cursor));
        }
    }

    private void OnFirstPaint(FrozenMonitorWindow _)
    {
        if (--_pendingFirstPaint == 0)
        {
            var ms = _sinceHotkey.ElapsedMs;
            Log.Info($"Overlay: primer frame en todos los monitores en {ms:F1} ms");
            FirstFrameShown?.Invoke(ms);
        }
    }

    public void Close()
    {
        if (!IsOpen) return;
        foreach (var w in _windows) w.Dispose();
        _windows.Clear();
        Closed?.Invoke();
    }

    public void Dispose() => Close();
}
