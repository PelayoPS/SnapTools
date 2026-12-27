using SnapTools.Core.Diagnostics;
using SnapTools.Core.Imaging;
using SnapTools.Interop;

namespace SnapTools.Services.Clipboard;

/// <summary>
/// Portapapeles. Publica la imagen como DIBV5 (lo entienden casi todas las apps y
/// Windows sintetiza CF_DIB/CF_BITMAP) y como "PNG" con renderizado diferido: el PNG solo se
/// codifica si una app lo pide al pegar (WM_RENDERFORMAT), así copiar es instantáneo.
/// </summary>
public sealed unsafe class ClipboardService : NativeWindow
{
    private const uint WM_RENDERFORMAT = 0x0305;
    private const uint WM_RENDERALLFORMATS = 0x0306;
    private const uint WM_DESTROYCLIPBOARD = 0x0307;
    private const uint BI_BITFIELDS = 3;
    private const uint LCS_sRGB = 0x73524742;
    private const uint LCS_GM_IMAGES = 4;

    private readonly uint _pngFormat;
    private PixelBuffer? _pending;

    public ClipboardService()
    {
        CreateHandle("SnapTools.Clipboard", 0, 0, 0, 0, 0, 0, HWND_.MESSAGE, cursorId: 0);
        _pngFormat = User32.RegisterClipboardFormatW("PNG");
    }

    public bool SetImage(PixelBuffer image)
    {
        if (!Open()) return false;
        try
        {
            User32.EmptyClipboard(); // nos convierte en propietarios
            _pending = null;
            if (!Publish(CF.DIBV5, CreateDibV5(image)))
            {
                Log.Warn("El portapapeles no ha aceptado la imagen.");
                return false;
            }
            _pending = image;
            User32.SetClipboardData(_pngFormat, 0); // diferido
            return true;
        }
        finally
        {
            User32.CloseClipboard();
        }
    }

    public bool SetText(string text)
    {
        if (!Open()) return false;
        try
        {
            User32.EmptyClipboard();
            _pending = null;
            if (Publish(CF.UNICODETEXT, CopyToGlobal<char>(text + '\0'))) return true;
            Log.Warn("El portapapeles no ha aceptado el texto.");
            return false;
        }
        finally
        {
            User32.CloseClipboard();
        }
    }

    /// <summary>Contenido de imagen del portapapeles: píxeles propios, bytes codificados o un archivo.</summary>
    public sealed record ClipboardImage(PixelBuffer? Pixels, byte[]? Encoded, string? FilePath);

    /// <summary>
    /// Lee una imagen del portapapeles, por orden de preferencia: la que copiamos nosotros, "PNG"
    /// (conserva la transparencia), DIBV5/DIB (convertidos a un BMP para decodificarlo con WIC) o
    /// un archivo de imagen copiado en el Explorador. Null si no hay imagen.
    /// </summary>
    public ClipboardImage? GetImage()
    {
        if (!Open()) return null;
        try
        {
            if (User32.GetClipboardOwner() == Handle && _pending is { } own) return new ClipboardImage(own, null, null);
            if (User32.IsClipboardFormatAvailable(_pngFormat) && ReadGlobal(_pngFormat) is { } png) return new ClipboardImage(null, png, null);
            foreach (var format in new[] { CF.DIBV5, CF.DIB })
            {
                if (User32.IsClipboardFormatAvailable(format) && ReadGlobal(format) is { } dib && DibToBmp(dib) is { } bmp)
                {
                    return new ClipboardImage(null, bmp, null);
                }
            }
            if (User32.IsClipboardFormatAvailable(CF.HDROP))
            {
                var drop = User32.GetClipboardData(CF.HDROP);
                if (drop != 0 && Shell32.DragQueryFileW(drop, 0xFFFFFFFF, null, 0) > 0)
                {
                    var buffer = stackalloc char[1024];
                    uint n = Shell32.DragQueryFileW(drop, 0, buffer, 1024);
                    if (n > 0) return new ClipboardImage(null, null, new string(buffer, 0, (int)n));
                }
            }
            return null;
        }
        finally
        {
            User32.CloseClipboard();
        }
    }

    private static byte[]? ReadGlobal(uint format)
    {
        var handle = User32.GetClipboardData(format);
        if (handle == 0) return null;
        var size = Kernel32.GlobalSize(handle);
        var ptr = Kernel32.GlobalLock(handle);
        if (ptr is null || size == 0) return null;
        try
        {
            return new ReadOnlySpan<byte>(ptr, (int)Math.Min(size, int.MaxValue)).ToArray();
        }
        finally
        {
            Kernel32.GlobalUnlock(handle);
        }
    }

