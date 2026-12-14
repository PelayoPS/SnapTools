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

    [Fact]
    public void Contains_rect_intersects_offset_inflate()
    {
        var r = new PixelRect(10, 10, 100, 50);
        r.Contains(new PixelRect(20, 20, 10, 10)).ShouldBeTrue();
        r.Contains(new PixelRect(100, 20, 20, 10)).ShouldBeFalse();
        r.IntersectsWith(new PixelRect(100, 20, 20, 10)).ShouldBeTrue();
        r.IntersectsWith(new PixelRect(110, 20, 20, 10)).ShouldBeFalse();
        r.Intersect(new PixelRect(0, 0, 20, 20)).ShouldBe(new PixelRect(10, 10, 10, 10));
        r.Offset(-10, 5).ShouldBe(new PixelRect(0, 15, 100, 50));
        r.Inflate(2).ShouldBe(new PixelRect(8, 8, 104, 54));
        r.TopLeft.ShouldBe(new PixelPoint(10, 10));
        r.TopLeft.Offset(1, 2).ShouldBe(new PixelPoint(11, 12));
        (r.Left, r.Top, r.Right, r.Bottom).ShouldBe((10, 10, 110, 60));
        r.ToString().ShouldBe("10,10 100×50");
        new PixelPoint(3, 4).ToString().ShouldBe("3,4");
    }

    [Fact]
    public void Union_with_empty_returns_the_other()
    {
        var r = new PixelRect(1, 2, 3, 4);
        PixelRect.Empty.Union(r).ShouldBe(r);
        r.Union(PixelRect.Empty).ShouldBe(r);
        PixelRect.Empty.IsEmpty.ShouldBeTrue();
    }
}
