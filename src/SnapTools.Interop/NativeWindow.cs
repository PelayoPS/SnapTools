using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SnapTools.Core.Diagnostics;

namespace SnapTools.Interop;

/// <summary>
/// Ventana Win32 sin XAML. Las subclases sobrescriben <see cref="WndProc"/>.
/// Funciona sobre el bucle de mensajes que haya en el hilo (el de WinUI o uno propio),
/// porque los mensajes se despachan a través del procedimiento de ventana registrado.
/// </summary>
public abstract unsafe class NativeWindow : IDisposable
{
    private static readonly Dictionary<nint, NativeWindow> s_windows = [];
    private static readonly HashSet<string> s_registeredClasses = [];
    [ThreadStatic] private static NativeWindow? t_creating;

    public nint Handle { get; private set; }

    public bool IsCreated => Handle != 0;

    protected void CreateHandle(string className, uint exStyle, uint style,
        int x, int y, int width, int height, nint parent = 0, int cursorId = IDC.ARROW, uint classStyle = 0)
    {
        if (IsCreated) throw new InvalidOperationException("La ventana ya está creada.");
        var instance = Kernel32.GetModuleHandleW(null);
        EnsureClassRegistered(className, instance, cursorId, classStyle);
        t_creating = this;
        try
        {
            var hwnd = User32.CreateWindowExW(exStyle, className, null, style, x, y, width, height, parent, 0, instance, 0);
            if (hwnd == 0) throw new Win32Exception(Marshal.GetLastPInvokeError());
            Handle = hwnd;
        }
        finally
        {
            t_creating = null;
        }
    }

    private static void EnsureClassRegistered(string className, nint instance, int cursorId, uint classStyle)
    {
        if (!s_registeredClasses.Add(className)) return;
        fixed (char* name = className)
        {
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                style = classStyle,
                lpfnWndProc = &StaticWndProc,
                hInstance = instance,
                hCursor = cursorId == 0 ? 0 : User32.LoadCursorW(0, cursorId),
                lpszClassName = name,
            };
            if (User32.RegisterClassExW(&wc) == 0)
            {
                s_registeredClasses.Remove(className);
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }
        }
    }

    [UnmanagedCallersOnly]
    private static nint StaticWndProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        if (!s_windows.TryGetValue(hwnd, out var window) && t_creating is { } creating)
        {
            window = creating;
            window.Handle = hwnd;
            s_windows[hwnd] = window;
        }

        if (window is null) return User32.DefWindowProcW(hwnd, msg, wParam, lParam);

        nint result = 0;
        bool handled = false;
        try
        {
            result = window.WndProc(msg, wParam, lParam, ref handled);
        }
        catch (Exception ex)
        {
            // Una excepción que escape de un callback nativo cerraría el proceso.
            Log.Error($"Excepción en WndProc de {window.GetType().Name} (msg 0x{msg:X})", ex);
        }

        if (!handled) result = User32.DefWindowProcW(hwnd, msg, wParam, lParam);

        if (msg == WM.NCDESTROY)
        {
            s_windows.Remove(hwnd);
            window.Handle = 0;
            try { window.OnDestroyed(); }
            catch (Exception ex) { Log.Error("Excepción en OnDestroyed", ex); }
        }
        return result;
    }

    /// <summary>Nombre de la ventana para el lector de pantalla (no se ve: son ventanas sin barra de título).</summary>
    protected void SetAccessibleName(string name) => User32.SetWindowTextW(Handle, name);

    /// <summary>Procesa un mensaje. Poner <paramref name="handled"/> a true evita DefWindowProc.</summary>
    protected virtual nint WndProc(uint msg, nint wParam, nint lParam, ref bool handled) => 0;

    protected virtual void OnDestroyed() { }

    public void Invalidate() => User32.InvalidateRect(Handle, null, false);

    public void Invalidate(RECT rect) => User32.InvalidateRect(Handle, &rect, false);

    public virtual void Dispose()
    {
        if (IsCreated) User32.DestroyWindow(Handle);
        GC.SuppressFinalize(this);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static short LoWord(nint value) => (short)((long)value & 0xFFFF);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static short HiWord(nint value) => (short)(((long)value >> 16) & 0xFFFF);
}
