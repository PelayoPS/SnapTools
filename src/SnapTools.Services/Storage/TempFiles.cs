using SnapTools.Core.Diagnostics;

namespace SnapTools.Services.Storage;

/// <summary>
/// Archivos temporales: imágenes que el editor pasa al residente para fijarlas y
/// las que se arrastran a otra aplicación. Son capturas sin cifrar, así que se limpian al arrancar
/// y al salir.
/// </summary>
public static class TempFiles
{
    /// <summary>Una imagen por fijar se lee en segundos: si sigue ahí es que nadie la recogió.</summary>
    private static readonly TimeSpan PinLifetime = TimeSpan.FromMinutes(10);

    /// <summary>El destino de un arrastre puede leer el archivo más tarde (p. ej. al enviar un correo).</summary>
    private static readonly TimeSpan DragLifetime = TimeSpan.FromDays(1);

    public static string DragDirectory => Path.Combine(AppPaths.TempDirectory, "drag");

    public static string NewPinPath() => Path.Combine(AppPaths.TempDirectory, $"pin-{Guid.NewGuid():N}.raw");

    /// <summary>La ruta está dentro de la carpeta de temporales propia.</summary>
    public static bool Contains(string fullPath) =>
        fullPath.StartsWith(Path.GetFullPath(AppPaths.TempDirectory) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    public static void Cleanup() => Cleanup(AppPaths.TempDirectory, DateTime.UtcNow);

    /// <summary>Borra lo que lleve más de ese tiempo en otra carpeta de la app.</summary>
    public static void Cleanup(string directory, TimeSpan lifetime) => DeleteOld(directory, DateTime.UtcNow, _ => lifetime);

    internal static int Cleanup(string directory, DateTime utcNow) =>
        DeleteOld(directory, utcNow, file => file.EndsWith(".raw", StringComparison.OrdinalIgnoreCase) ? PinLifetime : DragLifetime);

    /// <summary>Borra los archivos que ya han cumplido su plazo. Los que estén en uso quedan para la próxima vez.</summary>
    internal static int DeleteOld(string directory, DateTime utcNow, Func<string, TimeSpan> lifetime)
    {
        if (!Directory.Exists(directory)) return 0;
        int deleted = 0;
        foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
        {
            try
            {
                if (utcNow - File.GetLastWriteTimeUtc(file) < lifetime(file)) continue;
                File.Delete(file);
                deleted++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Debug($"Temporales: no se pudo borrar un archivo: {ex.GetType().Name}");
            }
        }
        return deleted;
    }
}
