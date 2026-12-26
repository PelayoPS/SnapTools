using SnapTools.Core.Geometry;

namespace SnapTools.Core.Imaging;

/// <summary>
/// Imagen en memoria en formato BGRA8 premultiplicado, filas de arriba abajo,
/// sin relleno entre filas (stride = ancho × 4).
/// </summary>
public sealed class PixelBuffer
{
    public const int BytesPerPixel = 4;

    /// <summary>Límite de seguridad al abrir o redimensionar: 400 megapíxeles.</summary>
    public const long MaxPixels = 400_000_000;

    /// <summary>Tope de los píxeles que se leen de un archivo propio, 1 GiB: protege de archivos manipulados.</summary>
    public const long MaxBytes = 1L << 30;

    public int Width { get; }
    public int Height { get; }
    public int Stride => Width * BytesPerPixel;
    public byte[] Data { get; }

    /// <summary>DPI del monitor de origen (informativo; la exportación usa 96).</summary>
    public double SourceDpi { get; init; } = 96;

    public PixelBuffer(int width, int height)
        : this(width, height, new byte[checked(width * height * BytesPerPixel)])
    {
    }

    public PixelBuffer(int width, int height, byte[] data)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (data.Length != width * height * BytesPerPixel)
            throw new ArgumentException("El tamaño de los datos no coincide con las dimensiones.", nameof(data));
        Width = width;
        Height = height;
        Data = data;
    }

    public PixelRect Bounds => new(0, 0, Width, Height);

    public uint GetPixel(int x, int y) => BitConverter.ToUInt32(Data, (y * Width + x) * BytesPerPixel);

    public void SetPixel(int x, int y, uint bgra) =>
        BitConverter.TryWriteBytes(Data.AsSpan((y * Width + x) * BytesPerPixel, 4), bgra);

    /// <summary>Copia una región. La región se recorta a los límites de la imagen.</summary>
    public PixelBuffer Crop(PixelRect region)
    {
        var r = region.Intersect(Bounds);
        if (r.IsEmpty) throw new ArgumentException("La región no intersecta la imagen.", nameof(region));
        var result = new PixelBuffer(r.Width, r.Height) { SourceDpi = SourceDpi };
        int rowBytes = r.Width * BytesPerPixel;
        for (int row = 0; row < r.Height; row++)
        {
            Buffer.BlockCopy(Data, ((r.Y + row) * Width + r.X) * BytesPerPixel, result.Data, row * rowBytes, rowBytes);
        }
        return result;
    }

    public PixelBuffer Clone() => new(Width, Height, (byte[])Data.Clone()) { SourceDpi = SourceDpi };
}
