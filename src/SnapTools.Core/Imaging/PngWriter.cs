using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using System.Runtime.Intrinsics;

namespace SnapTools.Core.Imaging;

/// <summary>
/// Codificador PNG mínimo y síncrono (sin WIC ni WinRT). Se usa para el portapapeles,
/// donde la imagen se codifica bajo demanda dentro de WM_RENDERFORMAT y debe ser rápido.
/// Para guardar a disco se usa el codificador de WIC, que comprime más.
/// </summary>
public static class PngWriter
{
    private static readonly byte[] s_signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly uint[] s_crcTable = BuildCrcTable();

    public static byte[] Encode(PixelBuffer image, CompressionLevel level = CompressionLevel.Fastest)
    {
        using var output = new MemoryStream(image.Data.Length / 4);
        Encode(image, output, level);
        return output.ToArray();
    }

    public static void Encode(PixelBuffer image, Stream output, CompressionLevel level = CompressionLevel.Fastest)
    {
        bool opaque = PixelAlpha.IsOpaque(image.Data);
        int channels = opaque ? 3 : 4;

        output.Write(s_signature);

        Span<byte> ihdr = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr, image.Width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr[4..], image.Height);
        ihdr[8] = 8;                          // bits por canal
        ihdr[9] = (byte)(opaque ? 2 : 6);     // 2 = RGB, 6 = RGBA
        ihdr[10] = 0;                         // deflate
        ihdr[11] = 0;                         // filtros adaptativos
        ihdr[12] = 0;                         // sin entrelazado
        WriteChunk(output, "IHDR"u8, ihdr);

        using (var idat = new MemoryStream(image.Data.Length / 4))
        {
            using (var z = new ZLibStream(idat, level, leaveOpen: true))
            {
                int rowLen = image.Width * channels;
                var prev = new byte[rowLen];
                var cur = new byte[rowLen];
                var straight = new byte[opaque ? 0 : image.Stride];
                var filtered = new byte[rowLen + 1];
                filtered[0] = 2; // filtro "Up": muy eficaz en capturas de pantalla
                for (int y = 0; y < image.Height; y++)
                {
                    ReadOnlySpan<byte> row = image.Data.AsSpan(y * image.Stride, image.Stride);
                    if (!opaque)
                    {
                        row.CopyTo(straight);
                        PixelAlpha.Unpremultiply(straight);
                        row = straight;
                    }
                    SwapRedAndBlue(row, cur, channels);
                    Subtract(cur, prev, filtered.AsSpan(1));
                    z.Write(filtered);
                    (prev, cur) = (cur, prev);
                }
            }
            WriteChunk(output, "IDAT"u8, idat.GetBuffer().AsSpan(0, (int)idat.Length));
        }

        WriteChunk(output, "IEND"u8, []);
    }

    /// <summary>BGRA → RGB (3 canales) o RGBA (4).</summary>
    private static void SwapRedAndBlue(ReadOnlySpan<byte> bgra, Span<byte> dst, int channels)
    {
        // De cuatro en cuatro píxeles. Con tres canales sobran cuatro bytes al final, que pisa el grupo siguiente.
        var order = channels == 3
            ? Vector128.Create((byte)2, 1, 0, 6, 5, 4, 10, 9, 8, 14, 13, 12, 0xFF, 0xFF, 0xFF, 0xFF)
            : Vector128.Create((byte)2, 1, 0, 3, 6, 5, 4, 7, 10, 9, 8, 11, 14, 13, 12, 15);
        int i = 0, o = 0;
        for (; i + 16 <= bgra.Length && o + 16 <= dst.Length; i += 16, o += 4 * channels)
        {
            Vector128.Shuffle(Vector128.Create(bgra.Slice(i, 16)), order).CopyTo(dst[o..]);
        }
        for (; i < bgra.Length; i += 4, o += channels)
        {
            dst[o] = bgra[i + 2];
            dst[o + 1] = bgra[i + 1];
            dst[o + 2] = bgra[i];
            if (channels == 4) dst[o + 3] = bgra[i + 3];
        }
    }

    private static void Subtract(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b, Span<byte> result)
    {
        int i = 0;
        for (; i <= a.Length - Vector<byte>.Count; i += Vector<byte>.Count)
        {
            (new Vector<byte>(a[i..]) - new Vector<byte>(b[i..])).CopyTo(result[i..]);
        }
        for (; i < a.Length; i++) result[i] = (byte)(a[i] - b[i]);
    }

    private static void WriteChunk(Stream output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> header = stackalloc byte[8];
        BinaryPrimitives.WriteInt32BigEndian(header, data.Length);
        type.CopyTo(header[4..]);
        output.Write(header);
        output.Write(data);

        uint crc = Crc(0xFFFFFFFFu, type);
        crc = Crc(crc, data) ^ 0xFFFFFFFFu;
        Span<byte> crcBytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crcBytes, crc);
        output.Write(crcBytes);
    }

    internal static uint Crc32(ReadOnlySpan<byte> data) => Crc(0xFFFFFFFFu, data) ^ 0xFFFFFFFFu;

    private static uint Crc(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (var b in data) crc = s_crcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            table[n] = c;
        }
        return table;
    }
}
