using Shouldly;
using SnapTools.Core.Geometry;

namespace SnapTools.Core.Tests.Geometry;

public class WindowPlacementTests
{
    [Fact]
    public void A_window_that_fits_keeps_its_size_and_is_centred()
    {
        var area = new PixelRect(-1920, 40, 1920, 1040); // monitor a la izquierda, con la barra de tareas arriba
        WindowPlacement.Center(area, 1000, 600).ShouldBe(new PixelRect(-1460, 260, 1000, 600));
    }

    [Fact]
    public void A_large_window_stops_at_90_percent() =>
        WindowPlacement.Center(new PixelRect(0, 0, 1000, 1000), 5000, 5000, 200, 200).ShouldBe(new PixelRect(50, 50, 900, 900));

    [Fact]
    public void A_small_window_grows_to_its_minimum() =>
        WindowPlacement.Center(new PixelRect(0, 0, 1000, 1000), 10, 10, 400, 300).ShouldBe(new PixelRect(300, 350, 400, 300));

    /// <summary>
    /// El editor, en un monitor de 1920×1080 con la barra de tareas de Windows 11. Al 150 %, lo normal en un
    /// portátil, su alto mínimo ya pasa del 90 % del área: ahí fallaba y el editor no llegaba a abrirse.
    /// </summary>
    [Theory]
    [InlineData(1.0, 1070, 620)]
    [InlineData(1.25, 1337, 775)]
    [InlineData(1.5, 1605, 930)]
    [InlineData(1.75, 1872, 996)] // el alto mínimo no cabe: ocupa todo el alto del área
    [InlineData(2.0, 1920, 984)] // ni el ancho
    public void The_minimum_can_pass_90_percent_but_never_leaves_the_screen(double scale, int width, int height)
    {
        var area = new PixelRect(0, 0, 1920, 1080 - (int)(48 * scale));
        var window = WindowPlacement.Center(area, 300, 200, minWidth: 1070 * scale, minHeight: 620 * scale);
        (window.Width, window.Height).ShouldBe((width, height));
        area.Contains(window).ShouldBeTrue();
    }
}
