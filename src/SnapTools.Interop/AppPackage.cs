using System.Runtime.InteropServices;

namespace SnapTools.Interop;

/// <summary>Identidad de paquete MSIX del proceso, sin cargar WinRT.</summary>
public static unsafe partial class AppPackage
{
    private const int ERROR_INSUFFICIENT_BUFFER = 122;

    [LibraryImport("kernel32.dll")]
    private static partial int GetCurrentPackageFamilyName(uint* length, char* name);

    /// <summary>Nombre de familia del paquete; null si la app no está empaquetada.</summary>
    public static string? FamilyName { get; } = ReadFamilyName();

    private static string? ReadFamilyName()
    {
        uint length = 0;
        if (GetCurrentPackageFamilyName(&length, null) != ERROR_INSUFFICIENT_BUFFER) return null;
        var buffer = new char[length];
        fixed (char* p = buffer)
        {
            return GetCurrentPackageFamilyName(&length, p) == 0 ? new string(p) : null;
        }
    }
}
