using System.IO.Compression;
using SnapTools.Core.Imaging;
using SnapTools.Core.Settings;
using SnapTools.Services.Storage;

namespace SnapTools.Services.Export;

/// <summary>
/// Guardado rápido en PNG en la carpeta de capturas con la plantilla de nombre (SAV-05 básico).
/// Escritura atómica: archivo temporal + rename, para no dejar PNG a medias.
/// </summary>
public static class QuickSave
{
    public static string Folder(AppSettings settings) =>
        string.IsNullOrWhiteSpace(settings.SaveFolder) ? AppPaths.DefaultSaveFolder : settings.SaveFolder;

    public static Task<string> SaveAsync(PixelBuffer image, CaptureInfo info, AppSettings settings) => Task.Run(() =>
    {
        var folder = Folder(settings);
        Directory.CreateDirectory(folder);
        var path = FileNamer.UniquePath(folder, FileNamer.Build(settings.FileNameTemplate, info, image.Width, image.Height), ".png");
        var temp = path + ".tmp";
        using (var file = File.Create(temp)) PngWriter.Encode(image, file, CompressionLevel.Optimal);
        File.Move(temp, path);
        return path;
    });
}
