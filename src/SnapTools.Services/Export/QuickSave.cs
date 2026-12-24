using SnapTools.Core.Imaging;
using SnapTools.Core.Settings;
using SnapTools.Services.Storage;

namespace SnapTools.Services.Export;

/// <summary>
/// Guardado rápido en la carpeta de capturas con la plantilla de nombre y el formato elegido
/// (SAV-02, SAV-04, SAV-05). Escritura atómica: archivo temporal + rename.
/// </summary>
public static class QuickSave
{
    public static string Folder(AppSettings settings) =>
        string.IsNullOrWhiteSpace(settings.SaveFolder) ? AppPaths.DefaultSaveFolder : AppPaths.Resolve(settings.SaveFolder);

    public static async Task<string> SaveAsync(PixelBuffer image, CaptureInfo info, AppSettings settings)
    {
        var folder = Folder(settings);
        Directory.CreateDirectory(folder);
        var format = settings.SaveFormat;
        var path = FileNamer.UniquePath(folder, FileNamer.Build(settings.FileNameTemplate, info, image.Width, image.Height), ImageEncoder.Extension(format));
        await ImageEncoder.SaveAsync(image, path, format, ImageEncoder.QualityFor(format, settings)).ConfigureAwait(false);
        return path;
    }
}
