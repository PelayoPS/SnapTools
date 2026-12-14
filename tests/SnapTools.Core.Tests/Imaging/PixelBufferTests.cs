using Shouldly;
using SnapTools.Core.Geometry;
using SnapTools.Core.Imaging;

namespace SnapTools.Core.Tests.Imaging;

public class PixelBufferTests
{
    private static PixelBuffer Gradient(int w, int h)
    {
        var b = new PixelBuffer(w, h);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                b.SetPixel(x, y, 0xFF000000u | (uint)(x << 8) | (uint)y);
        return b;
    }

    [Fact]
    public void Crop_copia_exactamente_los_pixeles_de_la_region()
    {
        var src = Gradient(20, 10);
        var crop = src.Crop(new PixelRect(5, 2, 4, 3));
        crop.Width.ShouldBe(4);
        crop.Height.ShouldBe(3);
        for (int y = 0; y < 3; y++)
            for (int x = 0; x < 4; x++)
                crop.GetPixel(x, y).ShouldBe(src.GetPixel(x + 5, y + 2));
    }

    [Fact]
    public void Crop_recorta_a_los_limites()
    {
        var crop = Gradient(10, 10).Crop(new PixelRect(8, 8, 50, 50));
        crop.Width.ShouldBe(2);
        crop.Height.ShouldBe(2);
    }

    [Fact]
    public void Crop_fuera_de_la_imagen_lanza()
    {
        Should.Throw<ArgumentException>(() => Gradient(10, 10).Crop(new PixelRect(20, 20, 5, 5)));
    }

    [Fact]
    public void Constructor_valida_tamano_de_datos()
    {
        Should.Throw<ArgumentException>(() => new PixelBuffer(2, 2, new byte[15]));
    }
}
