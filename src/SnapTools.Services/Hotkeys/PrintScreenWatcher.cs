using Microsoft.Win32;
using SnapTools.Interop;

namespace SnapTools.Services.Hotkeys;

/// <summary>
/// Avisa cuando se cambia en Windows la opción de Impr Pant. Quien registró la tecla mientras era de la Herramienta
/// Recortes no la recibe al desactivar la opción: tiene que volver a registrarla.
/// </summary>
public sealed class PrintScreenWatcher : IDisposable
{
    private readonly RegistryKey? _key;
    private readonly AutoResetEvent _changed = new(false);
    private readonly RegisteredWaitHandle? _wait;
    private readonly Action _onChanged;
    private object? _last;

    /// <param name="onChanged">Se llama en un hilo del grupo.</param>
    public PrintScreenWatcher(Action onChanged) : this(PrintScreenKey.KeyPath, onChanged) { }

    internal PrintScreenWatcher(string keyPath, Action onChanged)
    {
        _onChanged = onChanged;
        _key = Registry.CurrentUser.OpenSubKey(keyPath);
        if (_key is null || !Listen()) return;
        _last = _key.GetValue(PrintScreenKey.ValueName);
        _wait = ThreadPool.RegisterWaitForSingleObject(_changed, (_, _) => OnKeyChanged(), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    private bool Listen() => Advapi32.RegNotifyChangeKeyValue(_key!.Handle, false,
        Advapi32.NotifyLastSet | Advapi32.NotifyThreadAgnostic, _changed.SafeWaitHandle, true) == 0;

    private void OnKeyChanged()
    {
        try
        {
            Listen(); // cada aviso vale para un solo cambio; antes de leer, para no perder el siguiente
            var value = _key!.GetValue(PrintScreenKey.ValueName);
            if (Equals(value, _last)) return; // la clave guarda también otros ajustes del teclado
            _last = value;
            _onChanged();
        }
        catch (ObjectDisposedException)
        {
            // SnapTools se está cerrando.
        }
    }

    public void Dispose()
    {
        _wait?.Unregister(null);
        _key?.Dispose();
        _changed.Dispose();
    }
}
