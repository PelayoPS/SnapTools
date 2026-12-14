using SnapTools.Core.Document;

namespace SnapTools.Core.Imaging;

/// <summary>
/// Filtros de censura sobre píxeles BGRA premultiplicados (CEN-01…04). Se ejecutan en la CPU sobre
/// la zona exacta: son deterministas, se prueban sin GPU y garantizan que la salida no conserva los
/// píxeles originales (§9.4 del plan).
/// <list type="bullet">
/// <item>Pixelado: cada bloque pasa a ser la media de sus píxeles más un pequeño desplazamiento
/// (±6 niveles) derivado de una semilla aleatoria de la sesión. Es invisible, pero impide comparar
/// las medias exactas con texto renderizado (ataques tipo "Depix").</item>
/// <item>Desenfoque: media por bloques pequeños (destruye el detalle fino, que es lo que
/// permitiría "deshacer" un desenfoque) + desenfoque gaussiano aproximado + reescalado suave.</item>
/// <item>Caja sólida: color uniforme.</item>
/// </list>
/// </summary>
public static class RedactionFilters
{
    /// <summary>Semilla secreta de la sesión: estable mientras se edita, impredecible desde fuera.</summary>
    private static readonly int SessionSeed = System.Security.Cryptography.RandomNumberGenerator.GetInt32(1, int.MaxValue);

    public const int PixelateJitter = 6;

    /// <summary>Aplica la censura a la zona <paramref name="area"/> de <paramref name="image"/> (recortada a la imagen).</summary>
    public static void Apply(PixelBuffer image, Geometry.PixelRect area, RedactionKind kind, float strength, ArgbColor color)
    {
        var r = area.Intersect(image.Bounds);
        if (r.IsEmpty) return;
        var span = image.Data.AsSpan(r.Y * image.Stride + r.X * 4);
        Apply(span, r.Width, r.Height, image.Stride, kind, strength, color);
    }

    /// <summary>Aplica la censura a un bloque de píxeles (<paramref name="pixels"/> empieza en la esquina superior izquierda).</summary>
    public static void Apply(Span<byte> pixels, int width, int height, int stride, RedactionKind kind, float strength, ArgbColor color)
    {
        if (width <= 0 || height <= 0) return;
        strength = Math.Clamp(strength, RedactionObject.MinStrength, RedactionObject.MaxStrength);
        switch (kind)
        {
            case RedactionKind.Pixelate:
                Pixelate(pixels, width, height, stride, Math.Max(2, (int)MathF.Round(strength)), SessionSeed);
                break;
            case RedactionKind.Blur:
                Blur(pixels, width, height, stride, strength);
                break;
            default:
                Fill(pixels, width, height, stride, color);
                break;
        }
    }

    public static void Fill(Span<byte> pixels, int width, int height, int stride, ArgbColor color)
    {
        // Opaca siempre: una caja semitransparente dejaría ver lo de debajo.
        uint value = Premultiplied(color.WithAlpha(255));
        for (int y = 0; y < height; y++)
        {
            var row = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(pixels.Slice(y * stride, width * 4));
            row.Fill(value);
        }
    }

    /// <summary>Pixelado. <paramref name="jitterSeed"/> = 0 desactiva el desplazamiento (solo para tests).</summary>
    public static void Pixelate(Span<byte> pixels, int width, int height, int stride, int block, int jitterSeed = 0)
    {
        for (int by = 0; by < height; by += block)
        {
            int bh = Math.Min(block, height - by);
            for (int bx = 0; bx < width; bx += block)
            {
                int bw = Math.Min(block, width - bx);
                long b = 0, g = 0, r = 0, a = 0;
                for (int y = by; y < by + bh; y++)
                {
                    int i = y * stride + bx * 4;
                    for (int x = 0; x < bw; x++, i += 4)
                    {
                        b += pixels[i];
                        g += pixels[i + 1];
                        r += pixels[i + 2];
                        a += pixels[i + 3];
                    }
                }
                int n = bw * bh;
                int ma = (int)((a + n / 2) / n);
                int jitter = jitterSeed == 0 ? 0 : Jitter(jitterSeed, bx / block, by / block) * ma / 255;
                byte mb = Channel(b, n, jitter, ma), mg = Channel(g, n, jitter, ma), mr = Channel(r, n, jitter, ma);
                for (int y = by; y < by + bh; y++)
                {
                    int i = y * stride + bx * 4;
                    for (int x = 0; x < bw; x++, i += 4)
                    {
                        pixels[i] = mb;
                        pixels[i + 1] = mg;
                        pixels[i + 2] = mr;
                        pixels[i + 3] = (byte)ma;
                    }
                }
            }
        }
    }

