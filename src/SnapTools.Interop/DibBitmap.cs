using System.ComponentModel;
using System.Numerics;
using System.Runtime.InteropServices;
using SnapTools.Core.Geometry;
using SnapTools.Core.Imaging;

namespace SnapTools.Interop;

/// <summary>
/// Bitmap GDI de 32 bpp de arriba abajo (DIB section) con acceso directo a los píxeles.
/// Se usa para la captura (BitBlt) y para pintar el overlay sin conversiones.
/// </summary>
public sealed unsafe class DibBitmap : IDisposable
{
    public nint HBitmap { get; private set; }
    public byte* Bits { get; }
    public int Width { get; }
    public int Height { get; }
    public int Stride => Width * 4;

    private DibBitmap(nint hbitmap, byte* bits, int width, int height)
    {
        HBitmap = hbitmap;
        Bits = bits;
        Width = width;
        Height = height;
    }

    public static DibBitmap Create(int width, int height)
    {
        var bmi = new BITMAPINFO
        {
            bmiHeader = new BITMAPINFOHEADER
            {
                biSize = (uint)sizeof(BITMAPINFOHEADER),
                biWidth = width,
                biHeight = -height, // negativo = de arriba abajo
                biPlanes = 1,
                biBitCount = 32,
                biCompression = GDI.BI_RGB,
            },
        };
        void* bits;
        var hbmp = Gdi32.CreateDIBSection(0, &bmi, GDI.DIB_RGB_COLORS, &bits, 0, 0);
        if (hbmp == 0) throw new Win32Exception(Marshal.GetLastPInvokeError(), "CreateDIBSection falló");
        return new DibBitmap(hbmp, (byte*)bits, width, height);
    }

    public static DibBitmap FromPixelBuffer(PixelBuffer buffer)
    {
        var dib = Create(buffer.Width, buffer.Height);
        buffer.Data.AsSpan().CopyTo(new Span<byte>(dib.Bits, buffer.Data.Length));
        return dib;
    }

    public Span<uint> Pixels => new(Bits, Width * Height);

    /// <summary>BitBlt deja el canal alfa indefinido: lo forzamos a opaco.</summary>
    public void MakeOpaque()
    {
        var px = Pixels;
        int i = 0;
        if (Vector.IsHardwareAccelerated)
        {
            var alpha = new Vector<uint>(0xFF000000u);
            for (; i <= px.Length - Vector<uint>.Count; i += Vector<uint>.Count)
            {
                (new Vector<uint>(px[i..]) | alpha).CopyTo(px[i..]);
            }
        }
        for (; i < px.Length; i++) px[i] |= 0xFF000000;
    }

    /// <summary>Copia una región (en coordenadas del bitmap) a un <see cref="PixelBuffer"/>.</summary>
    public PixelBuffer ToPixelBuffer(PixelRect region)
    {
        var r = region.Intersect(new PixelRect(0, 0, Width, Height));
        if (r.IsEmpty) throw new ArgumentException("Región vacía", nameof(region));
        var result = new PixelBuffer(r.Width, r.Height);
        int rowBytes = r.Width * 4;
        fixed (byte* dst = result.Data)
        {
            for (int y = 0; y < r.Height; y++)
            {
                Buffer.MemoryCopy(Bits + ((r.Y + y) * Width + r.X) * 4, dst + y * rowBytes, rowBytes, rowBytes);
            }
        }
        return result;
    }

    public PixelBuffer ToPixelBuffer() => ToPixelBuffer(new PixelRect(0, 0, Width, Height));

    public void Dispose()
    {
        if (HBitmap != 0)
        {
            Gdi32.DeleteObject(HBitmap);
            HBitmap = 0;
        }
    }
}

/// <summary>Contexto de dispositivo en memoria con un bitmap seleccionado (patrón RAII).</summary>
public readonly struct MemoryDC : IDisposable
{
    public nint Hdc { get; }
    private readonly nint _oldBitmap;

    public MemoryDC(nint bitmap, nint compatibleWith = 0)
    {
        Hdc = Gdi32.CreateCompatibleDC(compatibleWith);
        _oldBitmap = Gdi32.SelectObject(Hdc, bitmap);
    }

    public void Dispose()
    {
        Gdi32.SelectObject(Hdc, _oldBitmap);
        Gdi32.DeleteDC(Hdc);
    }
}

public static unsafe class ProcessMemory
{
    /// <summary>Memoria privada y working set del proceso actual, en MB.</summary>
    public static (double PrivateMb, double WorkingSetMb) GetCurrent()
    {
        var c = new PROCESS_MEMORY_COUNTERS_EX { cb = (uint)sizeof(PROCESS_MEMORY_COUNTERS_EX) };
        Psapi.GetProcessMemoryInfo(Kernel32.GetCurrentProcess(), &c, c.cb);
        return (c.PrivateUsage / 1048576.0, c.WorkingSetSize / 1048576.0);
    }

    /// <summary>Devuelve al sistema las páginas no usadas (tras cerrar el editor).</summary>
    public static void TrimWorkingSet() => Kernel32.SetProcessWorkingSetSize(Kernel32.GetCurrentProcess(), -1, -1);
}
