using Microsoft.Win32;
using SnapTools.Interop;

namespace SnapTools.Services.Hotkeys;

/// <summary>
/// Windows 11 reserva Impr Pant para la Herramienta Recortes (ajuste
/// "Usar la tecla Impr Pant para abrir la captura de pantalla"). Detectamos el ajuste y
/// abrimos la página de Configuración correspondiente para que el usuario decida.
/// </summary>
public static class PrintScreenKey
{
    internal const string KeyPath = @"Control Panel\Keyboard", ValueName = "PrintScreenKeyForSnippingEnabled";

    public static bool IsReservedBySnippingTool()
    {
        using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
        return IsReserved(key?.GetValue(ValueName), Environment.OSVersion.Version.Build);
    }

    /// <summary>
    /// Desde Windows 11 22H2 viene activado, y mientras nadie toca el ajuste no hay valor en el registro.
    /// El atajo se registra sin error igualmente, así que solo se sabe por aquí.
    /// </summary>
    internal static bool IsReserved(object? value, int windowsBuild) => value is int enabled ? enabled != 0 : windowsBuild >= 22621;

    public static void OpenWindowsSetting() => ShellDialogs.Open(SettingsPage(Environment.OSVersion.Version.Build));

    /// <summary>
    /// La opción ha pasado de Accesibilidad → Teclado a Bluetooth y dispositivos → Teclado. Comprobado en la compilación
    /// 26300; en las anteriores se abre la de siempre, que en las que ya la han movido enlaza a la nueva.
    /// </summary>
    internal static string SettingsPage(int windowsBuild) =>
        windowsBuild >= 26300 ? "ms-settings:devices-keyboard" : "ms-settings:easeofaccess-keyboard";
}
