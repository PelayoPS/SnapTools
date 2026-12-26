using SnapTools.Interop;

namespace SnapTools.Services.Storage;

/// <summary>
/// Rutas de datos según cómo se distribuye la app:
/// <list type="bullet">
/// <item><b>Portable</b> (existe "portable.flag" junto al .exe): todo dentro de la carpeta del programa.</item>
/// <item><b>MSIX</b>: la carpeta LocalState del paquete, que Windows no virtualiza y borra al desinstalar.</item>
/// <item><b>Normal</b>: %APPDATA% y %LOCALAPPDATA%.</item>
/// </list>
/// </summary>
public static class AppPaths
{
    public static string ExecutableDirectory { get; } = AppContext.BaseDirectory;

    private static readonly string s_portableRoot = Path.Combine(ExecutableDirectory, "Data");
    private static readonly bool s_portableFlag = File.Exists(Path.Combine(ExecutableDirectory, "portable.flag"));

    /// <summary>La app se ejecuta desde un paquete MSIX (con identidad).</summary>
    public static bool IsPackaged { get; } = AppPackage.FamilyName is not null;

    /// <summary>Modo portable activo: hay "portable.flag" y se puede escribir en la carpeta.</summary>
    public static bool IsPortable { get; } = !IsPackaged && s_portableFlag && IsWritable(s_portableRoot);

    /// <summary>Se pidió el modo portable, pero la carpeta es de solo lectura (p. ej. Archivos de programa).</summary>
    public static bool IsPortableFolderReadOnly => s_portableFlag && !IsPackaged && !IsPortable;

    /// <summary>Configuración (itinerante en la instalación normal).</summary>
    public static string DataDirectory { get; } = Root(Environment.SpecialFolder.ApplicationData);

    /// <summary>Historial, recuperación, logs y temporales (local a la máquina).</summary>
    public static string LocalDirectory { get; } = Root(Environment.SpecialFolder.LocalApplicationData);

    public static string SettingsFile => Path.Combine(DataDirectory, "settings.json");

    // packaging/installer.iss borra estas carpetas al desinstalar: si cambia alguna, hay que cambiarla también allí.
    public static string HistoryDirectory => Path.Combine(LocalDirectory, "history");
    public static string RecoveryDirectory => Path.Combine(LocalDirectory, "recovery");
    public static string UpdatesDirectory => Path.Combine(LocalDirectory, "updates");
    public static string LogDirectory => Path.Combine(LocalDirectory, "logs");
    public static string TempDirectory => Path.Combine(LocalDirectory, "temp");

    /// <summary>Imágenes\SnapTools; en modo portable, "Captures" dentro de la carpeta del programa.</summary>
    public static string DefaultSaveFolder => IsPortable
        ? Path.Combine(ExecutableDirectory, "Captures")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "SnapTools");

    public static string ExecutablePath => Environment.ProcessPath ?? Path.Combine(ExecutableDirectory, "SnapTools.exe");

    /// <summary>Ruta absoluta de una carpeta guardada en la configuración (las relativas parten del programa).</summary>
    public static string Resolve(string folder) => Path.GetFullPath(folder, ExecutableDirectory);

    /// <summary>
    /// Forma en que se guarda una carpeta elegida por el usuario. En modo portable, si está dentro de
    /// la carpeta del programa se guarda relativa: una memoria USB cambia de letra en cada equipo.
    /// </summary>
    public static string ToStored(string folder) => IsPortable ? MakePortable(folder, ExecutableDirectory) : folder;

    internal static string MakePortable(string folder, string programDirectory)
    {
        var relative = Path.GetRelativePath(programDirectory, folder);
        bool outside = Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
        return outside ? folder : relative;
    }

    private static string Root(Environment.SpecialFolder folder)
    {
        if (IsPortable) return s_portableRoot;
        if (AppPackage.FamilyName is { } family)
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages", family, "LocalState");
        }
        return Path.Combine(Environment.GetFolderPath(folder), "SnapTools");
    }

    internal static bool IsWritable(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            using var probe = new FileStream(Path.Combine(directory, $".write-{Environment.ProcessId}"),
                FileMode.Create, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