    /// <summary>
    /// Desenfoque irreversible: se reduce la zona promediando bloques de <c>factor</c> píxeles, se
    /// desenfoca la versión reducida (tres pasadas de caja ≈ gaussiano) y se amplía con
    /// interpolación bilineal.
    /// </summary>
    public static void Blur(Span<byte> pixels, int width, int height, int stride, float radius)
    {
        int factor = Math.Max(2, (int)MathF.Round(radius / 3));
        int sw = (width + factor - 1) / factor, sh = (height + factor - 1) / factor;
        var small = new float[sw * sh * 4];

        // 1. Reducción por media de bloques.
        for (int sy = 0; sy < sh; sy++)
        {
            for (int sx = 0; sx < sw; sx++)
            {
                int x0 = sx * factor, y0 = sy * factor;
                int x1 = Math.Min(width, x0 + factor), y1 = Math.Min(height, y0 + factor);
                float b = 0, g = 0, r = 0, a = 0;
                for (int y = y0; y < y1; y++)
                {
                    int i = y * stride + x0 * 4;
                    for (int x = x0; x < x1; x++, i += 4)
                    {
                        b += pixels[i];
                        g += pixels[i + 1];
                        r += pixels[i + 2];
                        a += pixels[i + 3];
                    }
                }
                float n = (x1 - x0) * (y1 - y0);
                int o = (sy * sw + sx) * 4;
                small[o] = b / n;
                small[o + 1] = g / n;
                small[o + 2] = r / n;
                small[o + 3] = a / n;
            }
        }

        // 2. Desenfoque de caja en tres pasadas sobre la versión reducida.
        int boxRadius = Math.Max(1, (int)MathF.Round(radius / factor / 1.5f));
        var temp = new float[small.Length];
        for (int pass = 0; pass < 3; pass++)
        {
            BoxHorizontal(small, temp, sw, sh, boxRadius);
            BoxVertical(temp, small, sw, sh, boxRadius);
        }

        // 3. Ampliación bilineal (centros de bloque alineados).
        for (int y = 0; y < height; y++)
        {
            float fy = Math.Clamp((y + 0.5f) / factor - 0.5f, 0, sh - 1);
            int y0 = (int)fy, y1 = Math.Min(sh - 1, y0 + 1);
            float ty = fy - y0;
            int row = y * stride;
            for (int x = 0; x < width; x++)
            {
                float fx = Math.Clamp((x + 0.5f) / factor - 0.5f, 0, sw - 1);
                int x0 = (int)fx, x1 = Math.Min(sw - 1, x0 + 1);
                float tx = fx - x0;
                int i00 = (y0 * sw + x0) * 4, i10 = (y0 * sw + x1) * 4, i01 = (y1 * sw + x0) * 4, i11 = (y1 * sw + x1) * 4;
                int o = row + x * 4;
                for (int c = 0; c < 4; c++)
                {
                    float top = small[i00 + c] + (small[i10 + c] - small[i00 + c]) * tx;
                    float bottom = small[i01 + c] + (small[i11 + c] - small[i01 + c]) * tx;
                    pixels[o + c] = (byte)Math.Clamp((int)(top + (bottom - top) * ty + 0.5f), 0, 255);
                }
                // Premultiplicado válido: ningún canal de color por encima de alfa.
                byte alpha = pixels[o + 3];
                if (pixels[o] > alpha) pixels[o] = alpha;
                if (pixels[o + 1] > alpha) pixels[o + 1] = alpha;
                if (pixels[o + 2] > alpha) pixels[o + 2] = alpha;
            }
        }
    }

    private static byte Channel(long sum, int n, int jitter, int alpha) => (byte)Math.Clamp((int)((sum + n / 2) / n) + jitter, 0, alpha);

    /// <summary>Desplazamiento pseudoaleatorio en [−6, 6] por bloque (hash de la semilla y la posición).</summary>
    private static int Jitter(int seed, int bx, int by)
    {
        uint h = (uint)seed;
        h ^= (uint)bx * 0x9E3779B1u;
        h = (h ^ (h >> 15)) * 0x85EBCA77u;
        h ^= (uint)by * 0xC2B2AE3Du;
        h = (h ^ (h >> 13)) * 0x27D4EB2Fu;
        h ^= h >> 16;
        return (int)(h % (2 * PixelateJitter + 1)) - PixelateJitter;
    }

    private static void BoxHorizontal(float[] src, float[] dst, int w, int h, int r)
    {
        float scale = 1f / (2 * r + 1);
        for (int y = 0; y < h; y++)
        {
            int row = y * w * 4;
            for (int c = 0; c < 4; c++)
            {
                float sum = 0;
                for (int k = -r; k <= r; k++) sum += src[row + Math.Clamp(k, 0, w - 1) * 4 + c];
                for (int x = 0; x < w; x++)
                {
                    dst[row + x * 4 + c] = sum * scale;
                    sum += src[row + Math.Min(w - 1, x + r + 1) * 4 + c] - src[row + Math.Max(0, x - r) * 4 + c];
                }
            }
        }
    }

    private static void BoxVertical(float[] src, float[] dst, int w, int h, int r)
    {
        float scale = 1f / (2 * r + 1);
        for (int x = 0; x < w; x++)
        {
            for (int c = 0; c < 4; c++)
            {
                int col = x * 4 + c;
                float sum = 0;
                for (int k = -r; k <= r; k++) sum += src[Math.Clamp(k, 0, h - 1) * w * 4 + col];
                for (int y = 0; y < h; y++)
                {
                    dst[y * w * 4 + col] = sum * scale;
                    sum += src[Math.Min(h - 1, y + r + 1) * w * 4 + col] - src[Math.Max(0, y - r) * w * 4 + col];
                }
            }
        }
    }

    private static uint Premultiplied(ArgbColor c)
    {
        uint b = (uint)(c.B * c.A + 127) / 255, g = (uint)(c.G * c.A + 127) / 255, r = (uint)(c.R * c.A + 127) / 255;
        return b | (g << 8) | (r << 16) | ((uint)c.A << 24);
    }
}
