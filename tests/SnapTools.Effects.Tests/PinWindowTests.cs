using System.Runtime.InteropServices;
using Shouldly;
using SnapTools.Core.Geometry;
using SnapTools.Core.Imaging;
using SnapTools.Interop;
using SnapTools.Overlay;

namespace SnapTools.Effects.Tests;

/// <summary>Una imagen fijada, dibujada de verdad en el escritorio aparte.</summary>
[Collection(HiddenDesktop.Collection)]
public sealed partial class PinWindowTests
{
    private const int Width = 60, Height = 40;

    /// <summary>La ventana no es transparente: sin fondo, la sombra y las esquinas redondeadas se verían negras.</summary>
    [Fact]
    public void Transparent_parts_are_shown_on_white_but_copied_as_they_are() => HiddenDesktop.Run(() =>
    {
        const uint Shadow = 0x80000000, Blue = 0xFF0000FF; // negro a medias y azul, con el alfa ya aplicado
        var image = new PixelBuffer(Width, Height);
        var pixels = MemoryMarshal.Cast<byte, uint>(image.Data.AsSpan());
        pixels[At(20, 20)] = Shadow;
        pixels[At(30, 20)] = Blue;

        PixelBuffer? copied = null;
        using var pin = new PinWindow(image, new PixelRect(100, 100, Width, Height), new PinActions(Copy: i => copied = i, Save: _ => { }, Edit: _ => { }));
        using var picture = DibBitmap.Create(Width, Height);
        using (var dc = new MemoryDC(picture.HBitmap))
        {
            User32.SendMessageW(pin.Handle, WM.PRINTCLIENT, dc.Hdc, 0);
        }
        (picture.Pixels[At(10, 20)] & 0xFFFFFF).ShouldBe(0xFFFFFFu, "transparente");
        (picture.Pixels[At(20, 20)] & 0xFFFFFF).ShouldBe(0x7F7F7Fu, "sombra");
        (picture.Pixels[At(30, 20)] & 0xFFFFFF).ShouldBe(0x0000FFu, "opaco");

        PressCtrlC(pin.Handle);
        copied.ShouldNotBeNull();
        copied.GetPixel(10, 20).ShouldBe(0u);
        copied.GetPixel(20, 20).ShouldBe(Shadow);
        copied.GetPixel(30, 20).ShouldBe(Blue);
    });

    /// <summary>
    /// Ampliada, la ventana no pasa del tamaño de la pantalla, pero se ve y se maneja como si estuviera entera:
    /// el zoom no mueve el punto que hay bajo el ratón y, al arrastrar, ese punto lo sigue.
    /// </summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(-300, 40)] // con un monitor a la izquierda del principal
    public void A_zoomed_image_uses_a_window_no_bigger_than_the_screen(int screenX, int screenY) => HiddenDesktop.Run(() =>
    {
        var screen = new PixelRect(screenX, screenY, 1000, 700);
        var cursor = new PixelPoint(screen.X + 420, screen.Y + 330);
        using var pin = new PinWindow(PositionImage(400, 300), new PixelRect(screen.X + 300, screen.Y + 200, 400, 300), s_noActions)
        {
            WorkAreas = () => [screen],
            CursorPosition = () => cursor,
        };
        PixelPoint UnderCursor() => Shown(pin, cursor);
        void ShouldShow(PixelPoint expected, string step)
        {
            var (x, y) = UnderCursor();
            Math.Abs(x - expected.X).ShouldBeLessThanOrEqualTo(1, step);
            Math.Abs(y - expected.Y).ShouldBeLessThanOrEqualTo(1, step);
            var window = WindowOf(pin);
            window.Width.ShouldBeLessThanOrEqualTo(screen.Width, step);
            window.Height.ShouldBeLessThanOrEqualTo(screen.Height, step);
            // Ningún trozo de pantalla en el que cae la imagen se queda sin ella.
            window.Intersect(screen).ShouldBe(pin.Frame.Intersect(screen), step);
        }
        void Drag(params PixelPoint[] to)
        {
            var grabbed = UnderCursor();
            User32.SendMessageW(pin.Handle, WM.NCLBUTTONDOWN, HT.CAPTION, 0);
            foreach (var p in to)
            {
                cursor = p;
                User32.SendMessageW(pin.Handle, WM.MOUSEMOVE, 0, 0);
                ShouldShow(grabbed, $"arrastrar a {p}");
            }
            User32.SendMessageW(pin.Handle, WM.LBUTTONUP, 0, 0);
        }

        var point = UnderCursor();
        point.ShouldBe(new PixelPoint(120, 130));
        for (int i = 0; i < 25; i++)
        {
            Wheel(pin, 120, cursor);
            ShouldShow(point, $"ampliar, {pin.Frame.Width} px");
        }
        pin.Frame.Width.ShouldBe(3200, "llega al 800 %");

        // Hasta que se ve el borde izquierdo de la imagen, y después el derecho.
        PixelPoint Inside(int x, int y) => new(screen.X + x, screen.Y + y);
        Drag(Inside(700, 500), Inside(980, 680));
        while (pin.Frame.X <= screen.X)
        {
            cursor = Inside(20, 20);
            Drag(Inside(500, 400), Inside(980, 680));
        }
        while (pin.Frame.Right >= screen.Right)
        {
            cursor = Inside(980, 680);
            Drag(Inside(500, 400), Inside(20, 60));
        }

        cursor = Inside(30, 80);
        point = UnderCursor();
        while (pin.Frame.Width > 400)
        {
            Wheel(pin, -120, cursor);
            ShouldShow(point, $"reducir, {pin.Frame.Width} px");
        }
        WindowOf(pin).ShouldBe(pin.Frame, "vuelve a caber entera");
    });

