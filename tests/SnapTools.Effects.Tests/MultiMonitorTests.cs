using Shouldly;
using SnapTools.Capture;
using SnapTools.Core.Geometry;
using SnapTools.Core.Imaging;
using SnapTools.Interop;
using SnapTools.Overlay;

namespace SnapTools.Effects.Tests;

/// <summary>
/// Captura con varios monitores simulados, de distinta resolución, escala y posición. Cada píxel tiene un color que
/// depende de su monitor y su sitio: si algo se desplaza, se escala o sale de otro monitor, se nota.
/// </summary>
[Collection(HiddenDesktop.Collection)]
public sealed class MultiMonitorTests
{
    private static readonly Dictionary<string, (PixelRect Bounds, uint Dpi)[]> s_layouts = new()
    {
        ["portátil 1080p al 150 % y 4K al 100 % a la derecha"] = [(new(0, 0, 1920, 1080), 144), (new(1920, 0, 3840, 2160), 96)],
        ["secundario a la izquierda, en negativo"] = [(new(0, 0, 2560, 1440), 120), (new(-1920, 200, 1920, 1080), 96)],
        ["secundario encima, en negativo"] = [(new(0, 0, 1920, 1080), 96), (new(-320, -1440, 2560, 1440), 144)],
        ["vertical a la izquierda"] = [(new(0, 0, 1920, 1080), 96), (new(-1080, -420, 1080, 1920), 120)],
        ["tres distintos, con huecos"] = [(new(0, 0, 1920, 1080), 96), (new(1920, 0, 3840, 2160), 192), (new(5760, 300, 1280, 720), 96)],
        ["en diagonal, el principal en medio"] = [(new(0, 0, 1920, 1080), 144), (new(1920, 1080, 1280, 1024), 96), (new(-1366, -768, 1366, 768), 120)],
    };

    public static TheoryData<string> Layouts => [.. s_layouts.Keys];

    private static OverlayStage Open(string layout, OverlayMode mode = OverlayMode.Region)
    {
        var monitors = s_layouts[layout];
        var stage = new OverlayStage(new OverlayOptions(mode, SnapToEdges: false), monitors[0].Bounds.Center, [], monitors);
        for (int i = 0; i < monitors.Length; i++)
        {
            var bitmap = stage.Snapshot.Monitors[i].Bitmap;
            var pixels = bitmap.Pixels;
            for (int p = 0; p < pixels.Length; p++) pixels[p] = Color(i, p % bitmap.Width, p / bitmap.Width);
        }
        return stage;
    }

    private static uint Color(int monitor, int x, int y) =>
        ((uint)x * 73856093u ^ (uint)y * 19349663u ^ (uint)(monitor + 1) * 83492791u) & 0xFFFFFF;

    /// <summary>Primer y último píxel, otras dos esquinas y el centro de cada monitor.</summary>
    private static IEnumerable<PixelPoint> Points(PixelRect m) =>
        [m.TopLeft, new(m.Right - 1, m.Bottom - 1), new(m.Right - 1, m.Top), new(m.Left, m.Bottom - 1), m.Center];

    private static void ShouldBeTheScreen(PixelBuffer image, PixelRect region, string layout)
    {
        (image.Width, image.Height).ShouldBe((region.Width, region.Height));
        var monitors = s_layouts[layout];
        var pixels = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(image.Data);
        for (int y = 0; y < region.Height; y++)
        {
            for (int x = 0; x < region.Width; x++)
            {
                var p = new PixelPoint(region.X + x, region.Y + y);
                uint expected = 0; // sin monitor: transparente
                for (int i = 0; i < monitors.Length; i++)
                {
                    var b = monitors[i].Bounds;
                    if (b.Contains(p)) expected = 0xFF000000 | Color(i, p.X - b.X, p.Y - b.Y);
                }
                uint actual = pixels[y * region.Width + x];
                if (actual != expected) Assert.Fail($"{layout}: en {p} sale {actual:X8} y debería salir {expected:X8}");
            }
        }
    }

    [Theory]
    [MemberData(nameof(Layouts))]
    public void Each_monitor_and_all_of_them_come_out_pixel_by_pixel(string layout) => HiddenDesktop.Run(() =>
    {
        var monitors = s_layouts[layout];
        foreach (var (key, kind) in new[] { ('3', CaptureKind.Screen), ('4', CaptureKind.AllScreens) })
        {
            foreach (var m in monitors)
            {
                using var stage = Open(layout);
                var snapshot = stage.Snapshot;
                stage.MoveTo(m.Bounds.Center);
                stage.Overlay.OnKeyDown(key);
                var result = stage.Result.ShouldNotBeNull();
                result.Kind.ShouldBe(kind);
                result.Region.ShouldBe(kind == CaptureKind.Screen ? m.Bounds : snapshot.VirtualBounds);
                var image = snapshot.Extract(result.Region);
                if (kind == CaptureKind.Screen) image.SourceDpi.ShouldBe(m.Dpi);
                ShouldBeTheScreen(image, result.Region, layout);
                if (kind == CaptureKind.AllScreens) break; // da igual dónde esté el ratón
            }
        }
    });

