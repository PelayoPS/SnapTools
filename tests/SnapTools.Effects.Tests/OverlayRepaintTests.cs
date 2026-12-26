using System.Runtime.InteropServices;
using Shouldly;
using SnapTools.Capture;
using SnapTools.Core.Geometry;
using SnapTools.Interop;
using SnapTools.Overlay;

namespace SnapTools.Effects.Tests;

/// <summary>
/// Al mover el ratón solo se repinta la zona que cambia. Lo que queda en pantalla tiene que ser lo mismo que
/// dibujándola entera: si algo se pinta fuera de la zona que declara, deja un rastro.
/// </summary>
[Collection(HiddenDesktop.Collection)]
public sealed partial class OverlayRepaintTests
{
    /// <summary>En el centro. Con dos monitores queda entre ellos, y cada uno dibuja su borde a una escala.</summary>
    private static readonly WindowInfo s_window = new(1, "Ventana", "clase", 1, new PixelRect(300, 200, 400, 250), IsMinimized: false);

    [Theory]
    [InlineData(96)]
    [InlineData(96, 192)]
    [InlineData(120, 144)]
    public void Moving_the_mouse_leaves_nothing_behind(params int[] monitors) => HiddenDesktop.Run(() =>
    {
        // Entre todos caben en una pantalla de 1024 × 768: lo que queda fuera de la pantalla, Windows no lo dibuja.
        int width = 1000 / monitors.Length;
        using var stage = new OverlayStage(new OverlayOptions(), new PixelPoint(20, 680), [s_window],
            [.. monitors.Select((dpi, i) => (new PixelRect(i * width, 0, width, 700), (uint)dpi))]);
        var overlay = stage.Overlay;
        var screens = OverlayStage.Windows.Select(w => new Screen(w)).ToList();
        screens.Count.ShouldBe(monitors.Length);

        void Check(string step) => screens.ForEach(s => s.ShouldMatchAFullDrawing(step));

        void Sweep(string state)
        {
            for (int y = 40, row = 0; y < 700; y += 88, row++)
            {
                for (int i = 0; i < 8; i++)
                {
                    var p = new PixelPoint(10 + 139 * (row % 2 == 0 ? i : 7 - i), y);
                    stage.MoveTo(p);
                    Check($"{state}, ratón en {p.X}, {p.Y}");
                }
            }
        }

        void Drag(string state, PixelPoint from, params PixelPoint[] to)
        {
            stage.MoveTo(from);
            Check($"{state}, antes de arrastrar");
            stage.Press();
            foreach (var p in to)
            {
                stage.MoveTo(p);
                Check($"{state}, ratón en {p.X}, {p.Y}");
            }
            stage.Release();
            Check($"{state}, al soltar");
        }

        Sweep("sin elegir nada");

        overlay.OnKeyDown(VK.SPACE);
        Check("al pasar a modo ventana");
        Sweep("modo ventana");
        overlay.OnKeyDown(VK.SPACE);
        Check("al volver a modo región");

        overlay.OnKeyDown(VK.TAB);
        overlay.Selection.ShouldBe(s_window.Bounds);
        Check("al seleccionar una ventana");
        Sweep("con una ventana seleccionada");
        overlay.OnKeyDown(VK.RIGHT);
        Check("al mover la selección con el teclado");
        overlay.OnRightUp();
        Check("al quitar la selección");

        Drag("crear", new(80, 600), new(90, 590), new(400, 300), new(900, 100), new(700, 650), new(60, 40), new(620, 420));
        var bottomRight = new PixelPoint(overlay.Selection.Right - 1, overlay.Selection.Bottom - 1);
        Drag("cambiar el tamaño", bottomRight, new(560, 660), new(950, 640), new(300, 200), new(610, 400));
        Drag("mover", overlay.Selection.Center, new(300, 300), new(700, 500), new(450, 350));
        stage.Result.ShouldBeNull();
        screens.ForEach(s => s.Dispose());
    });

    /// <summary>Con todo el monitor resaltado, mover el ratón solo repinta la lupa.</summary>
    [Fact]
    public void Moving_the_mouse_repaints_only_what_changes() => HiddenDesktop.Run(() =>
    {
        using var stage = new OverlayStage(new OverlayOptions(), new PixelPoint(300, 300), [], (new PixelRect(0, 0, 1000, 700), 96));
        var screen = OverlayStage.Windows.Single();
        User32.UpdateWindow(screen);
        var before = stage.Overlay.MagnifierRect();
        stage.MoveTo(new PixelPoint(310, 305));
        Dirty(screen).ShouldBe(RECT.From(before.Union(stage.Overlay.MagnifierRect())));
    });

    private static unsafe RECT Dirty(nint window)
    {
        RECT dirty;
        GetUpdateRect(window, &dirty, erase: false);
        return dirty;
    }

    /// <summary>Lo que se ve de una ventana del overlay: cada repintado solo cambia la zona invalidada.</summary>
    private sealed class Screen : IDisposable
    {
        private readonly nint _window;
        private readonly DibBitmap _shown, _drawn;

        public Screen(nint window)
        {
            _window = window;
            User32.GetClientRect(window, out var client);
            _shown = DibBitmap.Create(client.Width, client.Height);
            _drawn = DibBitmap.Create(client.Width, client.Height);
            DrawAll(_shown);
        }

        public void ShouldMatchAFullDrawing(string step)
        {
            var dirty = Dirty(_window);
            User32.UpdateWindow(_window);
            Read(_drawn);
            for (int y = dirty.Top; y < dirty.Bottom; y++)
            {
                int start = y * _drawn.Width + dirty.Left;
                _drawn.Pixels.Slice(start, dirty.Width).CopyTo(_shown.Pixels[start..]);
            }

            DrawAll(_drawn);
            int wrong = _shown.Pixels.CommonPrefixLength(_drawn.Pixels);
            if (wrong == _shown.Pixels.Length) return;
            var (row, x) = Math.DivRem(wrong, _shown.Width);
            Assert.Fail($"{step}: en el píxel {x}, {row} de la ventana se ve {_shown.Pixels[wrong]:X8} y debería verse {_drawn.Pixels[wrong]:X8}");
        }

        private unsafe void DrawAll(DibBitmap picture)
        {
            User32.InvalidateRect(_window, null, erase: false);
            User32.UpdateWindow(_window);
            Read(picture);
        }

        private void Read(DibBitmap picture)
        {
            using var dc = new MemoryDC(picture.HBitmap);
            User32.SendMessageW(_window, WM.PRINTCLIENT, dc.Hdc, 0);
        }

        public void Dispose()
        {
            _shown.Dispose();
            _drawn.Dispose();
        }
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool GetUpdateRect(nint hwnd, RECT* rect, [MarshalAs(UnmanagedType.Bool)] bool erase);
}
