using System.Text.Json;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.Settings;

namespace SnapTools.Services.Settings;

/// <summary>
/// Carga y guarda settings.json (JSON con source generators). Escritura atómica
/// (temporal + rename) y recarga en caliente cuando el usuario edita el archivo a mano.
/// El residente, los editores y la ventana de configuración comparten el archivo: cada cambio se
/// aplica sobre lo último que haya guardado cualquiera de ellos.
/// </summary>
public sealed class SettingsService : IDisposable
{
    private readonly string _path;
    private readonly Action<Action> _dispatch;
    private FileSystemWatcher? _watcher;
    private Timer? _debounce;
    private string? _lastJson;

    public AppSettings Current { get; private set; } = new();

    /// <summary>Se lanza en el hilo de la UI tras un cambio propio o al recargar uno externo.</summary>
    public event Action<AppSettings>? Changed;

    /// <param name="dispatch">Ejecuta una acción en el hilo de la UI.</param>
    public SettingsService(string path, Action<Action> dispatch)
    {
        _path = path;
        _dispatch = dispatch;
    }

    /// <summary>Copia de un settings.json que no se pudo leer, para que el usuario no pierda lo que escribió.</summary>
    public string InvalidCopyPath => Path.ChangeExtension(_path, ".invalid.json");

    public AppSettings Load()
    {
        using var turn = new FileTurn();
        Current = ReadFile(out bool replaceable) ?? new AppSettings();
        // Primer arranque (o archivo roto, ya copiado aparte): se crea con los valores por defecto.
        if (_lastJson is null && replaceable) Save();
        return Current;
    }

    /// <summary>Cambia la configuración y la guarda, sin pisar lo que otro proceso haya guardado mientras tanto.</summary>
    public void Update(Action<AppSettings> change)
    {
        using (new FileTurn())
        {
            Current = ReadFile(out _) ?? Current;
            change(Current);
            Save();
        }
        Changed?.Invoke(Current);
    }

    /// <summary>Como <see cref="Update"/>, para las ventanas: si no se puede guardar, queda en el registro y se sigue.</summary>
    /// <param name="source">Quién lo cambia, para el registro.</param>
    public void TryUpdate(Action<AppSettings> change, string source)
    {
        try
        {
            Update(change);
        }
        catch (Exception ex)
        {
            Log.Error($"{source}: no se pudo guardar", ex);
        }
    }

    private void Save()
    {
        var json = JsonSerializer.Serialize(Current.Normalize(), SettingsJsonContext.Default.AppSettings);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temp = _path + ".tmp";
        File.WriteAllText(temp, json);
        Replace(temp, _path);
        _lastJson = json;
    }

    /// <summary>Otro proceso (o un antivirus) puede tener el archivo abierto un instante: se reintenta.</summary>
    private static void Replace(string temp, string path)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(temp, path, overwrite: true);
                return;
            }
            catch (Exception ex) when (attempt < 6 && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(15 * attempt);
            }
        }
    }

    public void WatchForExternalChanges()
    {
        _watcher = new FileSystemWatcher(Path.GetDirectoryName(_path)!, Path.GetFileName(_path))
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
        };
        _watcher.Changed += (_, _) => Debounce();
        _watcher.Created += (_, _) => Debounce();
        _watcher.Renamed += (_, _) => Debounce();
        _watcher.EnableRaisingEvents = true;
    }

    // Los editores guardan en varios pasos: esperamos a que el archivo se estabilice.
    private void Debounce()
    {
        _debounce?.Dispose();
        _debounce = new Timer(_ => _dispatch(ReloadIfChanged), null, 300, Timeout.Infinite);
    }

    private void ReloadIfChanged()
    {
        string? json;
        try
        {
            json = File.ReadAllText(_path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return;
        }
        if (json == _lastJson) return; // es nuestra propia escritura

        var loaded = Parse(json);
        if (loaded is null) return;
        _lastJson = json;
        Current = loaded;
        Log.Info("Configuración recargada desde el archivo.");
        Changed?.Invoke(Current);
    }

    /// <param name="replaceable">
    /// Se puede escribir encima: no existe, es válido o estaba roto y se ha guardado una copia. Es
    /// false si no se pudo leer (p. ej. bloqueado): sobrescribirlo perdería la configuración.
    /// </param>
    private AppSettings? ReadFile(out bool replaceable)
    {
        replaceable = true;
        try
        {
            if (!File.Exists(_path)) return null;
            var json = File.ReadAllText(_path);
            if (json == _lastJson) return Current;
            var settings = Parse(json);
            if (settings is not null) _lastJson = json;
            else File.Copy(_path, InvalidCopyPath, overwrite: true);
            return settings;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"No se pudo leer la configuración: {ex.Message}");
            replaceable = false;
            return null;
        }
    }

    private static AppSettings? Parse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize(json, SettingsJsonContext.Default.AppSettings)?.Normalize();
        }
        catch (JsonException ex)
        {
            // Un JSON roto no debe tumbar la app: se mantienen los valores anteriores.
            Log.Warn($"settings.json no es válido (línea {ex.LineNumber}): se ignora el cambio.");
            return null;
        }
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        _debounce?.Dispose();
    }

    /// <summary>
    /// Turno para leer y escribir settings.json entre los procesos de SnapTools. Si no llega en dos
    /// segundos se sigue adelante: la escritura es atómica y lo peor es perder un cambio simultáneo.
    /// </summary>
    private sealed class FileTurn : IDisposable
    {
        private readonly Mutex _mutex = new(initiallyOwned: false, @"Local\SnapTools.SettingsFile");
        private readonly bool _owned;

        public FileTurn()
        {
            try
            {
                _owned = _mutex.WaitOne(TimeSpan.FromSeconds(2));
            }
            catch (AbandonedMutexException)
            {
                _owned = true; // el proceso que lo tenía se cerró sin soltarlo
            }
            if (!_owned) Log.Warn("settings.json: otro proceso no suelta el turno; se continúa sin él.");
        }

        public void Dispose()
        {
            if (_owned) _mutex.ReleaseMutex();
            _mutex.Dispose();
        }
    }
}
