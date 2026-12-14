using System.Buffers.Binary;
using System.IO.Compression;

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
        bool opaque = IsOpaque(image);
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
                var filtered = new byte[rowLen + 1];
                filtered[0] = 2; // filtro "Up": muy eficaz en capturas de pantalla
                for (int y = 0; y < image.Height; y++)
                {
                    ConvertRow(image, y, cur, opaque);
                    for (int i = 0; i < rowLen; i++) filtered[i + 1] = (byte)(cur[i] - prev[i]);
                    z.Write(filtered);
                    (prev, cur) = (cur, prev);
                }
            }
            WriteChunk(output, "IDAT"u8, idat.GetBuffer().AsSpan(0, (int)idat.Length));
        }

        WriteChunk(output, "IEND"u8, []);
    }

    private static bool IsOpaque(PixelBuffer image)
    {
        var data = image.Data;
        for (int i = 3; i < data.Length; i += 4)
        {
            if (data[i] != 255) return false;
        }
        return true;
    }

    /// <summary>BGRA premultiplicado → RGB o RGBA sin premultiplicar.</summary>
    private static void ConvertRow(PixelBuffer image, int y, byte[] dst, bool opaque)
    {
        var src = image.Data.AsSpan(y * image.Stride, image.Stride);
        int o = 0;
        for (int i = 0; i < src.Length; i += 4)
        {
            byte b = src[i], g = src[i + 1], r = src[i + 2], a = src[i + 3];
            if (opaque)
            {
                dst[o++] = r; dst[o++] = g; dst[o++] = b;
                continue;
            }
            if (a != 0 && a != 255)
            {
                r = (byte)Math.Min(255, r * 255 / a);
                g = (byte)Math.Min(255, g * 255 / a);
                b = (byte)Math.Min(255, b * 255 / a);
            }
            dst[o++] = r; dst[o++] = g; dst[o++] = b; dst[o++] = a;
        }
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