    /// <summary>Dos monitores, cada uno con su barra de tareas abajo y de distinta altura.</summary>
    [Fact]
    public void An_enlarged_image_never_covers_a_taskbar() => HiddenDesktop.Run(() =>
    {
        PixelRect left = new(0, 0, 800, 560), right = new(800, 0, 1000, 700);
        var cursor = new PixelPoint(500, 350);
        using var pin = new PinWindow(PositionImage(400, 300), new PixelRect(300, 200, 400, 300), s_noActions)
        {
            WorkAreas = () => [left, right],
            CursorPosition = () => cursor,
        };
        void ShouldRespectTaskbars(string step)
        {
            for (int y = 5; y < 760; y += 15)
            {
                for (int x = 5; x < 1800; x += 45)
                {
                    var p = new PixelPoint(x, y);
                    bool free = left.Contains(p) || right.Contains(p);
                    IsShown(pin, p).ShouldBe(free && pin.Frame.Contains(p), $"{step}: {p}");
                }
            }
        }

        ShouldRespectTaskbars("tamaño real");
        pin.Filled.ShouldBeNull();
        for (int i = 0; i < 25; i++)
        {
            Wheel(pin, 120, cursor);
            ShouldRespectTaskbars($"ampliar a {pin.Frame.Width} px");
        }
        pin.Filled.ShouldNotBeNull();

        User32.SendMessageW(pin.Handle, WM.NCLBUTTONDOWN, HT.CAPTION, 0);
        cursor = new PixelPoint(900, 500);
        User32.SendMessageW(pin.Handle, WM.MOUSEMOVE, 0, 0);
        User32.SendMessageW(pin.Handle, WM.LBUTTONUP, 0, 0);
        ShouldRespectTaskbars("arrastrar");

        while (pin.Frame.Width > 400) Wheel(pin, -120, cursor);
        ShouldRespectTaskbars("reducir");
        pin.Filled.ShouldBeNull();
    });

    /// <summary>Puesta sobre la barra de tareas, una imagen pequeña se sigue viendo: si no, se perdería.</summary>
    [Fact]
    public void A_small_image_on_the_taskbar_stays_visible() => HiddenDesktop.Run(() =>
    {
        using var pin = new PinWindow(PositionImage(200, 30), new PixelRect(100, 710, 200, 30), s_noActions)
        {
            WorkAreas = () => [new PixelRect(0, 0, 1000, 700)],
        };
        User32.SendMessageW(pin.Handle, WM.KEYDOWN, VK.RIGHT, 0);
        pin.Frame.ShouldBe(new PixelRect(101, 710, 200, 30));
        IsShown(pin, new PixelPoint(150, 725)).ShouldBeTrue();
    });

