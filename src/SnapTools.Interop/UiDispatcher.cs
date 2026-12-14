using System.Collections.Concurrent;
using SnapTools.Core.Diagnostics;

namespace SnapTools.Interop;

/// <summary>
/// Ejecuta acciones en el hilo de la interfaz del proceso residente (que no tiene WinUI).
/// Cualquier hilo puede llamar a <see cref="Post"/>; la acción se ejecuta en el bucle de mensajes.
/// </summary>
public sealed class UiDispatcher : NativeWindow
{
    private const uint WM_INVOKE = WM.APP + 0x20;
    private readonly ConcurrentQueue<Action> _queue = new();
    private readonly int _threadId;

    public static UiDispatcher? Current { get; private set; }

    public UiDispatcher()
    {
        _threadId = Environment.CurrentManagedThreadId;
        CreateHandle("SnapTools.Dispatcher", 0, 0, 0, 0, 0, 0, HWND_.MESSAGE, cursorId: 0);
        Current = this;
    }

    public bool CheckAccess() => Environment.CurrentManagedThreadId == _threadId;

    public void Post(Action action)
    {
        _queue.Enqueue(action);
        User32.PostMessageW(Handle, WM_INVOKE, 0, 0);
    }

    protected override nint WndProc(uint msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg != WM_INVOKE) return 0;
        handled = true;
        while (_queue.TryDequeue(out var action))
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                Log.Error("Excepción en una acción del dispatcher", ex);
            }
        }
        return 0;
    }
}

/// <summary>Contexto de sincronización: las continuaciones de await vuelven al hilo de la UI.</summary>
public sealed class Win32SynchronizationContext(UiDispatcher dispatcher) : SynchronizationContext
{
    public override void Post(SendOrPostCallback d, object? state) => dispatcher.Post(() => d(state));

    public override void Send(SendOrPostCallback d, object? state)
    {
        if (dispatcher.CheckAccess())
        {
            d(state);
            return;
        }
        using var done = new ManualResetEventSlim();
        dispatcher.Post(() =>
        {
            try { d(state); }
            finally { done.Set(); }
        });
        done.Wait();
    }

    public override SynchronizationContext CreateCopy() => this;
}

/// <summary>Bucle de mensajes Win32 del proceso residente.</summary>
public static class MessageLoop
{
    public static void Run()
    {
        while (User32.GetMessageW(out var msg, 0, 0, 0) > 0)
        {
            User32.TranslateMessage(msg);
            User32.DispatchMessageW(msg);
        }
    }

    public static void Quit() => User32.PostQuitMessage(0);
}
