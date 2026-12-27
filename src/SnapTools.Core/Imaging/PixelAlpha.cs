using System.Numerics;
using System.Runtime.InteropServices;

namespace SnapTools.Core.Imaging;

/// <summary>
/// Conversión entre alfa premultiplicado (<see cref="PixelBuffer"/>) y directo (PNG, WebP, portapapeles).
/// Redondea en los dos sentidos: quitar y volver a poner el alfa no cambia ningún color.
/// </summary>
public static class PixelAlpha
{
    public static bool IsOpaque(ReadOnlySpan<byte> bgra)
    {
        const uint alphaMask = 0xFF000000;
        var pixels = MemoryMarshal.Cast<byte, uint>(bgra);
        var mask = new Vector<uint>(alphaMask);
        int i = 0;
        for (; i <= pixels.Length - Vector<uint>.Count; i += Vector<uint>.Count)
        {
            if ((new Vector<uint>(pixels[i..]) & mask) != mask) return false;
        }
        for (; i < pixels.Length; i++)
        {
            if (pixels[i] < alphaMask) return false;
        }
        return true;
    }

    /// <summary>Premultiplicado → directo, en el sitio.</summary>
    public static void Unpremultiply(Span<byte> bgra)
    {
        for (int i = 0; i < bgra.Length; i += 4)
        {
            byte a = bgra[i + 3];
            if (a is 0 or 255) continue;
            bgra[i] = Unpremultiply(bgra[i], a);
            bgra[i + 1] = Unpremultiply(bgra[i + 1], a);
            bgra[i + 2] = Unpremultiply(bgra[i + 2], a);
        }
    }

    /// <param name="alpha">Mayor que cero.</param>
    public static byte Unpremultiply(byte channel, byte alpha) => (byte)Math.Min(255, (channel * 255 + alpha / 2) / alpha);

    /// <summary>Directo → premultiplicado, en el sitio.</summary>
    public static void Premultiply(Span<byte> bgra)
    {
        for (int i = 0; i < bgra.Length; i += 4)
        {
            int a = bgra[i + 3];
            if (a == 255) continue;
            bgra[i] = (byte)((bgra[i] * a + 127) / 255);
            bgra[i + 1] = (byte)((bgra[i + 1] * a + 127) / 255);
            bgra[i + 2] = (byte)((bgra[i + 2] * a + 127) / 255);
        }
    }
}
