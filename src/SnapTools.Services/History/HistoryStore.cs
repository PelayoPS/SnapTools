using System.IO.Compression;
using System.Text.Json;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.History;
using SnapTools.Core.Imaging;
using SnapTools.Services.Storage;

namespace SnapTools.Services.History;

/// <summary>
/// Historial en disco (QOL-06): por cada captura un PNG, una miniatura y un JSON con los
/// metadatos, en <c>%LOCALAPPDATA%\SnapTools\history</c> (local: no viaja con el perfil
/// itinerante). Al añadir se borran las más antiguas si se superan los límites.
/// </summary>
public sealed class HistoryStore(string folder)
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

        var thumb = Thumbnail(image);
        var thumbPng = PngWriter.Encode(thumb, CompressionLevel.Fastest);
        WriteAtomic(ThumbPath(id), thumbPng);

        var entry = new HistoryEntry(id, info.Timestamp, info.Kind, info.AppName, info.WindowTitle,
            image.Width, image.Height, png.LongLength + thumbPng.LongLength);
        WriteAtomic(MetaPath(id), JsonSerializer.SerializeToUtf8Bytes(entry, HistoryJsonContext.Default.HistoryEntry));

        foreach (var old in HistoryEntry.SelectForRemoval(List(), maxItems, maxBytes)) Delete(old.Id);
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

    public void Delete(string id)
    {
        foreach (var path in new[] { MetaPath(id), ImagePath(id), ThumbPath(id) })
        {
            try { File.Delete(path); }
            catch (IOException ex) { Log.Warn($"Historial: no se pudo borrar {Path.GetFileName(path)}: {ex.Message}"); }
        }
    }

    public void Clear()
    {
        foreach (var e in List()) Delete(e.Id);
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
