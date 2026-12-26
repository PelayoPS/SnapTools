using System.Diagnostics;
using SnapTools.Core.Diagnostics;

namespace SnapTools.Services.Storage;

/// <summary>
/// Copias de recuperación del editor: cada proceso de editor guarda su documento en
/// <c>recovery\editor-PID.snapt</c> y lo borra al cerrarse bien. Si el archivo sigue ahí y su
/// proceso ya no existe, el editor se cerró de forma inesperada y se ofrece recuperarlo.
/// </summary>
public static class RecoveryStore
{
    /// <summary>Una copia ya recuperada se guarda unos días por si el segundo intento también acaba mal.</summary>
    private static readonly TimeSpan ClaimedLifetime = TimeSpan.FromDays(7);

    public static string Folder => AppPaths.RecoveryDirectory;

    private static string ClaimedFolder => Path.Combine(Folder, "claimed");

    public static string PathFor(int processId) => Path.Combine(Folder, $"editor-{processId}.snapt");

    /// <summary>Archivos huérfanos (su editor ya no está en marcha), del más reciente al más antiguo.</summary>
    public static List<string> FindOrphans()
    {
        var result = new List<(string Path, DateTime Time)>();
        if (!Directory.Exists(Folder)) return [];
        foreach (var file in Directory.EnumerateFiles(Folder, "editor-*.snapt"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (!int.TryParse(name.AsSpan("editor-".Length), out int pid) || IsSnapToolsRunning(pid)) continue;
            result.Add((file, File.GetLastWriteTimeUtc(file)));
        }
        foreach (var tmp in Directory.EnumerateFiles(Folder, "*.tmp"))
        {
            // Un .tmp es una escritura interrumpida: no se puede recuperar.
            if (File.GetLastWriteTimeUtc(tmp) < DateTime.UtcNow.AddMinutes(-5)) TempFiles.TryDelete(tmp);
        }
        return result.OrderByDescending(r => r.Time).Select(r => r.Path).ToList();
    }

    /// <summary>Mueve un archivo huérfano fuera de la carpeta vigilada para abrirlo (no se ofrece dos veces).</summary>
    public static string Claim(string path) => Claim(path, ClaimedFolder, DateTime.Now);

    internal static string Claim(string path, string claimedFolder, DateTime now)
    {
        Directory.CreateDirectory(claimedFolder);
        var target = Path.Combine(claimedFolder, $"recovered-{now:yyyyMMdd-HHmmss}-{Path.GetFileName(path)}");
        File.Move(path, target, overwrite: true);
        // El plazo cuenta desde ahora: el archivo puede llevar semanas esperando a que se recupere.
        File.SetLastWriteTime(target, now);
        return target;
    }

    /// <summary>Si es una copia recuperada: lo que lleva todavía no está guardado en ningún otro sitio.</summary>
    public static bool IsClaimed(string path) => IsClaimed(path, ClaimedFolder);

    internal static bool IsClaimed(string path, string claimedFolder) =>
        string.Equals(Path.GetDirectoryName(Path.GetFullPath(path)), Path.GetFullPath(claimedFolder), StringComparison.OrdinalIgnoreCase);

    /// <summary>Borra las copias que se recuperaron hace más de una semana: llevan la captura sin censurar.</summary>
    public static void Cleanup() => Cleanup(ClaimedFolder, DateTime.UtcNow);

    internal static int Cleanup(string claimedFolder, DateTime utcNow) => TempFiles.DeleteOld(claimedFolder, utcNow, _ => ClaimedLifetime);

    private static bool IsSnapToolsRunning(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return !p.HasExited && p.ProcessName.Equals(Path.GetFileNameWithoutExtension(AppPaths.ExecutablePath), StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException)
        {
            return false; // no existe
        }
        catch (Exception ex)
        {
            Log.Debug($"Recuperación: no se pudo consultar el proceso {pid}: {ex.Message}");
            return true; // ante la duda, no se toca
        }
    }
}
