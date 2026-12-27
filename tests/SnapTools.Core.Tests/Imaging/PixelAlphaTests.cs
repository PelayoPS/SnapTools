using Shouldly;
using SnapTools.Core.Imaging;

namespace SnapTools.Core.Tests.Imaging;

public class PixelAlphaTests
{
    [Fact]
    public void Quitar_y_volver_a_poner_el_alfa_no_cambia_ningun_color()
    {
        for (int alpha = 1; alpha <= 255; alpha++)
        {
            for (int channel = 0; channel <= alpha; channel++)
            {
                byte[] pixel = [(byte)channel, 0, (byte)alpha, (byte)alpha];
                PixelAlpha.Unpremultiply(pixel);
                PixelAlpha.Premultiply(pixel);
                pixel.ShouldBe([(byte)channel, 0, (byte)alpha, (byte)alpha]);
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(33)] // no es múltiplo del ancho de ningún vector
    public void Detecta_un_solo_pixel_transparente_en_cualquier_sitio(int count)
    {
        var data = new byte[count * 4];
        Array.Fill(data, (byte)255);
        PixelAlpha.IsOpaque(data).ShouldBeTrue();
        for (int i = 0; i < count; i++)
        {
            data[i * 4 + 3] = 254;
            PixelAlpha.IsOpaque(data).ShouldBeFalse();
            data[i * 4 + 3] = 255;
        }
    }
}
