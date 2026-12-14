using System.Numerics;
using Shouldly;
using SnapTools.Core.Document;

namespace SnapTools.Core.Tests.Document;

public class GeometryTests
{
    [Fact]
    public void FromPoints_normaliza_cualquier_orden()
    {
        RectF.FromPoints(new(10, 20), new(2, 5)).ShouldBe(new RectF(2, 5, 8, 15));
    }

    [Fact]
    public void Bounding_de_puntos()
    {
        RectF.Bounding([new(3, 4), new(-1, 10), new(5, 0)]).ShouldBe(RectF.FromEdges(-1, 0, 5, 10));
        RectF.Bounding([]).ShouldBe(RectF.Empty);
    }

    [Fact]
    public void Union_Intersect_Inflate()
    {
        var a = new RectF(0, 0, 10, 10);
        var b = new RectF(5, 5, 10, 10);
        a.Union(b).ShouldBe(new RectF(0, 0, 15, 15));
        a.Intersect(b).ShouldBe(new RectF(5, 5, 5, 5));
        a.Intersect(new RectF(20, 20, 1, 1)).IsEmpty.ShouldBeTrue();
        a.Inflate(2).ShouldBe(new RectF(-2, -2, 14, 14));
        RectF.Empty.Union(b).ShouldBe(b);
        a.IntersectsWith(b).ShouldBeTrue();
        a.Offset(new(1, 2)).ShouldBe(new RectF(1, 2, 10, 10));
    }

    [Fact]
    public void MapTo_proyecta_proporcionalmente()
    {
        var from = new RectF(0, 0, 10, 10);
        var to = new RectF(100, 100, 20, 40);
        from.MapTo(new(5, 5), to).ShouldBe(new Vector2(110, 120));
        from.MapTo(new(10, 0), to).ShouldBe(new Vector2(120, 100));
    }

    [Fact]
    public void MapTo_con_marco_degenerado_desplaza()
    {
        var line = new RectF(0, 5, 10, 0);
        line.MapTo(new(0, 5), new RectF(2, 8, 20, 0)).ShouldBe(new Vector2(2, 8));
    }

    [Fact]
    public void Distancias()
    {
        GeometryMath.DistanceToSegment(new(5, 3), new(0, 0), new(10, 0)).ShouldBe(3, 1e-4);
        GeometryMath.DistanceToSegment(new(-4, 3), new(0, 0), new(10, 0)).ShouldBe(5, 1e-4);
        GeometryMath.DistanceToSegment(new(3, 4), new(0, 0), new(0, 0)).ShouldBe(5, 1e-4);
        GeometryMath.DistanceToPolyline(new(10, 5), [new(0, 0), new(10, 0), new(10, 10)]).ShouldBe(0, 1e-4);
        GeometryMath.DistanceToPolyline(new(1, 1), []).ShouldBe(float.MaxValue);
        GeometryMath.DistanceToRectOutline(new(5, 1), new RectF(0, 0, 10, 10)).ShouldBe(1, 1e-4);
        GeometryMath.DistanceToRectOutline(new(13, 14), new RectF(0, 0, 10, 10)).ShouldBe(5, 1e-4);
        GeometryMath.DistanceToEllipseOutline(new(10, 5), new RectF(0, 0, 10, 10)).ShouldBe(0, 1e-3);
        GeometryMath.InsideEllipse(new(5, 5), new RectF(0, 0, 10, 10)).ShouldBeTrue();
        GeometryMath.InsideEllipse(new(0.5f, 0.5f), new RectF(0, 0, 10, 10)).ShouldBeFalse();
    }

    [Theory]
    [InlineData(10, 1, 10, 0)]
    [InlineData(10, 9, 9.899495f, 9.899495f)]
    [InlineData(1, 10, 0, 10)]
    public void SnapAngle45(float x, float y, float ex, float ey)
    {
        var len = new Vector2(x, y).Length();
        var snapped = GeometryMath.SnapAngle45(Vector2.Zero, new(x, y));
        var expected = Vector2.Normalize(new Vector2(ex, ey)) * len;
        snapped.X.ShouldBe(expected.X, 1e-3);
        snapped.Y.ShouldBe(expected.Y, 1e-3);
    }
}
