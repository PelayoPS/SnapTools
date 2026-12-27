using System.Runtime.InteropServices;
using SnapTools.Core.Document;

namespace SnapTools.Core.Imaging;

/// <summary>
/// Censura sobre píxeles BGRA premultiplicados, en la CPU y sobre la zona exacta. Ningún tipo lee lo que hay debajo: el
/// resultado depende solo del color, la intensidad y la posición, así que no queda nada que deshacer ni que adivinar.
/// <list type="bullet">
/// <item>Caja sólida: color uniforme.</item>
/// <item>Pixelado: mosaico de tonos del color.</item>
/// <item>Desenfoque: manchas suaves de tonos del color.</item>
/// </list>
/// Un pixelado o un desenfoque de verdad (medias de los píxeles) conserva la forma aproximada: conociendo la letra y su
/// tamaño se pueden probar textos hasta dar con el que encaja, aunque se añada ruido.
/// </summary>
public static class RedactionFilters
{
    /// <summary>Cuánto se aclara (o se oscurece, si el color es claro) el tono más alejado del color elegido.</summary>
    private const float MaxShade = 0.4f;

    /// <summary>Aplica la censura a la zona <paramref name="area"/> de <paramref name="image"/> (recortada a la imagen).</summary>
    public static void Apply(PixelBuffer image, Geometry.PixelRect area, RedactionKind kind, float strength, ArgbColor color)
    {
        var r = area.Intersect(image.Bounds);
        if (r.IsEmpty) return;
        var span = image.Data.AsSpan(r.Y * image.Stride + r.X * 4);
        Apply(span, r.Width, r.Height, image.Stride, kind, strength, color);
    }

    /// <summary>Tapa un bloque de píxeles (<paramref name="pixels"/> empieza en la esquina superior izquierda). Solo escribe en él.</summary>
    public static void Apply(Span<byte> pixels, int width, int height, int stride, RedactionKind kind, float strength, ArgbColor color)
    {
        if (width <= 0 || height <= 0) return;
        int cell = Math.Max(2, (int)MathF.Round(Math.Clamp(strength, RedactionObject.MinStrength, RedactionObject.MaxStrength)));
        color = color.WithAlpha(255); // opaca siempre: una censura semitransparente dejaría ver lo de debajo
        bool dark = color.R * 299 + color.G * 587 + color.B * 114 < 128_000;
        for (int y = 0; y < height; y++)
        {
            var row = MemoryMarshal.Cast<byte, uint>(pixels.Slice(y * stride, width * 4));
            switch (kind)
            {
                case RedactionKind.Pixelate:
                    if (y % cell != 0) MemoryMarshal.Cast<byte, uint>(pixels.Slice((y - 1) * stride, width * 4)).CopyTo(row); // misma fila de bloques
                    else for (int x = 0; x < width; x++) row[x] = x % cell == 0 ? Shade(color, dark, Noise(x / cell, y / cell)) : row[x - 1];
                    break;
                case RedactionKind.Blur:
                    BlurRow(row, y, cell, color, dark);
                    break;
                default:
                    row.Fill(color.ToBgra());
                    break;
            }
        }
    }

    /// <summary>El color, llevado hacia el blanco o el negro en proporción a <paramref name="amount"/> (0 a 1).</summary>
    private static uint Shade(ArgbColor color, bool lighten, float amount)
    {
        byte Mix(byte c) => (byte)(c + ((lighten ? 255 : 0) - c) * amount * MaxShade + 0.5f);
        return ArgbColor.FromRgb(Mix(color.R), Mix(color.G), Mix(color.B)).ToBgra();
    }

    /// <summary>Una fila de ruido entre los cuatro puntos más cercanos de la cuadrícula, sin esquinas a la vista.</summary>
    private static void BlurRow(Span<uint> row, int y, int cell, ArgbColor color, bool dark)
    {
        float fy = (float)y / cell;
        int y0 = (int)fy, left = -1;
        float ty = Ease(fy - y0);
        float topLeft = 0, topRight = 0, bottomLeft = 0, bottomRight = 0;
        for (int x = 0; x < row.Length; x++)
        {
            float fx = (float)x / cell;
            int x0 = (int)fx;
            if (x0 != left) // los puntos solo cambian al pasar de una celda a otra
            {
                left = x0;
                (topLeft, topRight) = (Noise(x0, y0), Noise(x0 + 1, y0));
                (bottomLeft, bottomRight) = (Noise(x0, y0 + 1), Noise(x0 + 1, y0 + 1));
            }
            float tx = Ease(fx - x0);
            row[x] = Shade(color, dark, float.Lerp(float.Lerp(topLeft, topRight, tx), float.Lerp(bottomLeft, bottomRight, tx), ty));
        }

        static float Ease(float t) => t * t * (3 - 2 * t);
    }

    /// <summary>
    /// Valor entre 0 y 1 que parece al azar pero depende solo de la posición: la censura no cambia al editar ni al reabrir
    /// el proyecto. No hace falta que sea secreto, porque no sale de lo que tapa.
    /// </summary>
    private static float Noise(int x, int y)
    {
        uint h = (uint)x * 0x9E3779B1u;
        h = (h ^ (h >> 15)) * 0x85EBCA77u;
        h ^= (uint)(y + 1) * 0xC2B2AE3Du;
        h = (h ^ (h >> 13)) * 0x27D4EB2Fu;
        h ^= h >> 16;
        return (h & 0xFFFF) / 65535f;
    }
}