    [Theory]
    [MemberData(nameof(Layouts))]
    public void Dragging_between_monitors_selects_exactly_what_is_between_the_two_points(string layout) => HiddenDesktop.Run(() =>
    {
        using var stage = Open(layout);
        var monitors = s_layouts[layout];
        var points = monitors.SelectMany(m => Points(m.Bounds)).ToList();
        foreach (var from in points)
        {
            foreach (var to in points.Where(p => Math.Abs(p.X - from.X) > 20 && Math.Abs(p.Y - from.Y) > 20))
            {
                stage.MoveTo(from);
                stage.Press();
                stage.MoveTo(to);
                stage.Release();
                stage.Overlay.Selection.ShouldBe(PixelRect.FromEdges(Math.Min(from.X, to.X), Math.Min(from.Y, to.Y),
                    Math.Max(from.X, to.X) + 1, Math.Max(from.Y, to.Y) + 1), $"de {from} a {to}");
                stage.Overlay.OnRightUp(); // quita la selección
                stage.Result.ShouldBeNull();
            }
        }

        foreach (var a in monitors)
        {
            foreach (var b in monitors.Where(b => b != a))
            {
                // Desplazado: en algunas disposiciones los dos centros están alineados y no habría región.
                var region = PixelRect.FromPoints(a.Bounds.Center, b.Bounds.Center.Offset(37, 53));
                ShouldBeTheScreen(stage.Snapshot.Extract(region), region, layout);
            }
        }
    });

    [Theory]
    [MemberData(nameof(Layouts))]
    public void Color_and_monitor_under_the_mouse_are_right_everywhere(string layout) => HiddenDesktop.Run(() =>
    {
        using var stage = Open(layout, OverlayMode.Window);
        var monitors = s_layouts[layout];
        for (int i = 0; i < monitors.Length; i++)
        {
            var b = monitors[i].Bounds;
            foreach (var p in Points(b))
            {
                stage.MoveTo(p);
                (stage.Snapshot.PixelAt(p) & 0xFFFFFF).ShouldBe(Color(i, p.X - b.X, p.Y - b.Y));
                stage.Overlay.HoverRect.ShouldBe(b);
                stage.Overlay.ScaleAt(p).ShouldBe(monitors[i].Dpi / 96.0);
            }
        }
    });

    /// <summary>Las barras, las etiquetas y la lupa tienen que verse enteras en un solo monitor.</summary>
    [Theory]
    [MemberData(nameof(Layouts))]
    public void Bars_labels_and_magnifier_are_always_visible(string layout) => HiddenDesktop.Run(() =>
    {
        using var stage = Open(layout);
        var overlay = stage.Overlay;
        var monitors = s_layouts[layout];
        var points = monitors.SelectMany(m => Points(m.Bounds)).ToList();
        var hidden = new List<string>();

        // Lo de una selección, además, en un monitor en el que se vea parte de ella.
        void Check(string what, PixelRect r, string when)
        {
            if (!r.IsEmpty && !monitors.Any(m => m.Bounds.Contains(r) && (!overlay.HasSelection || m.Bounds.IntersectsWith(overlay.Selection)))) hidden.Add($"{what} en {r}, {when}");
        }

        foreach (var from in points)
        {
            stage.MoveTo(from);
            Check("barra de modos", overlay.ModeBar().Bounds, $"ratón en {from}");
            Check("ayuda", overlay.HintRect(), $"ratón en {from}");
            Check("lupa", overlay.MagnifierRect(), $"ratón en {from}");
            foreach (var to in points.Where(p => Math.Abs(p.X - from.X) > 20 && Math.Abs(p.Y - from.Y) > 20))
            {
                stage.MoveTo(from);
                stage.Press();
                stage.MoveTo(to);
                stage.Release();
                var when = $"selección {overlay.Selection}";
                overlay.QuickBarVisible.ShouldBeTrue();
                Check("barra rápida", overlay.QuickBar().Bounds, when);
                Check("tamaño", overlay.LabelRect(), when);
                overlay.OnRightUp();
            }
        }
        hidden.Distinct().ShouldBeEmpty();
    });
}
