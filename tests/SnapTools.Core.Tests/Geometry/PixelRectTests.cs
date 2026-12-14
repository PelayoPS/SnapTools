using Shouldly;
using SnapTools.Core.Geometry;

namespace SnapTools.Core.Tests.Geometry;

public class PixelRectTests
{
    [Fact]
    public void FromPoints_normaliza_en_cualquier_direccion()
    {
        var r = PixelRect.FromPoints(new PixelPoint(100, 50), new PixelPoint(-20, 10));
        r.ShouldBe(new PixelRect(-20, 10, 120, 40));
    }

    [Fact]
    public void Intersect_de_monitores_adyacentes_es_vacio()
    {
        var left = new PixelRect(-1920, 0, 1920, 1080);
        var main = new PixelRect(0, 0, 3440, 1440);
        left.Intersect(main).IsEmpty.ShouldBeTrue();
        left.IntersectsWith(main).ShouldBeFalse();
    }

    [Fact]
    public void Union_abarca_disposicion_irregular()
    {
        var vertical = new PixelRect(-1080, -400, 1080, 1920);
        var main = new PixelRect(0, 0, 2560, 1440);
        vertical.Union(main).ShouldBe(PixelRect.FromEdges(-1080, -400, 2560, 1520));
    }

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(9, 9, true)]
    [InlineData(10, 5, false)] // el borde derecho es exclusivo
    [InlineData(-1, 0, false)]
    public void Contains_punto(int x, int y, bool expected) =>
        new PixelRect(0, 0, 10, 10).Contains(new PixelPoint(x, y)).ShouldBe(expected);
}
