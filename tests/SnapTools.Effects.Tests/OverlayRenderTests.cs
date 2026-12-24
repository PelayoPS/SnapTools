using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using Shouldly;
using SnapTools.Capture;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.Geometry;
using SnapTools.Core.Imaging;
using SnapTools.Interop;
using SnapTools.Overlay;

namespace SnapTools.Effects.Tests;

/// <summary>
/// El overlay, dibujado de verdad sobre una pantalla simulada y en un escritorio de Windows aparte (no se
/// ve). Las etiquetas y la lupa salieron cortadas durante cuatro fases sin que ninguna prueba lo notara.
/// </summary>
public sealed unsafe partial class OverlayRenderTests
{
    private const string DesktopName = "SnapTools.Overlay.Tests";
    private const uint Background = 0x202020; // fondo de las etiquetas

    [Theory]
    [InlineData(96)]
    [InlineData(120)]
    [InlineData(144)]
    [InlineData(192)]
    public void Texts_are_not_clipped_at_any_scale(uint dpi) => OnHiddenDesktop(() =>
    {
        var bounds = new PixelRect(0, 0, 1200, 900);
        var monitor = new MonitorInfo(1, "simulado", bounds, bounds, IsPrimary: true, dpi);
        var window = new WindowInfo(1, "Ventana", "clase", 1, new PixelRect(600, 400, 500, 300), IsMinimized: false);
        var white = new PixelBuffer(bounds.Width, bounds.Height);
        white.Data.AsSpan().Fill(255);
        var overlay = new SelectionOverlay();
        overlay.Show(new ScreenSnapshot([new MonitorCapture(monitor, DibBitmap.FromPixelBuffer(white))], [window]), new OverlayOptions(), PerfTimer.Start());
        overlay.OnKeyDown(VK.TAB); // selecciona la ventana

        var hwnd = User32.FindWindowW("SnapTools.Overlay", null);
        User32.UpdateWindow(hwnd);
        using var picture = DibBitmap.Create(bounds.Width, bounds.Height);
        using (var dc = new MemoryDC(picture.HBitmap)) User32.SendMessageW(hwnd, WM.PRINTCLIENT, dc.Hdc, 0);

        Ink(picture, overlay.LabelRect()).ShouldBe(Reference("500 × 300", monitor.Scale), "tamaño de la selección");
        var magnifier = overlay.MagnifierRect();
        int zoom = magnifier.Width, line = (magnifier.Height - zoom) / 3;
        PixelRect Line(int i) => new(magnifier.X, magnifier.Y + zoom + i * line, magnifier.Width, line);
        Ink(picture, Line(0)).ShouldBe(Reference($"{overlay.Cursor.X}, {overlay.Cursor.Y}", monitor.Scale), "coordenadas");
        Ink(picture, Line(2)).ShouldBe(Reference("255, 255, 255", monitor.Scale), "color RGB");

        overlay.OnKeyDown(VK.ESCAPE);
    });

    /// <summary>Tamaño de ese texto con sitio de sobra: es el que debe tener dentro del overlay.</summary>
    private static (int Width, int Height) Reference(string text, double scale)
    {
        using var picture = DibBitmap.Create(600, 100);
        using var dc = new MemoryDC(picture.HBitmap);
        var all = new RECT(0, 0, picture.Width, picture.Height);
        var font = GdiKit.Font(scale, 13, bold: true);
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

    /// <summary>Las ventanas del overlay taparían la pantalla de quien ejecuta los tests.</summary>
    private static void OnHiddenDesktop(Action test)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            var desktop = CreateDesktopW(DesktopName, 0, 0, 0, 0x10000000 /* GENERIC_ALL */, 0);
            try
            {
                if (desktop == 0 || !SetThreadDesktop(desktop)) throw new System.ComponentModel.Win32Exception();
                test();
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }
            finally
            {
                CloseDesktop(desktop);
            }
        });
        thread.Start();
        thread.Join();
        failure?.Throw();
    }

    [LibraryImport("user32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateDesktopW(string name, nint device, nint mode, uint flags, uint access, nint security);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetThreadDesktop(nint desktop);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseDesktop(nint desktop);
}
