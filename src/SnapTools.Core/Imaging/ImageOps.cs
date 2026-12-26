namespace SnapTools.Core.Imaging;

/// <summary>Operación de orientación de la imagen.</summary>
public enum OrientationOp { RotateRight, RotateLeft, Rotate180, FlipHorizontal, FlipVertical }

/// <summary>
/// Operaciones de imagen en CPU sobre BGRA premultiplicado: rotar, voltear y redimensionar.
/// Siempre devuelven una imagen nueva.
/// </summary>
public static class ImageOps
{
    public static PixelBuffer Apply(PixelBuffer image, OrientationOp op)
    {
        int w = image.Width, h = image.Height;
        bool swap = op is OrientationOp.RotateRight or OrientationOp.RotateLeft;
        var result = new PixelBuffer(swap ? h : w, swap ? w : h) { SourceDpi = image.SourceDpi };
        var src = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(image.Data);
        var dst = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(result.Data.AsSpan());
        int rw = result.Width;
        // Dónde va el primer píxel y cuánto se avanza en el destino por cada columna y cada fila del origen.
        var (first, stepX, stepY) = op switch
        {
            OrientationOp.RotateRight => (h - 1, rw, -1),
            OrientationOp.RotateLeft => ((w - 1) * rw, -rw, 1),
            OrientationOp.Rotate180 => (w * h - 1, -1, -rw),
            OrientationOp.FlipHorizontal => (w - 1, -1, rw),
            _ => ((h - 1) * rw, 1, -rw),
        };
        for (int y = 0; y < h; y++)
        {
            int d = first + y * stepY;
            for (int x = 0; x < w; x++, d += stepX) dst[d] = src[y * w + x];
        }
        return result;
    }

    /// <summary>Copia compuesta sobre blanco, para lo que no admite transparencia.</summary>
    public static PixelBuffer FlattenOnWhite(PixelBuffer image)
    {
        var result = image.Clone();
        FlattenOnWhite(result.Data);
        return result;
    }

    /// <summary>Compone sobre blanco, en el sitio, píxeles BGRA premultiplicados (resultado = color + blanco × (1 − α)).</summary>
    /// <returns>True si había transparencia; si no, no ha cambiado nada.</returns>
    public static bool FlattenOnWhite(Span<byte> bgra)
    {
        bool changed = false;
        for (int i = 0; i < bgra.Length; i += 4)
        {
            int inv = 255 - bgra[i + 3];
            if (inv == 0) continue;
            changed = true;
            bgra[i] = (byte)Math.Min(255, bgra[i] + inv);
            bgra[i + 1] = (byte)Math.Min(255, bgra[i + 1] + inv);
            bgra[i + 2] = (byte)Math.Min(255, bgra[i + 2] + inv);
            bgra[i + 3] = 255;
        }
        return changed;
    }

    /// <summary>
    /// Redimensiona con calidad: al reducir, media por área (sin aliasing); al ampliar, bicúbica
    /// Catmull-Rom. Separable (primero horizontal, después vertical).
    /// </summary>
    public static PixelBuffer Resize(PixelBuffer image, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (width == image.Width && height == image.Height) return image.Clone();

        // Paso horizontal: image.Height filas × width columnas, en float por canal.
        var temp = new float[image.Height * width * 4];
        var wx = Weights(image.Width, width);
        for (int y = 0; y < image.Height; y++)
        {
            int srcRow = y * image.Width * 4, dstRow = y * width * 4;
            for (int x = 0; x < width; x++)
            {
                var (start, weights) = wx[x];
                float b = 0, g = 0, r = 0, a = 0;
                for (int k = 0; k < weights.Length; k++)
                {
                    int i = srcRow + (start + k) * 4;
                    float wgt = weights[k];
                    b += image.Data[i] * wgt;
                    g += image.Data[i + 1] * wgt;
                    r += image.Data[i + 2] * wgt;
                    a += image.Data[i + 3] * wgt;
                }
                int o = dstRow + x * 4;
                temp[o] = b;
                temp[o + 1] = g;
                temp[o + 2] = r;
                temp[o + 3] = a;
            }
        }

        var result = new PixelBuffer(width, height) { SourceDpi = image.SourceDpi };
        var wy = Weights(image.Height, height);
        for (int y = 0; y < height; y++)
        {
            var (start, weights) = wy[y];
            for (int x = 0; x < width; x++)
            {
                float b = 0, g = 0, r = 0, a = 0;
                for (int k = 0; k < weights.Length; k++)
                {
                    int i = ((start + k) * width + x) * 4;
                    float wgt = weights[k];
                    b += temp[i] * wgt;
                    g += temp[i + 1] * wgt;
                    r += temp[i + 2] * wgt;
                    a += temp[i + 3] * wgt;
                }
                byte ab = Clamp(a);
                int o = (y * width + x) * 4;
                // Premultiplicado: ningún canal puede superar al alfa.
                result.Data[o] = Math.Min(Clamp(b), ab);
                result.Data[o + 1] = Math.Min(Clamp(g), ab);
                result.Data[o + 2] = Math.Min(Clamp(r), ab);
                result.Data[o + 3] = ab;
            }
        }
        return result;
    }

