using SnapTools.Core.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace SnapTools.Services.Export;

/// <summary>
/// Abre imágenes existentes (QOL-10, QOL-11): PNG, JPG, BMP, GIF, TIFF, ICO, HEIC… con WIC y WebP
/// con libwebp. Devuelve BGRA premultiplicado, con la orientación EXIF aplicada.
/// </summary>
public static class ImageDecoder
{
    /// <summary>Límite de seguridad: 400 megapíxeles.</summary>
    public const long MaxPixels = 400_000_000;

    public static readonly string[] Extensions =
        [".png", ".jpg", ".jpeg", ".jpe", ".bmp", ".dib", ".gif", ".tif", ".tiff", ".ico", ".webp", ".heic", ".jxr"];

    public static bool IsSupported(string path) =>
        Extensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    public static async Task<PixelBuffer> DecodeFileAsync(string path)
    {
        var bytes = await File.ReadAllBytesAsync(path);
        return await DecodeAsync(bytes);
    }

    public static async Task<PixelBuffer> DecodeAsync(byte[] bytes)
    {
        if (IsWebP(bytes)) return WebPCodec.Decode(bytes);

        using var stream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(stream.GetOutputStreamAt(0)))
        {
            writer.WriteBytes(bytes);
            await writer.StoreAsync();
            await writer.FlushAsync();
            writer.DetachStream();
        }
        stream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        long pixels = (long)decoder.OrientedPixelWidth * decoder.OrientedPixelHeight;
        if (pixels <= 0 || pixels > MaxPixels) throw new InvalidDataException($"Imagen demasiado grande ({decoder.OrientedPixelWidth} × {decoder.OrientedPixelHeight}).");

        // Alfa "recto" para poder detectar los BMP de 32 bits con el alfa a cero (muchas apps
        // copian así al portapapeles): se tratan como opacos en lugar de como transparentes.
        var data = await decoder.GetPixelDataAsync(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Straight,
            new BitmapTransform(),
            ExifOrientationMode.RespectExifOrientation,
            ColorManagementMode.ColorManageToSRgb);
        var result = data.DetachPixelData();
        FixAlpha(result);
        return new PixelBuffer((int)decoder.OrientedPixelWidth, (int)decoder.OrientedPixelHeight, result)
        {
            SourceDpi = decoder.DpiX > 0 ? decoder.DpiX : 96,
        };
    }

    /// <summary>Alfa todo a cero → opaco; si no, premultiplica.</summary>
    internal static void FixAlpha(byte[] bgra)
    {
        bool allZero = true;
        for (int i = 3; i < bgra.Length; i += 4)
        {
            if (bgra[i] != 0) { allZero = false; break; }
        }
        for (int i = 0; i < bgra.Length; i += 4)
        {
            if (allZero)
            {
                bgra[i + 3] = 255;
                continue;
            }
            int a = bgra[i + 3];
            if (a == 255) continue;
            bgra[i] = (byte)((bgra[i] * a + 127) / 255);
            bgra[i + 1] = (byte)((bgra[i + 1] * a + 127) / 255);
            bgra[i + 2] = (byte)((bgra[i + 2] * a + 127) / 255);
        }
    }

    private static bool IsWebP(ReadOnlySpan<byte> b) =>
        b.Length > 12 && b[..4].SequenceEqual("RIFF"u8) && b[8..12].SequenceEqual("WEBP"u8);
}
