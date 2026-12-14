using SnapTools.Core.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace SnapTools.Services.Export;

public enum ImageFormat { Png, Jpeg, Bmp, WebP }

/// <summary>
/// Codificación con WIC a través de Windows.Graphics.Imaging (PNG, JPG, BMP).
/// WebP se añade en la fase 3 con libwebp (ADR-008). El codificador WinRT no copia
/// metadatos de origen: la imagen exportada sale limpia (SAV-10).
/// </summary>
public static class ImageEncoder
{
    public static async Task SaveAsync(PixelBuffer image, string path, ImageFormat format, double quality = 0.92)
    {
        if (format == ImageFormat.WebP) throw new NotSupportedException("WebP llega en la fase 3.");

        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (directory is not null) Directory.CreateDirectory(directory);

        // Se escribe a un temporal y se renombra: nunca queda un archivo a medias si algo falla.
        var temp = path + ".tmp";
        try
        {
            await using (var file = new FileStream(temp, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1 << 16, useAsync: true))
            {
                using var stream = file.AsRandomAccessStream();
                await EncodeAsync(image, stream, format, quality);
            }
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    public static async Task EncodeAsync(PixelBuffer image, IRandomAccessStream stream, ImageFormat format, double quality = 0.92)
    {
        var encoderId = format switch
        {
            ImageFormat.Png => BitmapEncoder.PngEncoderId,
            ImageFormat.Jpeg => BitmapEncoder.JpegEncoderId,
            ImageFormat.Bmp => BitmapEncoder.BmpEncoderId,
            _ => throw new NotSupportedException(format.ToString()),
        };

        BitmapEncoder encoder;
        if (format == ImageFormat.Jpeg)
        {
            var options = new BitmapPropertySet
            {
                { "ImageQuality", new BitmapTypedValue(Math.Clamp(quality, 0.0, 1.0), Windows.Foundation.PropertyType.Single) },
            };
            encoder = await BitmapEncoder.CreateAsync(encoderId, stream, options);
        }
        else
        {
            encoder = await BitmapEncoder.CreateAsync(encoderId, stream);
        }

        // JPG y BMP no tienen alfa: se declara Ignore para que WIC no componga sobre negro.
        var alpha = format == ImageFormat.Png ? BitmapAlphaMode.Premultiplied : BitmapAlphaMode.Ignore;
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, alpha, (uint)image.Width, (uint)image.Height, 96, 96, image.Data);
        await encoder.FlushAsync();
    }
}
