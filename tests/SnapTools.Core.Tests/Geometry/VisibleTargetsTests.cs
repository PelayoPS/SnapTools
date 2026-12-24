using Shouldly;
using SnapTools.Core.Geometry;

namespace SnapTools.Core.Tests.Geometry;

public class VisibleTargetsTests
{
    [Fact]
    public void Una_ventana_tapada_del_todo_no_se_ofrece()
    {
        var front = new PixelRect(0, 0, 800, 600);
        var hidden = new PixelRect(100, 100, 300, 300);
        var beside = new PixelRect(700, 0, 800, 600);
        VisibleTargets.Find([front, hidden, beside]).ShouldBe([0, 2]);
    }

    [Fact]
    public void El_area_visible_descuenta_lo_que_tapan_varias_ventanas()
    {
        var a = new PixelRect(0, 0, 50, 100);
        var b = new PixelRect(25, 0, 50, 100);   // se solapa con a: entre las dos tapan 75 de ancho
        var c = new PixelRect(0, 0, 100, 100);
        VisibleTargets.VisibleArea([a, b, c], 0).ShouldBe(5000);
        VisibleTargets.VisibleArea([a, b, c], 1).ShouldBe(2500);
        VisibleTargets.VisibleArea([a, b, c], 2).ShouldBe(2500);
    }

    [Fact]
    public void Un_hueco_en_medio_deja_el_marco_visible()
    {
        var inner = new PixelRect(-40, -40, 80, 80); // coordenadas negativas: monitor a la izquierda
        var outer = new PixelRect(-50, -50, 100, 100);
        VisibleTargets.VisibleArea([inner, outer], 1).ShouldBe(100 * 100 - 80 * 80);
    }

    [Fact]
    public void Dos_mitades_que_cubren_una_ventana_la_ocultan()
    {
        var left = new PixelRect(0, 0, 500, 600);
        var right = new PixelRect(500, 0, 500, 600);
        VisibleTargets.Find([left, right, new PixelRect(200, 100, 600, 300)]).ShouldBe([0, 1]);
    }

    [Theory]
    [InlineData(3, -1, false, 0)]
    [InlineData(3, -1, true, 2)]
    [InlineData(3, 0, false, 1)]
    [InlineData(3, 2, false, 0)]
    [InlineData(3, 0, true, 2)]
    [InlineData(1, 0, true, 0)]
    [InlineData(0, -1, false, -1)]
    public void Tab_recorre_en_circulo(int count, int current, bool backwards, int expected) =>
        VisibleTargets.Next(count, current, backwards).ShouldBe(expected);
}
