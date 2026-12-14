using System.IO.Compression;
using SnapTools.Core.Imaging;
using SnapTools.Core.Settings;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace SnapTools.Services.Export;

/// <summary>
/// Exportación a archivo (SAV-04, SAV-10):
/// <list type="bullet">
/// <item>PNG con el codificador propio (rápido, sin metadatos, píxel-exacto: NFR-11).</item>
/// <item>JPG y BMP con WIC (Windows.Graphics.Imaging), compuestos sobre blanco porque no tienen alfa.</item>
/// <item>WebP con libwebp (ADR-008).</item>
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

        var temp = path + ".tmp";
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
                var flat = await Task.Run(() => FlattenOnWhite(image));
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

    /// <summary>Compone sobre blanco (premultiplicado: resultado = color + blanco × (1 − α)).</summary>
    public static PixelBuffer FlattenOnWhite(PixelBuffer image)
    {
        var data = (byte[])image.Data.Clone();
        for (int i = 0; i < data.Length; i += 4)
        {
            int inv = 255 - data[i + 3];
            if (inv == 0) continue;
            data[i] = (byte)(data[i] + inv);
            data[i + 1] = (byte)(data[i + 1] + inv);
            data[i + 2] = (byte)(data[i + 2] + inv);
            data[i + 3] = 255;
        }
        return new PixelBuffer(image.Width, image.Height, data) { SourceDpi = image.SourceDpi };
    }
}
