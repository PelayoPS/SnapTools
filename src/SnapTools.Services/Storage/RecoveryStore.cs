using System.Diagnostics;
using SnapTools.Core.Diagnostics;

namespace SnapTools.Services.Storage;

/// <summary>
/// Copias de recuperación del editor (NFR-08): cada proceso de editor guarda su documento en
/// <c>recovery\editor-PID.snapt</c> y lo borra al cerrarse bien. Si el archivo sigue ahí y su
/// proceso ya no existe, el editor se cerró de forma inesperada y se ofrece recuperarlo.
/// </summary>
public static class RecoveryStore
{
    public static string Folder => Path.Combine(AppPaths.LocalDirectory, "recovery");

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
            try { if (File.GetLastWriteTimeUtc(tmp) < DateTime.UtcNow.AddMinutes(-5)) File.Delete(tmp); }
            catch (IOException) { }
        }
        return result.OrderByDescending(r => r.Time).Select(r => r.Path).ToList();
    }

    /// <summary>Mueve un archivo huérfano fuera de la carpeta vigilada para abrirlo (no se ofrece dos veces).</summary>
    public static string Claim(string path)
    {
        var claimed = Path.Combine(Folder, "claimed");
        Directory.CreateDirectory(claimed);
        var target = Path.Combine(claimed, $"recovered-{DateTime.Now:yyyyMMdd-HHmmss}-{Path.GetFileName(path)}");
        File.Move(path, target, overwrite: true);
        // Las recuperaciones ya abiertas se guardan 7 días por si acaso.
        foreach (var old in Directory.EnumerateFiles(claimed))
        {
            try { if (File.GetLastWriteTimeUtc(old) < DateTime.UtcNow.AddDays(-7)) File.Delete(old); }
            catch (IOException) { }
        }
        return target;
    }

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
