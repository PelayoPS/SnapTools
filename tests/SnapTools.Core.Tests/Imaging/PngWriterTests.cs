using System.Buffers.Binary;
using System.IO.Compression;
using Shouldly;
using SnapTools.Core.Imaging;

namespace SnapTools.Core.Tests.Imaging;

public class PngWriterTests
{
    [Fact]
    public void Imagen_opaca_se_codifica_como_RGB_y_decodifica_exacta()
    {
        var img = new PixelBuffer(37, 23);
        var rnd = new Random(42);
        for (int y = 0; y < img.Height; y++)
            for (int x = 0; x < img.Width; x++)
                img.SetPixel(x, y, 0xFF000000u | (uint)rnd.Next(0x1000000));

        var png = PngWriter.Encode(img);
        var (w, h, colorType, pixels) = Decode(png);

        w.ShouldBe(37);
        h.ShouldBe(23);
        colorType.ShouldBe((byte)2);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                uint bgra = img.GetPixel(x, y);
                int o = (y * w + x) * 3;
                pixels[o].ShouldBe((byte)(bgra >> 16));     // R
                pixels[o + 1].ShouldBe((byte)(bgra >> 8));  // G
                pixels[o + 2].ShouldBe((byte)bgra);         // B
            }
    }

    [Fact]
    public void Imagen_con_transparencia_se_codifica_como_RGBA_sin_premultiplicar()
    {
        var img = new PixelBuffer(2, 1);
        img.SetPixel(0, 0, 0x80400000u); // rojo 0x40 premultiplicado con alfa 0x80
        img.SetPixel(1, 0, 0x00000000u);

        var (_, _, colorType, pixels) = Decode(PngWriter.Encode(img));

        colorType.ShouldBe((byte)6);
        pixels[0].ShouldBe((byte)(0x40 * 255 / 0x80)); // R sin premultiplicar
        pixels[3].ShouldBe((byte)0x80);
        pixels[7].ShouldBe((byte)0);
    }

    [Fact]
    public void Los_CRC_de_los_chunks_son_validos()
    {
        var png = PngWriter.Encode(new PixelBuffer(4, 4));
        int pos = 8;
        while (pos < png.Length)
        {
            int len = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(pos));
            var typeAndData = png.AsSpan(pos + 4, 4 + len);
            uint crc = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(pos + 8 + len));
            PngWriter.Crc32(typeAndData).ShouldBe(crc);
            pos += 12 + len;
        }
        pos.ShouldBe(png.Length);
    }

    /// <summary>Decodificador mínimo (solo filtros None/Up) para verificar la salida.</summary>
    private static (int W, int H, byte ColorType, byte[] Pixels) Decode(byte[] png)
    {
        png.AsSpan(0, 8).ToArray().ShouldBe(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        int pos = 8, w = 0, h = 0;
        byte colorType = 0;
        using var idat = new MemoryStream();
        while (pos < png.Length)
        {
            int len = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(pos));
            string type = System.Text.Encoding.ASCII.GetString(png, pos + 4, 4);
            var data = png.AsSpan(pos + 8, len);
            if (type == "IHDR")
            {
                w = BinaryPrimitives.ReadInt32BigEndian(data);
                h = BinaryPrimitives.ReadInt32BigEndian(data[4..]);
                colorType = data[9];
            }
            else if (type == "IDAT")
            {
                idat.Write(data);
            }
            pos += 12 + len;
        }

        int channels = colorType == 6 ? 4 : 3;
        int rowLen = w * channels;
        idat.Position = 0;
        using var z = new ZLibStream(idat, CompressionMode.Decompress);
        var raw = new MemoryStream();
        z.CopyTo(raw);
        var bytes = raw.ToArray();
        bytes.Length.ShouldBe((rowLen + 1) * h);

        var pixels = new byte[rowLen * h];
        for (int y = 0; y < h; y++)
        {
            byte filter = bytes[y * (rowLen + 1)];
            for (int i = 0; i < rowLen; i++)
            {
                byte v = bytes[y * (rowLen + 1) + 1 + i];
                byte up = y > 0 ? pixels[(y - 1) * rowLen + i] : (byte)0;
                pixels[y * rowLen + i] = filter switch
                {
                    0 => v,
                    2 => (byte)(v + up),
                    _ => throw new InvalidDataException($"Filtro {filter} no soportado por el test"),
                };
            }
        }
        return (w, h, colorType, pixels);
    }
}
