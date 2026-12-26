using System.Runtime.InteropServices.WindowsRuntime;
using SnapTools.Core.Imaging;
using Windows.Graphics.Imaging;

namespace SnapTools.Effects.Tests;

/// <summary>Imágenes que comparten las pruebas.</summary>
internal static class TestImages
{
    /// <summary>Imagen de un solo color (0xAARRGGBB).</summary>
    public static PixelBuffer Solid(int width, int height, uint color)
    {
        var image = new PixelBuffer(width, height);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++) image.SetPixel(x, y, color);
        }
        return image;
    }

    /// <summary>Decodifica con Windows, sin pasar por el decodificador de la app.</summary>
    public static async Task<PixelBuffer> DecodeAsync(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes).AsRandomAccessStream();
        var decoder = await BitmapDecoder.CreateAsync(stream);
        var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
            new BitmapTransform(), ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
        return new PixelBuffer((int)decoder.PixelWidth, (int)decoder.PixelHeight, data.DetachPixelData());
    }
}
