namespace SnapTools.Interop;

/// <summary>
/// Icono del programa, incrustado en el ejecutable (<c>Assets\SnapTools.ico</c>, lo dibuja
/// <c>packaging\make-assets.ps1</c>). Se pide siempre al tamaño exacto: escalado se ve borroso.
/// </summary>
public static class AppIcon
{
    private const nint ResourceId = 32512; // el que asigna el compilador de C# a ApplicationIcon
    private const uint IMAGE_ICON = 1;
    private const nint ICON_SMALL = 0, ICON_BIG = 1;

    /// <summary>Icono de <paramref name="size"/> píxeles, o el genérico de Windows si el ejecutable no lo lleva.</summary>
    public static nint Load(int size)
    {
        var icon = User32.LoadImageW(Kernel32.GetModuleHandleW(null), ResourceId, IMAGE_ICON, size, size, 0);
        return icon != 0 ? icon : User32.LoadIconW(0, ResourceId); // mismo número: IDI_APPLICATION
    }

    /// <summary>Icono de una ventana: el pequeño en su barra de título, el grande en la barra de tareas y Alt+Tab.</summary>
    public static void SetOn(nint hwnd)
    {
        User32.SendMessageW(hwnd, WM.SETICON, ICON_SMALL, Load(User32.GetSystemMetrics(SM.CXSMICON)));
        User32.SendMessageW(hwnd, WM.SETICON, ICON_BIG, Load(User32.GetSystemMetrics(SM.CXICON)));
    }
}
