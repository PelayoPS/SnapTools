using Microsoft.Win32;
using SnapTools.Interop;

namespace SnapTools.Services.Hotkeys;

/// <summary>
/// Windows 11 reserva Impr Pant para la Herramienta Recortes (ajuste
/// "Usar la tecla Impr Pant para abrir la captura de pantalla"). Detectamos el ajuste y
/// abrimos la página de Configuración correspondiente para que el usuario decida (QOL-03).
/// </summary>
public static class PrintScreenKey
{
    public static bool IsReservedBySnippingTool()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Keyboard");
        return key?.GetValue("PrintScreenKeyForSnippingEnabled") is int v && v == 1;
    }

    public static void OpenWindowsSetting() =>
        Shell32.ShellExecuteW(0, "open", "ms-settings:easeofaccess-keyboard", null, null, SW.SHOWNORMAL);
}
