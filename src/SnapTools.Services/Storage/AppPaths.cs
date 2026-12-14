namespace SnapTools.Services.Storage;

/// <summary>
/// Rutas de datos. En modo portable (QOL-15: existe "portable.flag" junto al .exe) todo se
/// guarda en la carpeta "Data" del programa; si no, en %APPDATA% y %LOCALAPPDATA%.
/// </summary>
public static class AppPaths
{
    public static string ExecutableDirectory { get; } = AppContext.BaseDirectory;

    public static bool IsPortable { get; } = File.Exists(Path.Combine(ExecutableDirectory, "portable.flag"));

    private static string PortableRoot => Path.Combine(ExecutableDirectory, "Data");

    /// <summary>Configuración e historial (itinerante).</summary>
    public static string DataDirectory { get; } = IsPortable
        ? PortableRoot
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SnapTools");

    /// <summary>Logs y temporales (local a la máquina).</summary>
    public static string LocalDirectory { get; } = IsPortable
        ? PortableRoot
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SnapTools");

    public static string SettingsFile => Path.Combine(DataDirectory, "settings.json");
    public static string LogDirectory => Path.Combine(LocalDirectory, "logs");
    public static string TempDirectory => Path.Combine(LocalDirectory, "temp");

    public static string DefaultSaveFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "SnapTools");

    public static string ExecutablePath => Environment.ProcessPath ?? Path.Combine(ExecutableDirectory, "SnapTools.exe");
}
