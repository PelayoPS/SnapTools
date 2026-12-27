using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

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
        var src = MemoryMarshal.Cast<byte, uint>(image.Data);
        var dst = MemoryMarshal.Cast<byte, uint>(result.Data.AsSpan());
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
    /// Catmull-Rom. Separable: cada fila del origen se redimensiona en horizontal una sola vez y solo se
    /// conservan las que hacen falta para la fila de destino, así que la memoria no depende del alto.
    /// </summary>
    public static PixelBuffer Resize(PixelBuffer image, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (width == image.Width && height == image.Height) return image.Clone();

        var result = new PixelBuffer(width, height) { SourceDpi = image.SourceDpi };
        var source = MemoryMarshal.Cast<byte, uint>(image.Data);
        var target = MemoryMarshal.Cast<byte, uint>(result.Data.AsSpan());
        var columns = Weights(image.Width, width);
        var rows = Weights(image.Height, height);
        int window = rows.Max(r => r.Weights.Length);
        var resized = new Vector4[window * width]; // la fila n del origen está en el hueco n % window
        var sum = new Vector4[width];
        int next = 0; // primera fila del origen sin redimensionar
        for (int y = 0; y < height; y++)
        {
            var (start, weights) = rows[y];
            for (next = Math.Max(next, start); next < start + weights.Length; next++)
            {
                ResizeRow(source.Slice(next * image.Width, image.Width), columns, resized.AsSpan(next % window * width, width));
            }

            Array.Clear(sum);
            for (int k = 0; k < weights.Length; k++)
            {
                var row = resized.AsSpan((start + k) % window * width, width);
                for (int x = 0; x < row.Length; x++) sum[x] += row[x] * weights[k];
            }
            var line = target.Slice(y * width, width);
            for (int x = 0; x < line.Length; x++) line[x] = ToPixel(sum[x]);
        }
        return result;
    }

    private static void ResizeRow(ReadOnlySpan<uint> source, (int Start, float[] Weights)[] columns, Span<Vector4> target)
    {
        for (int x = 0; x < target.Length; x++)
        {
            var (start, weights) = columns[x];
            var pixels = source.Slice(start, weights.Length);
            var sum = Vector4.Zero;
            for (int k = 0; k < pixels.Length; k++) sum += ToVector(pixels[k]) * weights[k];
            target[x] = sum;
        }
    }

    /// <summary>Los cuatro canales de un píxel, en el orden en que están en memoria: B, G, R, A.</summary>
    private static Vector4 ToVector(uint bgra)
    {
        var channels = Vector128.WidenLower(Vector128.WidenLower(Vector128.CreateScalar(bgra).AsByte()));
        return Vector128.ConvertToSingle(channels.AsInt32()).AsVector4();
    }

    private static uint ToPixel(Vector4 v)
    {
        // Premultiplicado: ningún canal puede superar al alfa.
        float alpha = Math.Clamp(MathF.Round(v.W), 0, 255);
        v = Vector4.Clamp(Vector4.Round(v), Vector4.Zero, new Vector4(alpha));
        return (uint)v.X | (uint)v.Y << 8 | (uint)v.Z << 16 | (uint)v.W << 24;
    }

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
        // La silueta es un rectángulo: desenfocarla es multiplicar los perfiles de sus dos lados.
        int radius = Math.Max(1, blur / 3);
        var across = BlurredEdgeProfile(w, pad, image.Width, radius);
        var down = BlurredEdgeProfile(h, pad + Math.Max(0, offsetY), image.Height, radius);

        var result = new PixelBuffer(w, h) { SourceDpi = image.SourceDpi };
        for (int y = 0; y < h; y++)
        {
            var row = result.Data.AsSpan(y * result.Stride, result.Stride);
            float strength = opacity * 255 * down[y];
            for (int x = 0; x < w; x++) row[x * 4 + 3] = (byte)Math.Clamp((int)(strength * across[x]), 0, 255); // sombra negra premultiplicada
        }

        int imgTop = pad + Math.Max(0, -offsetY);
        for (int y = 0; y < image.Height; y++)
        {
            var src = image.Data.AsSpan(y * image.Stride, image.Stride);
            var dst = result.Data.AsSpan(((imgTop + y) * w + pad) * 4, image.Stride);
            for (int i = 0; i < src.Length; i += 4)
            {
                // La sombra es negra: solo aporta alfa.
                int a = src[i + 3];
                dst[i] = src[i];
                dst[i + 1] = src[i + 1];
                dst[i + 2] = src[i + 2];
                dst[i + 3] = (byte)(a + dst[i + 3] * (255 - a) / 255);
            }
        }
        return result;
    }

    /// <summary>Un tramo de unos rodeado de ceros, con los bordes desenfocados.</summary>
    private static float[] BlurredEdgeProfile(int length, int start, int size, int radius)
    {
        float[] profile = new float[length], temp = new float[length];
        Array.Fill(profile, 1f, start, size);
        for (int pass = 0; pass < 3; pass++)
        {
            BoxBlur(profile, temp, length, 1, radius, horizontal: true);
            (profile, temp) = (temp, profile);
        }
        return profile;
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
