namespace SnapTools.Interop;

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
