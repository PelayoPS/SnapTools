using SnapTools.Core.Diagnostics;
using SnapTools.Core.Imaging;
using SnapTools.Interop;

namespace SnapTools.Services.Clipboard;

/// <summary>
/// Portapapeles (SAV-03). Publica la imagen como DIBV5 (lo entienden casi todas las apps y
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
            _pending = image;
            var dib = CreateDibV5(image);
            if (User32.SetClipboardData(CF.DIBV5, dib) == 0) Kernel32.GlobalFree(dib);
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
            int bytes = (text.Length + 1) * 2;
            var mem = Kernel32.GlobalAlloc(GMEM.MOVEABLE, (nuint)bytes);
            var ptr = (char*)Kernel32.GlobalLock(mem);
            text.AsSpan().CopyTo(new Span<char>(ptr, text.Length));
            ptr[text.Length] = '\0';
            Kernel32.GlobalUnlock(mem);
            if (User32.SetClipboardData(CF.UNICODETEXT, mem) == 0) Kernel32.GlobalFree(mem);
            return true;
        }
        finally
        {
            User32.CloseClipboard();
        }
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
        var mem = Kernel32.GlobalAlloc(GMEM.MOVEABLE, (nuint)png.Length);
        var ptr = Kernel32.GlobalLock(mem);
        png.AsSpan().CopyTo(new Span<byte>(ptr, png.Length));
        Kernel32.GlobalUnlock(mem);
        if (User32.SetClipboardData(_pngFormat, mem) == 0) Kernel32.GlobalFree(mem);
        Log.Debug($"PNG del portapapeles generado bajo demanda en {timer.ElapsedMs:F0} ms ({png.Length / 1024} KB)");
    }

    /// <summary>DIB v5 de 32 bpp, de abajo arriba, alfa sin premultiplicar.</summary>
    private static nint CreateDibV5(PixelBuffer image)
    {
        int headerSize = sizeof(BITMAPV5HEADER);
        int dataSize = image.Width * image.Height * 4;
        var mem = Kernel32.GlobalAlloc(GMEM.MOVEABLE, (nuint)(headerSize + dataSize));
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

        var dst = ptr + headerSize;
        int stride = image.Stride;
        fixed (byte* src = image.Data)
        {
            for (int y = 0; y < image.Height; y++)
            {
                var s = src + (image.Height - 1 - y) * stride;
                var d = dst + y * stride;
                Buffer.MemoryCopy(s, d, stride, stride);
                for (int i = 0; i < stride; i += 4)
                {
                    byte a = d[i + 3];
                    if (a is 0 or 255) continue;
                    d[i] = (byte)Math.Min(255, d[i] * 255 / a);
                    d[i + 1] = (byte)Math.Min(255, d[i + 1] * 255 / a);
                    d[i + 2] = (byte)Math.Min(255, d[i + 2] * 255 / a);
                }
            }
        }
        Kernel32.GlobalUnlock(mem);
        return mem;
    }
}
