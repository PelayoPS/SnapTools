using System.Runtime.InteropServices;
using SnapTools.Core.Imaging;
using SnapTools.Core.Localization;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)] // libwebp.dll va junto al ejecutable

namespace SnapTools.Services.Export;

/// <summary>
/// WebP con libwebp 1.6.0: <c>third_party/libwebp</c>, DLL generada con
/// <c>build-dll.ps1</c> a partir de la biblioteca estática oficial. WIC no trae codificador WebP.
/// </summary>
public static partial class WebPCodec
{
    private const string Lib = "libwebp";

    /// <summary>Lado máximo que admite el formato (WEBP_MAX_DIMENSION).</summary>
    public const int MaxDimension = 16383;

    [LibraryImport(Lib)]
    private static partial int WebPGetEncoderVersion();

    [LibraryImport(Lib)]
    private static unsafe partial nuint WebPEncodeBGRA(byte* bgra, int width, int height, int stride, float quality, byte** output);

    [LibraryImport(Lib)]
    private static unsafe partial nuint WebPEncodeLosslessBGRA(byte* bgra, int width, int height, int stride, byte** output);

    [LibraryImport(Lib)]
    private static unsafe partial void WebPFree(void* ptr);

    [LibraryImport(Lib)]
    private static unsafe partial byte* WebPDecodeBGRA(byte* data, nuint size, int* width, int* height);

    /// <summary>Versión de libwebp, p. ej. "1.6.0"; null si la DLL no está disponible.</summary>
    public static string? Version
    {
        get
        {
            try
            {
                int v = WebPGetEncoderVersion();
                return $"{(v >> 16) & 0xFF}.{(v >> 8) & 0xFF}.{v & 0xFF}";
            }
            catch (DllNotFoundException)
            {
                return null;
            }
        }
    }

    /// <summary>Codifica a WebP. <paramref name="quality"/> 1-100; 100 = sin pérdida.</summary>
    public static unsafe byte[] Encode(PixelBuffer image, int quality)
    {
        if (image.Width > MaxDimension || image.Height > MaxDimension) throw new InvalidOperationException(Strings.WebPTooLarge(MaxDimension));

        // libwebp espera alfa directo (no premultiplicado).
        var straight = image.Data;
        if (!PixelAlpha.IsOpaque(straight))
        {
            straight = (byte[])straight.Clone();
            PixelAlpha.Unpremultiply(straight);
        }
        byte* output = null;
        nuint size;
        fixed (byte* p = straight)
        {
            size = quality >= 100
                ? WebPEncodeLosslessBGRA(p, image.Width, image.Height, image.Stride, &output)
                : WebPEncodeBGRA(p, image.Width, image.Height, image.Stride, Math.Clamp(quality, 1, 99), &output);
        }
        if (size == 0 || output is null) throw new InvalidOperationException(Strings.WebPFailed);
        try
        {
            return new ReadOnlySpan<byte>(output, checked((int)size)).ToArray();
        }
        finally
        {
            WebPFree(output);
        }
    }

    /// <summary>Decodifica un WebP a BGRA premultiplicado (tests y vista previa).</summary>
    public static unsafe PixelBuffer Decode(ReadOnlySpan<byte> data)
    {
        int w, h;
        byte* pixels;
        fixed (byte* p = data)
        {
            pixels = WebPDecodeBGRA(p, (nuint)data.Length, &w, &h);
        }
        if (pixels is null) throw new InvalidDataException(Strings.WebPInvalid);
        try
        {
            var buffer = new PixelBuffer(w, h, new ReadOnlySpan<byte>(pixels, w * h * 4).ToArray());
            PixelAlpha.Premultiply(buffer.Data);
            return buffer;
        }
        finally
        {
            WebPFree(pixels);
        }
    }
}
