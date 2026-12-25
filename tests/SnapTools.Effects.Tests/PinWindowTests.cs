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
