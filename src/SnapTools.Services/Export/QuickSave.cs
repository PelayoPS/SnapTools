using SnapTools.Core.Imaging;
using SnapTools.Core.Settings;
using SnapTools.Services.Storage;

namespace SnapTools.Services.Export;

/// <summary>
/// Guardado rápido en la carpeta de capturas con la plantilla de nombre y el formato elegido.
/// Escritura atómica: archivo temporal + rename.
/// </summary>
public static class QuickSave
{
    public static string Folder(AppSettings settings) =>
        string.IsNullOrWhiteSpace(settings.SaveFolder) ? AppPaths.DefaultSaveFolder : AppPaths.Resolve(settings.SaveFolder);

    public static async Task<string> SaveAsync(PixelBuffer image, CaptureInfo info, AppSettings settings)
    {
        var format = settings.SaveFormat;
        return await ImageEncoder.SaveNewAsync(image, Folder(settings), FileNamer.Build(settings.FileNameTemplate, info, image.Width, image.Height),
            format, ImageEncoder.QualityFor(format, settings)).ConfigureAwait(false);
    }
}