    /// <summary>Antepone la cabecera de archivo BMP a un DIB empaquetado (cabecera + máscaras + paleta + píxeles).</summary>
    internal static byte[]? DibToBmp(byte[] dib)
    {
        if (dib.Length < 40) return null;
        uint headerSize = BitConverter.ToUInt32(dib, 0);
        if (headerSize < 40 || headerSize > dib.Length) return null;
        ushort bitCount = BitConverter.ToUInt16(dib, 14);
        uint compression = BitConverter.ToUInt32(dib, 16);
        uint colorsUsed = BitConverter.ToUInt32(dib, 32);
        uint masks = headerSize == 40 && compression == BI_BITFIELDS ? 12u : 0u;
        uint palette = colorsUsed != 0 ? colorsUsed * 4 : bitCount <= 8 ? (1u << bitCount) * 4 : 0;
        uint offset = 14 + headerSize + masks + palette;
        var bmp = new byte[14 + dib.Length];
        bmp[0] = (byte)'B';
        bmp[1] = (byte)'M';
        BitConverter.TryWriteBytes(bmp.AsSpan(2), (uint)bmp.Length);
        BitConverter.TryWriteBytes(bmp.AsSpan(10), offset);
        dib.CopyTo(bmp, 14);
        return bmp;
    }

    /// <summary>Otra app puede tener el portapapeles abierto un instante: se reintenta.</summary>
    private bool Open()
    {
        for (int i = 0; i < 10; i++)
        {
            if (User32.OpenClipboard(Handle)) return true;
            Thread.Sleep(15);
        }
        Log.Warn("No se pudo abrir el portapapeles (lo tiene otra aplicación).");
        return false;
    }

    protected override nint WndProc(uint msg, nint wParam, nint lParam, ref bool handled)
    {
        switch (msg)
        {
            case WM_RENDERFORMAT when (uint)wParam == _pngFormat:
                RenderPng();
                handled = true;
                return 0;
            case WM_RENDERALLFORMATS:
                // Vamos a cerrar: dejamos el PNG ya generado para que no se pierda.
                if (User32.OpenClipboard(Handle))
                {
                    if (User32.GetClipboardOwner() == Handle) RenderPng();
                    User32.CloseClipboard();
                }
                handled = true;
                return 0;
            case WM_DESTROYCLIPBOARD:
                _pending = null; // otra app ha tomado el portapapeles: liberamos la imagen
                handled = true;
                return 0;
        }
        return 0;
    }

    private void RenderPng()
    {
        if (_pending is null) return;
        var timer = PerfTimer.Start();
        var png = PngWriter.Encode(_pending);
        if (!Publish(_pngFormat, CopyToGlobal<byte>(png))) Log.Warn("El portapapeles no ha aceptado el PNG.");
        Log.Debug($"PNG del portapapeles generado bajo demanda en {timer.ElapsedMs:F0} ms ({png.Length / 1024} KB)");
    }

    /// <summary>Entrega la memoria al portapapeles; si no la acepta, la libera.</summary>
    /// <param name="mem">0 si no se pudo reservar: Windows lo entendería como un formato diferido, así que no se entrega.</param>
    private static bool Publish(uint format, nint mem)
    {
        if (mem == 0) return false;
        if (User32.SetClipboardData(format, mem) != 0) return true;
        Kernel32.GlobalFree(mem);
        return false;
    }

    /// <returns>0 si no hay memoria.</returns>
    private static nint CopyToGlobal<T>(ReadOnlySpan<T> data) where T : unmanaged
    {
        var mem = Kernel32.GlobalAlloc(GMEM.MOVEABLE, (nuint)data.Length * (nuint)sizeof(T));
        if (mem == 0) return 0;
        data.CopyTo(new Span<T>((void*)Kernel32.GlobalLock(mem), data.Length));
        Kernel32.GlobalUnlock(mem);
        return mem;
    }

    /// <summary>DIB v5 de 32 bpp, de abajo arriba, alfa sin premultiplicar.</summary>
    /// <returns>0 si no hay memoria.</returns>
    private static nint CreateDibV5(PixelBuffer image)
    {
        int headerSize = sizeof(BITMAPV5HEADER);
        int dataSize = image.Data.Length;
        var mem = Kernel32.GlobalAlloc(GMEM.MOVEABLE, (nuint)headerSize + (nuint)dataSize);
        if (mem == 0) return 0;
        var ptr = (byte*)Kernel32.GlobalLock(mem);

        var header = (BITMAPV5HEADER*)ptr;
        *header = new BITMAPV5HEADER
        {
            bV5Size = (uint)headerSize,
            bV5Width = image.Width,
            bV5Height = image.Height, // positivo = de abajo arriba (lo más compatible)
            bV5Planes = 1,
            bV5BitCount = 32,
            bV5Compression = BI_BITFIELDS,
            bV5SizeImage = (uint)dataSize,
            bV5RedMask = 0x00FF0000,
            bV5GreenMask = 0x0000FF00,
            bV5BlueMask = 0x000000FF,
            bV5AlphaMask = 0xFF000000,
            bV5CSType = LCS_sRGB,
            bV5Intent = LCS_GM_IMAGES,
        };

        var pixels = new Span<byte>(ptr + headerSize, dataSize);
        for (int y = 0; y < image.Height; y++)
        {
            image.Data.AsSpan((image.Height - 1 - y) * image.Stride, image.Stride).CopyTo(pixels[(y * image.Stride)..]);
        }
        if (!PixelAlpha.IsOpaque(pixels)) PixelAlpha.Unpremultiply(pixels);
        Kernel32.GlobalUnlock(mem);
        return mem;
    }
}