    /// <summary>Esc mientras se arrastra devuelve la imagen a su sitio; si no, la cierra.</summary>
    [Fact]
    public void Escape_while_dragging_puts_the_image_back() => HiddenDesktop.Run(() =>
    {
        var cursor = new PixelPoint(500, 350);
        using var pin = new PinWindow(PositionImage(400, 300), new PixelRect(300, 200, 400, 300), s_noActions)
        {
            WorkAreas = () => [new PixelRect(0, 0, 1000, 700)],
            CursorPosition = () => cursor,
        };
        for (int i = 0; i < 15; i++) Wheel(pin, 120, cursor);
        var before = pin.Frame;
        User32.SendMessageW(pin.Handle, WM.NCLBUTTONDOWN, HT.CAPTION, 0);
        cursor = new PixelPoint(100, 100);
        User32.SendMessageW(pin.Handle, WM.MOUSEMOVE, 0, 0);
        pin.Frame.ShouldBe(before.Offset(-400, -250));

        User32.SendMessageW(pin.Handle, WM.KEYDOWN, VK.ESCAPE, 0);
        pin.Frame.ShouldBe(before);
        User32.SendMessageW(pin.Handle, WM.MOUSEMOVE, 0, 0);
        pin.Frame.ShouldBe(before, "ya no se arrastra");

        User32.SendMessageW(pin.Handle, WM.KEYDOWN, VK.ESCAPE, 0);
        pin.IsCreated.ShouldBeFalse();
    });

    /// <summary>Una imagen opaca no se guarda aparte: lo que se copia sale de lo que se ve y tiene que ser idéntico.</summary>
    [Theory]
    [InlineData(255)]
    [InlineData(100)]
    public void Copying_gives_back_the_pinned_image(byte alpha) => HiddenDesktop.Run(() =>
    {
        var plain = PositionImage(400, 300);
        plain.SetPixel(20, 10, (uint)alpha << 24);
        var image = new PixelBuffer(400, 300, plain.Data) { SourceDpi = 144 };
        var original = image.Clone();
        bool closed = false;
        using (var pin = new PinWindow(image, new PixelRect(300, 200, 400, 300), s_noActions with { Closed = () => closed = true }))
        {
            var copy = pin.Image();
            (copy.Width, copy.Height, copy.SourceDpi).ShouldBe((400, 300, 144.0));
            copy.Data.AsSpan().SequenceEqual(original.Data).ShouldBeTrue();
            closed.ShouldBeFalse();
        }
        closed.ShouldBeTrue();
    });

    [Fact]
    public void Each_menu_entry_does_what_it_says() => HiddenDesktop.Run(() =>
    {
        var done = new List<string>();
        var actions = new PinActions(_ => done.Add("copiar"), _ => done.Add("guardar"), _ => done.Add("editar"), () => done.Add("cerrar"));
        using var pin = new PinWindow(PositionImage(400, 300), new PixelRect(300, 200, 400, 300), actions);

        Choose(pin, VK.DOWN);
        Choose(pin, VK.DOWN, VK.DOWN);
        Choose(pin, VK.DOWN, VK.DOWN, VK.DOWN);
        done.ShouldBe(["copiar", "guardar", "editar"]);

        Opacity(pin).ShouldBe(255);
        Choose(pin, VK.DOWN, VK.DOWN, VK.DOWN, VK.DOWN, VK.RIGHT, VK.DOWN, VK.DOWN); // submenú: 100, 80, 60 %
        Opacity(pin).ShouldBe(60 * 255 / 100);

        Wheel(pin, 120, new PixelPoint(500, 350));
        WindowOf(pin).Width.ShouldNotBe(400);
        Choose(pin, VK.DOWN, VK.DOWN, VK.DOWN, VK.DOWN, VK.DOWN);
        WindowOf(pin).Width.ShouldBe(400);

        Choose(pin, VK.DOWN, VK.DOWN, VK.DOWN, VK.DOWN, VK.DOWN, VK.DOWN);
        done[^1].ShouldBe("cerrar");
    });

