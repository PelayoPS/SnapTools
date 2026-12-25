using System.IO.Compression;
using SnapTools.Core.Imaging;
using SnapTools.Core.Settings;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace SnapTools.Services.Export;

/// <summary>
/// Exportación a archivo:
/// <list type="bullet">
/// <item>PNG con el codificador propio (rápido, sin metadatos, píxel-exacto).</item>
/// <item>JPG y BMP con WIC (Windows.Graphics.Imaging), compuestos sobre blanco porque no tienen alfa.</item>
/// <item>WebP con libwebp.</item>
/// </list>
/// Ningún formato escribe metadatos (EXIF, nombre de la app, fecha): la imagen sale limpia.
/// Se escribe a un temporal y se renombra: nunca queda un archivo a medias.
/// </summary>
public static class ImageEncoder
{
    public static string Extension(ExportFormat format) => format switch
    {
        ExportFormat.Jpeg => ".jpg",
        ExportFormat.WebP => ".webp",
        ExportFormat.Bmp => ".bmp",
        _ => ".png",
    };

    /// <summary>Formato según la extensión del archivo; null si no se reconoce.</summary>
    public static ExportFormat? FormatFromPath(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".png" => ExportFormat.Png,
        ".jpg" or ".jpeg" or ".jpe" => ExportFormat.Jpeg,
        ".webp" => ExportFormat.WebP,
        ".bmp" => ExportFormat.Bmp,
        _ => null,
    };

    public static int QualityFor(ExportFormat format, AppSettings settings) => format switch
    {
        ExportFormat.Jpeg => settings.JpegQuality,
        ExportFormat.WebP => settings.WebPQuality,
        _ => 100,
    };

    public static async Task SaveAsync(PixelBuffer image, string path, ExportFormat format, int quality = 90)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (directory is not null) Directory.CreateDirectory(directory);

        var temp = $"{path}.{Guid.NewGuid():N}.tmp"; // propio: puede haber otro guardado en marcha
        try
        {
            await using (var file = new FileStream(temp, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1 << 16, useAsync: true))
            {
                await EncodeAsync(image, file, format, quality);
            }
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    /// <summary>Guarda con un nombre libre de la carpeta y devuelve la ruta.</summary>
    public static async Task<string> SaveNewAsync(PixelBuffer image, string folder, string baseName, ExportFormat format, int quality = 90)
    {
        Directory.CreateDirectory(folder);
        var path = FileNamer.Reserve(folder, baseName, Extension(format));
        try
        {
            await SaveAsync(image, path, format, quality).ConfigureAwait(false);
            return path;
        }
        catch
        {
            File.Delete(path); // solo es la reserva vacía
            throw;
        }
    }

    public static async Task EncodeAsync(PixelBuffer image, Stream output, ExportFormat format, int quality = 90)
    {
        switch (format)
        {
            case ExportFormat.Png:
                await Task.Run(() => PngWriter.Encode(image, output, CompressionLevel.Optimal));
                break;
            case ExportFormat.WebP:
                var webp = await Task.Run(() => WebPCodec.Encode(image, quality));
                await output.WriteAsync(webp);
                break;
            default:
                var flat = await Task.Run(() => ImageOps.FlattenOnWhite(image));
                using (var stream = new InMemoryRandomAccessStream())
                {
                    await EncodeWicAsync(flat, stream, format, quality);
                    stream.Seek(0);
                    await stream.AsStreamForRead().CopyToAsync(output);
                }
                break;
        }
    }

    private static async Task EncodeWicAsync(PixelBuffer image, IRandomAccessStream stream, ExportFormat format, int quality)
    {
        BitmapEncoder encoder;
        if (format == ExportFormat.Jpeg)
        {
            var options = new BitmapPropertySet
            {
                { "ImageQuality", new BitmapTypedValue(Math.Clamp(quality, 1, 100) / 100f, Windows.Foundation.PropertyType.Single) },
            };
            encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, stream, options);
        }
        else
        {
            encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.BmpEncoderId, stream);
        }
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, (uint)image.Width, (uint)image.Height, 96, 96, image.Data);
        await encoder.FlushAsync();
    }
}
