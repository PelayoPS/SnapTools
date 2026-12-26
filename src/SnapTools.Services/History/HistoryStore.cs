using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.History;
using SnapTools.Core.Imaging;
using SnapTools.Services.Storage;

namespace SnapTools.Services.History;

/// <summary>
/// Historial en disco: por cada captura un PNG, una miniatura y un JSON con los
/// metadatos, en <c>%LOCALAPPDATA%\SnapTools\history</c> (local: no viaja con el perfil
/// itinerante). Al añadir se borran las más antiguas si se superan los límites.
/// </summary>
public sealed partial class HistoryStore(string folder)
{
    public const int ThumbWidth = 240, ThumbHeight = 160;

    public static HistoryStore Default { get; } = new(Path.Combine(AppPaths.LocalDirectory, "history"));

    public string Folder { get; } = folder;

    public string ImagePath(string id) => Path.Combine(Folder, id + ".png");

    public string ThumbPath(string id) => Path.Combine(Folder, id + ".thumb.png");

    private string MetaPath(string id) => Path.Combine(Folder, id + ".json");

    public HistoryEntry Add(PixelBuffer image, CaptureInfo info, int maxItems, long maxBytes)
    {
        Directory.CreateDirectory(Folder);
        var id = HistoryEntry.NewId(info.Timestamp);
        var png = PngWriter.Encode(image, CompressionLevel.Fastest);
        WriteAtomic(ImagePath(id), png);

        var thumbPng = PngWriter.Encode(Thumbnail(image), CompressionLevel.Fastest);
        WriteAtomic(ThumbPath(id), thumbPng);

        var entry = new HistoryEntry(id, info.Timestamp, info.Kind, info.AppName, info.WindowTitle,
            image.Width, image.Height, png.LongLength + thumbPng.LongLength);
        WriteAtomic(MetaPath(id), JsonSerializer.SerializeToUtf8Bytes(entry, HistoryJsonContext.Default.HistoryEntry));

        foreach (var old in HistoryEntry.SelectForRemoval(List(), maxItems, maxBytes)) Delete(old.Id);
        DeleteOrphans(DateTime.UtcNow);
        return entry;
    }

    /// <summary>Entradas válidas, de la más reciente a la más antigua.</summary>
    public List<HistoryEntry> List()
    {
        var result = new List<HistoryEntry>();
        if (!Directory.Exists(Folder)) return result;
        foreach (var meta in Directory.EnumerateFiles(Folder, "*.json"))
        {
            if (TryGet(Path.GetFileNameWithoutExtension(meta)) is { } entry) result.Add(entry);
        }
        return result.OrderByDescending(e => e.Timestamp).ThenByDescending(e => e.Id, StringComparer.Ordinal).ToList();
    }

    /// <summary>Una entrada por su identificador; null si no existe, no se puede leer o le falta la imagen.</summary>
    public HistoryEntry? TryGet(string id)
    {
        var meta = MetaPath(id);
        try
        {
            if (!File.Exists(meta) || !File.Exists(ImagePath(id))) return null;
            var entry = JsonSerializer.Deserialize(File.ReadAllBytes(meta), HistoryJsonContext.Default.HistoryEntry);
            return entry?.Id == id ? entry : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            Log.Warn($"Historial: entrada ilegible {Path.GetFileName(meta)}: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Borra una captura. Los metadatos van al final y solo si la imagen ya no está: sin ellos, una imagen que
    /// no se ha podido borrar dejaría de verse en el historial y se quedaría en el disco.
    /// </summary>
    /// <returns>False si la imagen sigue en el disco (la está usando otro programa): la captura se queda en el historial.</returns>
    public bool Delete(string id)
    {
        if (!TryDelete(ImagePath(id))) return false;
        TryDelete(ThumbPath(id));
        TryDelete(MetaPath(id));
        return true;
    }

    /// <summary>Borra todas las capturas, también las que no salen en la lista (sin metadatos o a medio escribir).</summary>
    public void Clear()
    {
        foreach (var file in Files().ToList())
        {
            if (Path.GetExtension(file.Path) is ".tmp") TryDelete(file.Path);
            else Delete(file.Id);
        }
    }

    /// <summary>
    /// Restos de una escritura o un borrado que no terminó: archivos sin su imagen o sin sus metadatos.
    /// Los recientes se dejan: otra captura se puede estar guardando ahora mismo.
    /// </summary>
    internal void DeleteOrphans(DateTime utcNow)
    {
        var files = Files().ToList();
        var paths = files.Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        {
            bool complete = Path.GetExtension(file.Path) is not ".tmp" && paths.Contains(MetaPath(file.Id)) && paths.Contains(ImagePath(file.Id));
            if (!complete && utcNow - File.GetLastWriteTimeUtc(file.Path) > s_orphanAge) TryDelete(file.Path);
        }
    }

    private static readonly TimeSpan s_orphanAge = TimeSpan.FromMinutes(10);

    /// <summary>Archivos del historial, reconocidos por su nombre: lo demás que haya en la carpeta no se toca.</summary>
    private IEnumerable<(string Id, string Path)> Files()
    {
        if (!Directory.Exists(Folder)) yield break;
        foreach (var path in Directory.EnumerateFiles(Folder))
        {
            if (FileNamePattern().Match(Path.GetFileName(path)) is { Success: true } match) yield return (match.Groups[1].Value, path);
        }
    }

    /// <summary>Los nombres que escribe <see cref="Add"/>, con el identificador de <see cref="HistoryEntry.NewId"/>.</summary>
    [GeneratedRegex(@"^(\d{8}-\d{6}-\d{3}-[0-9a-f]{4})(\.thumb)?\.(png|json)(\.tmp)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FileNamePattern();

    /// <summary>True si el archivo ya no está.</summary>
    private static bool TryDelete(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (DirectoryNotFoundException)
        {
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Historial: no se pudo borrar {Path.GetFileName(path)}: {ex.Message}");
            return false;
        }
    }

    /// <summary>Miniatura que cabe en <see cref="ThumbWidth"/>×<see cref="ThumbHeight"/> (nunca amplía).</summary>
    public static PixelBuffer Thumbnail(PixelBuffer image)
    {
        double scale = Math.Min(1, Math.Min((double)ThumbWidth / image.Width, (double)ThumbHeight / image.Height));
        if (scale >= 1) return image;
        return ImageOps.Resize(image, Math.Max(1, (int)Math.Round(image.Width * scale)), Math.Max(1, (int)Math.Round(image.Height * scale)));
    }

    private static void WriteAtomic(string path, byte[] data)
    {
        var temp = path + ".tmp";
        File.WriteAllBytes(temp, data);
        File.Move(temp, path, overwrite: true);
    }
}
