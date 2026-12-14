using System.Text.Json;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.Settings;

namespace SnapTools.Services.Settings;

/// <summary>
/// Carga y guarda settings.json (JSON con source generators, ADR-007). Escritura atómica
/// (temporal + rename) y recarga en caliente cuando el usuario edita el archivo a mano.
/// </summary>
public sealed class SettingsService : IDisposable
{
    private readonly string _path;
    private readonly Action<Action> _dispatch;
    private FileSystemWatcher? _watcher;
    private Timer? _debounce;
    private string? _lastJson;

    public AppSettings Current { get; private set; } = new();

    /// <summary>Se lanza en el hilo de la UI tras recargar cambios externos.</summary>
    public event Action<AppSettings>? Changed;

    /// <param name="dispatch">Ejecuta una acción en el hilo de la UI.</param>
    public SettingsService(string path, Action<Action> dispatch)
    {
        _path = path;
        _dispatch = dispatch;
    }

    public AppSettings Load()
    {
        Current = ReadFile() ?? new AppSettings();
        if (_lastJson is null) Save(); // primer arranque: crea el archivo con los valores por defecto
        return Current;
    }

    public void Save()
    {
        var json = JsonSerializer.Serialize(Current.Normalize(), SettingsJsonContext.Default.AppSettings);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temp = _path + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, _path, overwrite: true);
        _lastJson = json;
    }

    public void Update(Action<AppSettings> change)
    {
        change(Current);
        Save();
        Changed?.Invoke(Current);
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
        catch (IOException)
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

    private AppSettings? ReadFile()
    {
        try
        {
            if (!File.Exists(_path)) return null;
            var json = File.ReadAllText(_path);
            var settings = Parse(json);
            if (settings is not null) _lastJson = json;
            return settings;
        }
        catch (IOException ex)
        {
            Log.Warn($"No se pudo leer la configuración: {ex.Message}");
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
}
