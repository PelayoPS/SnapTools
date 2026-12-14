using Microsoft.Graphics.Canvas;
using Shouldly;
using SnapTools.Core.Imaging;
using SnapTools.Effects;
using Windows.UI;

namespace SnapTools.Effects.Tests;

/// <summary>
/// Valida que Win2D funciona en el host de tests con el renderizador por software (WARP),
/// requisito para las pruebas con imágenes de referencia en CI (§9.2 del plan).
/// </summary>
public class Win2DSmokeTests
{
    [Fact]
    public void Renderiza_con_WARP_y_lee_los_pixeles()
    {
        using var device = new CanvasDevice(forceSoftwareRenderer: true);
        using var target = new CanvasRenderTarget(device, 4, 4, 96);
        using (var ds = target.CreateDrawingSession())
        {
            ds.Clear(Color.FromArgb(255, 0, 0, 255)); // azul
            ds.FillRectangle(0, 0, 2, 2, Color.FromArgb(255, 255, 0, 0)); // rojo arriba-izquierda
        }

        var pixels = RenderDevice.ToPixelBuffer(target);
        pixels.GetPixel(0, 0).ShouldBe(0xFFFF0000u); // BGRA en memoria = 0xAARRGGBB como uint
        pixels.GetPixel(3, 3).ShouldBe(0xFF0000FFu);
    }

    [Fact]
    public void Ida_y_vuelta_PixelBuffer_CanvasBitmap_es_exacta()
    {
        var source = new PixelBuffer(3, 2);
        for (int i = 0; i < 6; i++) source.SetPixel(i % 3, i / 3, 0xFF000000u | (uint)(i * 40));

        using var device = new CanvasDevice(forceSoftwareRenderer: true);
        using var bitmap = RenderDevice.ToCanvasBitmap(device, source);
        RenderDevice.ToPixelBuffer(bitmap).Data.ShouldBe(source.Data);
    }
}
