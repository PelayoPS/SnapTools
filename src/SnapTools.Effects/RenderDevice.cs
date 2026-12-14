using Microsoft.Graphics.Canvas;
using SnapTools.Core.Imaging;
using Windows.Graphics.DirectX;

namespace SnapTools.Effects;

/// <summary>Acceso al dispositivo Win2D y conversiones entre <see cref="PixelBuffer"/> y Win2D.</summary>
public static class RenderDevice
{
    /// <summary>Dispositivo GPU compartido por el editor y la exportación.</summary>
    public static CanvasDevice Shared => CanvasDevice.GetSharedDevice();

    public static CanvasBitmap ToCanvasBitmap(ICanvasResourceCreator device, PixelBuffer buffer) =>
        CanvasBitmap.CreateFromBytes(device, buffer.Data, buffer.Width, buffer.Height,
            DirectXPixelFormat.B8G8R8A8UIntNormalized, 96, CanvasAlphaMode.Premultiplied);

    public static PixelBuffer ToPixelBuffer(CanvasBitmap bitmap)
    {
        var size = bitmap.SizeInPixels;
        return new PixelBuffer((int)size.Width, (int)size.Height, bitmap.GetPixelBytes());
    }
}
