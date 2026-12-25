using Shouldly;
using SnapTools.Core.Document;
using SnapTools.Core.Geometry;

namespace SnapTools.Core.Tests.Document;

public class CropGeometryTests
{
    private static readonly RectF Image = new(0, 0, 200, 100);

    [Theory]
    [InlineData(150, 50, 500, 500)]    // hacia abajo a la derecha, fuera de la imagen
    [InlineData(50, 50, -300, -300)]
    [InlineData(20, 90, 180, 5)]
    [InlineData(-30, 40, 120, 300)]    // empieza fuera
    public void A_new_crop_with_aspect_stays_square_and_inside(float x, float y, float toX, float toY)
    {
        var r = CropGeometry.WithAspect(new RectF(x, y, 0, 0), RectF.FromPoints(new(x, y), new(toX, toY)), 1, 1, 1, Image);
        r.Width.ShouldBe(r.Height, 0.01);
        r.Width.ShouldBeGreaterThan(1);
        Inside(r);
        var px = CropGeometry.ToPixels(r, 200, 100);
        px.Width.ShouldBe(px.Height);
    }

    [Fact]
    public void Resizing_keeps_the_opposite_corner_and_the_aspect()
    {
        var start = new RectF(120, 40, 32, 18);
        var r = CropGeometry.WithAspect(start, RectF.FromEdges(120, 40, 400, 58), 1, 1, 16 / 9f, Image);
        r.TopLeft.ShouldBe(start.TopLeft);
        r.Right.ShouldBe(200, 0.01);
        (r.Width / r.Height).ShouldBe(16 / 9f, 0.001);

        var topLeft = CropGeometry.WithAspect(start, RectF.FromEdges(-500, -500, 152, 58), -1, -1, 16 / 9f, Image);
        topLeft.BottomRight.X.ShouldBe(152, 0.01);
        topLeft.BottomRight.Y.ShouldBe(58, 0.01);
        Inside(topLeft);
    }

    [Fact]
    public void A_side_handle_moves_the_crop_up_when_there_is_no_room_below()
    {
        var r = CropGeometry.WithAspect(new RectF(10, 80, 20, 20), new RectF(10, 80, 60, 20), 1, 0, 1, Image);
        r.ShouldBe(new RectF(10, 40, 60, 60));
    }

    [Fact]
    public void Pixels_are_rounded_by_size_and_stay_inside()
    {
        CropGeometry.ToPixels(new RectF(10.3f, 10.6f, 50.4f, 50.4f), 200, 100).ShouldBe(new PixelRect(10, 11, 50, 50));
        CropGeometry.ToPixels(new RectF(199.8f, 99.9f, 0.1f, 0.1f), 200, 100).ShouldBe(new PixelRect(199, 99, 1, 1));
        CropGeometry.ToPixels(Image, 200, 100).ShouldBe(new PixelRect(0, 0, 200, 100));
    }

    private static void Inside(RectF r)
    {
        r.Left.ShouldBeGreaterThanOrEqualTo(-0.01f);
        r.Top.ShouldBeGreaterThanOrEqualTo(-0.01f);
        r.Right.ShouldBeLessThanOrEqualTo(Image.Right + 0.01f);
        r.Bottom.ShouldBeLessThanOrEqualTo(Image.Bottom + 0.01f);
    }
}
