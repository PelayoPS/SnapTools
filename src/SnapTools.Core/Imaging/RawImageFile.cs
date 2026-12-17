using System.Buffers.Binary;

namespace SnapTools.Core.Imaging;

/// <summary>
/// Imagen BGRA premultiplicada sin comprimir en un archivo temporal, para pasarla entre procesos
/// sin codificar (el editor la fija en pantalla a través del residente). Cabecera: "STRW", ancho,
/// alto, DPI × 100.
/// </summary>
public static class RawImageFile
{
    private static ReadOnlySpan<byte> Magic => "STRW"u8;
    private const int HeaderSize = 16;
    private const long MaxBytes = 1L << 30;

    public static void Write(string path, PixelBuffer image)
    {
        Span<byte> header = stackalloc byte[HeaderSize];
        Magic.CopyTo(header);
        BinaryPrimitives.WriteInt32LittleEndian(header[4..], image.Width);
        BinaryPrimitives.WriteInt32LittleEndian(header[8..], image.Height);
        BinaryPrimitives.WriteInt32LittleEndian(header[12..], (int)Math.Round(image.SourceDpi * 100));
        using var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16);
        file.Write(header);
        file.Write(image.Data);
    }

    public static PixelBuffer Read(string path)
    {
        using var file = File.OpenRead(path);
        Span<byte> header = stackalloc byte[HeaderSize];
        file.ReadExactly(header);
        if (!header[..4].SequenceEqual(Magic)) throw new InvalidDataException("No es una imagen temporal de SnapTools.");
        int w = BinaryPrimitives.ReadInt32LittleEndian(header[4..]);
        int h = BinaryPrimitives.ReadInt32LittleEndian(header[8..]);
        int dpi = BinaryPrimitives.ReadInt32LittleEndian(header[12..]);
        long bytes = (long)w * h * PixelBuffer.BytesPerPixel;
        if (w <= 0 || h <= 0 || bytes > MaxBytes || file.Length != HeaderSize + bytes) throw new InvalidDataException("Dimensiones no válidas.");
        var data = new byte[bytes];
        file.ReadExactly(data);
        return new PixelBuffer(w, h, data) { SourceDpi = dpi > 0 ? dpi / 100.0 : 96 };
    }
}
