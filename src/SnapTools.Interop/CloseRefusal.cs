namespace SnapTools.Interop;

/// <summary>
/// Aviso de una ventana a otro proceso que le ha pedido cerrarse: el usuario ha preferido dejarla abierta. Va en una
/// propiedad de la ventana, que se puede leer desde fuera.
/// </summary>
public static class CloseRefusal
{
    private const string Property = "SnapTools.CloseRefused";

    public static void Set(nint hwnd) => User32.SetPropW(hwnd, Property, 1);

    /// <summary>Quita el aviso de una vez anterior, antes de volver a pedirlo.</summary>
    public static void Clear(nint hwnd) => User32.RemovePropW(hwnd, Property);

    public static bool IsSet(nint hwnd) => User32.GetPropW(hwnd, Property) != 0;
}
