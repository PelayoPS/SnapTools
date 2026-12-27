using Shouldly;
using SnapTools.Capture;
using SnapTools.Core.Geometry;
using SnapTools.Interop;
using SnapTools.Overlay;

namespace SnapTools.Effects.Tests;

/// <summary>
/// El overlay, dibujado de verdad sobre una pantalla simulada. Las etiquetas y la lupa salieron cortadas
/// durante cuatro fases sin que ninguna prueba lo notara.
/// </summary>
[Collection(HiddenDesktop.Collection)]
public sealed class OverlayRenderTests
{
    [Fact]
    public void A_window_is_covered_only_by_another_app_above_it()
    {
        WindowInfo Window(nint handle, uint process, int x) => new(handle, "Ventana", "clase", process, new PixelRect(x, 0, 100, 100), IsMinimized: false);
        WindowInfo own = Window(1, 7, 50), menu = Window(2, 7, 60), above = Window(3, 8, 120), far = Window(4, 9, 500), below = Window(5, 9, 50);
        bool Covered(params WindowInfo[] windows)
        {
            using var snapshot = new ScreenSnapshot([], windows);
            return snapshot.IsCovered(own);
        }
        Covered(above, own).ShouldBeTrue();
        Covered(menu, far, own, below).ShouldBeFalse();
    }

    private const uint Background = 0x202020; // fondo de las etiquetas

    [Theory]
    [InlineData(96)]
    [InlineData(120)]
    [InlineData(144)]
    [InlineData(192)]
    public void Texts_and_icons_are_not_clipped_at_any_scale(uint dpi) => HiddenDesktop.Run(() =>
    {
        // Cabe en una pantalla de 1024 × 768: lo que queda fuera de la pantalla, Windows no lo dibuja.
        var bounds = new PixelRect(0, 0, 1000, 740);
        var window = new WindowInfo(1, "Ventana", "clase", 1, new PixelRect(400, 300, 500, 260), IsMinimized: false);
        var away = new PixelPoint(100, 150); // ni la lupa tapa nada, ni nada tapa la lupa
        using var stage = new OverlayStage(new OverlayOptions(), away, [window], (bounds, dpi));
        var overlay = stage.Overlay;
        double scale = dpi / 96.0;

        using (var picture = Draw(bounds))
        {
            var bar = overlay.ModeBar();
            for (int i = 1; i < bar.Count; i++) // el primero, el modo elegido, tiene otro fondo
            {
                Ink(picture, bar.ButtonRect(i)).ShouldBe(Reference(overlay.ModeButtons[i].Glyph, scale, icon: true), overlay.ModeButtons[i].Command.ToString());
            }
        }

        stage.MoveTo(stage.ButtonOf(ModeCommand.Cancel));
        using (var picture = Draw(bounds))
        {
            Ink(picture, Inside(overlay.HintRect(), scale)).ShouldBe(Reference(overlay.HintText(), scale), "ayuda del botón");
        }

        stage.MoveTo(away);
        overlay.OnKeyDown(VK.TAB); // selecciona la ventana
        using (var picture = Draw(bounds))
        {
            Ink(picture, Inside(overlay.LabelRect(), scale)).ShouldBe(Reference("500 × 260", scale), "tamaño de la selección");
            var magnifier = overlay.MagnifierRect();
            int zoom = magnifier.Width, line = (magnifier.Height - zoom) / 3;
            PixelRect Line(int i) => Inside(new(magnifier.X, magnifier.Y + zoom + i * line, magnifier.Width, line), scale);
            Ink(picture, Line(0)).ShouldBe(Reference("100, 150", scale), "coordenadas");
            Ink(picture, Line(2)).ShouldBe(Reference("255, 255, 255", scale), "color RGB");
            var quick = overlay.QuickBar();
            for (int i = 0; i < quick.Count; i++)
            {
                Ink(picture, quick.ButtonRect(i)).ShouldBe(Reference(SelectionOverlay.QuickButtons[i].Glyph, scale, icon: true), SelectionOverlay.QuickButtons[i].Tip());
            }
        }
    });

    /// <summary>La zona sin el borde ni las esquinas redondeadas, que quedan dentro del margen del texto.</summary>
    private static PixelRect Inside(PixelRect area, double scale)
    {
        int side = (int)(6 * scale);
        return PixelRect.FromEdges(area.Left + side, area.Top + 1, area.Right - side, area.Bottom - 1);
    }

    private static DibBitmap Draw(PixelRect bounds)
    {
        User32.UpdateWindow(OverlayStage.Window);
        var picture = DibBitmap.Create(bounds.Width, bounds.Height);
        using var dc = new MemoryDC(picture.HBitmap);
        User32.SendMessageW(OverlayStage.Window, WM.PRINTCLIENT, dc.Hdc, 0);
        return picture;
    }

    /// <summary>Tamaño de ese texto con sitio de sobra: es el que debe tener dentro del overlay.</summary>
    private static (int Width, int Height) Reference(string text, double scale, bool icon = false)
    {
        using var picture = DibBitmap.Create(600, 100);
        using var dc = new MemoryDC(picture.HBitmap);
        var all = new RECT(0, 0, picture.Width, picture.Height);
        var font = icon ? GdiKit.Font(scale, 16, face: GdiKit.IconFace) : GdiKit.Font(scale, 13, bold: true);
        GdiKit.Fill(dc.Hdc, all, Palette.Dark.Label);
        GdiKit.Text(dc.Hdc, text, all, font, Palette.Dark.Text, GDI.DT_SINGLELINE | GDI.DT_VCENTER | GDI.DT_CENTER);
        Gdi32.DeleteObject(font);
        return Ink(picture, new PixelRect(0, 0, picture.Width, picture.Height));
    }

    /// <summary>Tamaño de lo que hay escrito dentro de una zona con el fondo de las etiquetas.</summary>
    private static (int Width, int Height) Ink(DibBitmap picture, PixelRect area)
    {
        int left = int.MaxValue, top = int.MaxValue, right = 0, bottom = 0;
        for (int y = area.Top; y < area.Bottom; y++)
        {
            for (int x = area.Left; x < area.Right; x++)
            {
                if ((picture.Pixels[y * picture.Width + x] & 0xFFFFFF) == Background) continue;
                (left, right) = (Math.Min(left, x), Math.Max(right, x + 1));
                (top, bottom) = (Math.Min(top, y), Math.Max(bottom, y + 1));
            }
        }
        return (right - left, bottom - top);
    }
}
