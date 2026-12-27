using Microsoft.Win32;

namespace SnapTools.Interop;

/// <summary>Color de acento y tema elegidos en Windows, leídos del registro: el residente no carga WinUI.</summary>
public static class SystemTheme
{
    private const string Root = @"Software\Microsoft\Windows\CurrentVersion\";

    /// <summary>Tema claro para las aplicaciones. Sin el valor, Windows usa el claro.</summary>
    public static bool AppsUseLight
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(Root + @"Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is not 0;
        }
    }

    /// <summary>Siete tonos del acento, del más claro al más oscuro, en grupos de cuatro bytes (R, G, B y uno sin uso). Null si no está.</summary>
    public static byte[]? AccentPalette()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Root + @"Explorer\Accent");
        return key?.GetValue("AccentPalette") is byte[] { Length: >= 28 } palette ? palette : null;
    }
}
