using System.Diagnostics;
using System.Runtime.InteropServices;
using SnapTools.Core.Diagnostics;
using SnapTools.Interop;

namespace SnapTools.Services.Hotkeys;

/// <summary>
/// Atajos globales con RegisterHotKey sobre una ventana "message-only" (QOL-02).
/// No usa hooks de teclado de bajo nivel (riesgo de antivirus, R-09).
/// </summary>
public sealed class HotkeyService : NativeWindow
{
    private readonly HashSet<int> _registered = [];

    /// <summary>Id del atajo y marca de tiempo (Stopwatch) del instante en que llegó.</summary>
    public event Action<int, long>? HotkeyPressed;

    public HotkeyService()
    {
        CreateHandle("SnapTools.Hotkeys", 0, 0, 0, 0, 0, 0, HWND_.MESSAGE, cursorId: 0);
    }

    /// <summary>Registra un atajo. Devuelve false si otra aplicación ya lo usa.</summary>
    public bool Register(int id, uint modifiers, uint virtualKey)
    {
        Unregister(id);
        if (User32.RegisterHotKey(Handle, id, modifiers | MOD.NOREPEAT, virtualKey))
        {
            _registered.Add(id);
            return true;
        }
        Log.Warn($"No se pudo registrar el atajo {id} (mod 0x{modifiers:X}, vk 0x{virtualKey:X}): error {Marshal.GetLastPInvokeError()}");
        return false;
    }

    public void Unregister(int id)
    {
        if (_registered.Remove(id)) User32.UnregisterHotKey(Handle, id);
    }

    public void UnregisterAll()
    {
        foreach (var id in _registered) User32.UnregisterHotKey(Handle, id);
        _registered.Clear();
    }

    protected override nint WndProc(uint msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == WM.HOTKEY)
        {
            long ts = Stopwatch.GetTimestamp();
            handled = true;
            HotkeyPressed?.Invoke((int)wParam, ts);
        }
        return 0;
    }

    public override void Dispose()
    {
        if (IsCreated) UnregisterAll();
        base.Dispose();
    }
}
