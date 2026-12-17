using Shouldly;
using SnapTools.Core.Geometry;

namespace SnapTools.Core.Tests.Geometry;

public class EdgeSnapperTests
{
    private static readonly PixelRect[] Windows = [new(100, 100, 400, 300), new(600, 50, 200, 200)];

    [Fact]
    public void Snaps_to_the_nearest_edge_within_threshold()
    {
        EdgeSnapper.SnapX(105, 200, Windows, 8).ShouldBe(100);
        EdgeSnapper.SnapX(497, 200, Windows, 8).ShouldBe(500); // borde derecho (exclusivo)
        EdgeSnapper.SnapY(300, 395, Windows, 8).ShouldBe(400);
    }

    [Fact]
    public void Ignores_edges_out_of_range_or_far_away()
    {
        EdgeSnapper.SnapX(120, 200, Windows, 8).ShouldBe(120);       // a 20 px: sin imán
        EdgeSnapper.SnapX(105, 700, Windows, 8).ShouldBe(105);       // fila fuera de la ventana
        EdgeSnapper.SnapY(900, 102, Windows, 8).ShouldBe(102);       // columna fuera de las ventanas
    }

    [Fact]
    public void Moving_rectangle_snaps_by_its_closest_edge()
    {
        var moving = new PixelRect(103, 150, 50, 50);
        EdgeSnapper.SnapMove(moving, Windows, 8).ShouldBe((-3, 0));
        var nearRight = new PixelRect(445, 150, 50, 50); // derecho en 495 → 500
        EdgeSnapper.SnapMove(nearRight, Windows, 8).ShouldBe((5, 0));
    }
}