    /// <summary>Clic derecho en la imagen: abre el menú y pulsa esas teclas y después Intro. Las teclas esperan en la cola: el menú las lee al abrirse.</summary>
    private static void Choose(PinWindow pin, params int[] keys)
    {
        const uint CancelMode = 0x001F;
        var window = pin.Handle;
        foreach (int key in keys) User32.PostMessageW(window, WM.KEYDOWN, key, 0);
        User32.PostMessageW(window, WM.KEYDOWN, VK.RETURN, 0);
        using var rescue = new Timer(_ => User32.PostMessageW(window, CancelMode, 0, 0), null, 5000, Timeout.Infinite); // que no espere para siempre
        var at = WindowOf(pin);
        nint point = (at.Y + 20) << 16 | (at.X + 20);
        User32.SendMessageW(window, WM.NCRBUTTONDOWN, HT.CAPTION, point);
        User32.SendMessageW(window, WM.NCRBUTTONUP, HT.CAPTION, point);
    }

    private static unsafe int Opacity(PinWindow pin)
    {
        byte alpha;
        GetLayeredWindowAttributes(pin.Handle, null, &alpha, null).ShouldBeTrue();
        return alpha;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool GetLayeredWindowAttributes(nint hwnd, uint* key, byte* alpha, uint* flags);

    private static readonly PinActions s_noActions = new(_ => { }, _ => { }, _ => { });

    /// <summary>El color de cada píxel es su posición.</summary>
    private static PixelBuffer PositionImage(int width, int height)
    {
        var image = new PixelBuffer(width, height);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++) image.SetPixel(x, y, 0xFF000000u | (uint)(y << 12 | x));
        }
        return image;
    }

    /// <summary>Qué píxel de la imagen se ve en ese punto de la pantalla.</summary>
    private static PixelPoint Shown(PinWindow pin, PixelPoint at)
    {
        var window = WindowOf(pin);
        window.Contains(at).ShouldBeTrue($"{at} fuera de la ventana {window}");
        using var picture = DibBitmap.Create(window.Width, window.Height);
        using (var dc = new MemoryDC(picture.HBitmap)) User32.SendMessageW(pin.Handle, WM.PRINTCLIENT, dc.Hdc, 0);
        uint color = picture.Pixels[(at.Y - window.Y) * window.Width + at.X - window.X] & 0xFFFFFF;
        return new PixelPoint((int)(color & 0xFFF), (int)(color >> 12));
    }

    /// <summary>Si la ventana ocupa ese punto de la pantalla, contando el recorte.</summary>
    private static bool IsShown(PinWindow pin, PixelPoint at)
    {
        var window = WindowOf(pin);
        if (!window.Contains(at)) return false;
        var region = Gdi32.CreateRectRgn(0, 0, 0, 0);
        try
        {
            // 0 = sin recorte, pero también que Windows no ha podido leerlo en ese momento: se insiste.
            for (int i = 0; i < 10; i++)
            {
                if (GetWindowRgn(pin.Handle, region) != 0) return PtInRegion(region, at.X - window.X, at.Y - window.Y);
            }
            return true;
        }
        finally
        {
            Gdi32.DeleteObject(region);
        }
    }

    [LibraryImport("user32.dll")]
    private static partial int GetWindowRgn(nint hwnd, nint region);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PtInRegion(nint region, int x, int y);

    private static PixelRect WindowOf(PinWindow pin)
    {
        User32.GetWindowRect(pin.Handle, out var r);
        return r.ToPixelRect();
    }

    private static void Wheel(PinWindow pin, int delta, PixelPoint at) =>
        User32.SendMessageW(pin.Handle, WM.MOUSEWHEEL, delta << 16, (nint)(at.Y << 16 | at.X & 0xFFFF));

    private static int At(int x, int y) => y * Width + x;

    /// <summary>El estado de las teclas es el de este hilo: el teclado de verdad no se toca.</summary>
    private static unsafe void PressCtrlC(nint window)
    {
        var keys = stackalloc byte[256];
        new Span<byte>(keys, 256).Clear();
        keys[VK.CONTROL] = 0x80;
        SetKeyboardState(keys);
        User32.SendMessageW(window, WM.KEYDOWN, VK.KEY_C, 0);
        keys[VK.CONTROL] = 0;
        SetKeyboardState(keys);
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool SetKeyboardState(byte* keys);
}