    private static byte Clamp(float v) => (byte)Math.Clamp((int)MathF.Round(v), 0, 255);

    /// <summary>Pesos normalizados de cada píxel de destino sobre una ventana del origen.</summary>
    private static (int Start, float[] Weights)[] Weights(int srcSize, int dstSize)
    {
        var result = new (int, float[])[dstSize];
        double scale = (double)srcSize / dstSize;
        bool down = scale > 1;
        double support = down ? scale / 2 : 2; // media por área al reducir; Catmull-Rom (radio 2) al ampliar
        for (int i = 0; i < dstSize; i++)
        {
            double center = (i + 0.5) * scale;
            int start = Math.Max(0, (int)Math.Floor(center - support));
            int end = Math.Min(srcSize, (int)Math.Ceiling(center + support));
            var weights = new float[Math.Max(1, end - start)];
            double sum = 0;
            for (int j = start; j < end; j++)
            {
                double d = j + 0.5 - center;
                double wgt = down ? Overlap(j, j + 1, center - support, center + support) : CatmullRom(d);
                weights[j - start] = (float)wgt;
                sum += wgt;
            }
            if (sum <= 1e-9)
            {
                start = Math.Clamp((int)center, 0, srcSize - 1);
                weights = [1f];
            }
            else
            {
                for (int k = 0; k < weights.Length; k++) weights[k] = (float)(weights[k] / sum);
            }
            result[i] = (start, weights);
        }
        return result;
    }

    private static double Overlap(double a0, double a1, double b0, double b1) => Math.Max(0, Math.Min(a1, b1) - Math.Max(a0, b0));

    private static double CatmullRom(double x)
    {
        x = Math.Abs(x);
        if (x < 1) return 1.5 * x * x * x - 2.5 * x * x + 1;
        if (x < 2) return -0.5 * x * x * x + 2.5 * x * x - 4 * x + 2;
        return 0;
    }

    /// <summary>
    /// Añade una sombra suave alrededor (capturas de ventana): márgenes transparentes con
    /// la silueta desenfocada (tres pasadas de caja ≈ gaussiana) y la imagen encima.
    /// </summary>
    public static PixelBuffer DropShadow(PixelBuffer image, int blur = 24, int offsetY = 8, float opacity = 0.45f)
    {
        int pad = blur * 2;
        int w = image.Width + 2 * pad, h = image.Height + 2 * pad + Math.Abs(offsetY);
        var alpha = new float[w * h];
        int top = pad + Math.Max(0, offsetY);
        for (int y = 0; y < image.Height; y++)
        {
            Array.Fill(alpha, opacity * 255, (top + y) * w + pad, image.Width);
        }
        int r = Math.Max(1, blur / 3);
        var tmp = new float[alpha.Length];
        for (int pass = 0; pass < 3; pass++)
        {
            BoxBlur(alpha, tmp, w, h, r, horizontal: true);
            BoxBlur(tmp, alpha, w, h, r, horizontal: false);
        }

        var result = new PixelBuffer(w, h) { SourceDpi = image.SourceDpi };
        for (int i = 0; i < alpha.Length; i++) result.Data[i * 4 + 3] = (byte)Math.Clamp((int)alpha[i], 0, 255); // sombra negra premultiplicada
        int imgTop = pad + Math.Max(0, -offsetY);
        for (int y = 0; y < image.Height; y++)
        {
            int dst = ((imgTop + y) * w + pad) * 4, src = y * image.Width * 4;
            for (int x = 0; x < image.Width; x++, dst += 4, src += 4)
            {
                int a = image.Data[src + 3], inv = 255 - a;
                result.Data[dst] = (byte)(image.Data[src] + result.Data[dst] * inv / 255);
                result.Data[dst + 1] = (byte)(image.Data[src + 1] + result.Data[dst + 1] * inv / 255);
                result.Data[dst + 2] = (byte)(image.Data[src + 2] + result.Data[dst + 2] * inv / 255);
                result.Data[dst + 3] = (byte)(a + result.Data[dst + 3] * inv / 255);
            }
        }
        return result;
    }

    /// <summary>Una pasada de desenfoque de caja en una dirección, con cada canal por separado.</summary>
    internal static void BoxBlur(float[] src, float[] dst, int w, int h, int r, bool horizontal, int channels = 1)
    {
        int lines = horizontal ? h : w, len = horizontal ? w : h;
        int step = (horizontal ? 1 : w) * channels, lineStep = (horizontal ? w : 1) * channels;
        float norm = 1f / (2 * r + 1);
        for (int line = 0; line < lines; line++)
        {
            for (int c = 0; c < channels; c++)
            {
                int start = line * lineStep + c;
                float sum = 0;
                for (int k = -r; k <= r; k++) sum += src[start + Math.Clamp(k, 0, len - 1) * step];
                for (int i = 0; i < len; i++)
                {
                    dst[start + i * step] = sum * norm;
                    int add = Math.Min(len - 1, i + r + 1), remove = Math.Max(0, i - r);
                    sum += src[start + add * step] - src[start + remove * step];
                }
            }
        }
    }
}
