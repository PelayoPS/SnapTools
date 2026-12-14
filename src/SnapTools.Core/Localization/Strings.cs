using System.Globalization;

namespace SnapTools.Core.Localization;

/// <summary>
/// Textos de la parte Win32 (bandeja, overlay, avisos), que no puede usar los .resw de WinUI
/// porque el proceso residente no carga Windows App SDK (ADR-011). Español e inglés (QOL-14).
/// </summary>
public static class Strings
{
    private static bool s_spanish = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es";

    public static bool IsSpanish => s_spanish;

    /// <summary>"system", "es" o "en".</summary>
    public static void SetLanguage(string language) =>
        s_spanish = language switch
        {
            "es" => true,
            "en" => false,
            _ => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es",
        };

    private static string T(string en, string es) => s_spanish ? es : en;

    // Bandeja
    public static string CaptureRegion => T("Capture region", "Capturar región");
    public static string CaptureWindow => T("Capture window", "Capturar ventana");
    public static string CaptureScreen => T("Capture full screen", "Capturar pantalla completa");
    public static string CaptureAllScreens => T("Capture all monitors", "Capturar todos los monitores");
    public static string CaptureWithTimer(int s) => T($"Capture with {s} s timer", $"Captura con temporizador ({s} s)");
    public static string AfterCapture => T("After capture", "Después de capturar");
    public static string AfterOpenEditor => T("Open the editor", "Abrir el editor");
    public static string AfterCopy => T("Copy to clipboard", "Copiar al portapapeles");
    public static string AfterSave => T("Save to folder", "Guardar en la carpeta");
    public static string AfterCopyAndSave => T("Copy and save", "Copiar y guardar");
    public static string OpenCaptureFolder => T("Open captures folder", "Abrir carpeta de capturas");
    public static string OpenSettingsFile => T("Edit settings (JSON)", "Editar configuración (JSON)");
    public static string UsePrintScreen => T("Use the Print Screen key…", "Usar la tecla Impr Pant…");
    public static string Exit => T("Exit", "Salir");

    // Overlay
    public static string HintRegion => T(
        "Drag to select · Click a window · Space: window mode · Arrows: move cursor · Esc: cancel",
        "Arrastra para seleccionar · Clic en una ventana · Espacio: modo ventana · Flechas: mover cursor · Esc: cancelar");
    public static string HintWindow => T(
        "Click a window to capture it · Space: region mode · Esc: cancel",
        "Haz clic en una ventana para capturarla · Espacio: modo región · Esc: cancelar");
    public static string HintSelected => T(
        "Enter: confirm · Ctrl+C: copy · Arrows: move (Shift ×10) · Ctrl+arrows: resize · Right click: clear",
        "Enter: confirmar · Ctrl+C: copiar · Flechas: mover (Mayús ×10) · Ctrl+flechas: tamaño · Clic derecho: deshacer");

    // Avisos
    public static string CopiedTitle => T("Capture copied", "Captura copiada");
    public static string CopiedText(int w, int h) => T($"{w} × {h} px on the clipboard", $"{w} × {h} px en el portapapeles");
    public static string SavedTitle => T("Capture saved", "Captura guardada");
    public static string HotkeyFailedTitle => T("Shortcut unavailable", "Atajo no disponible");
    public static string HotkeyFailedText(string keys) =>
        T($"{keys} is already used by another app.", $"{keys} ya lo usa otra aplicación.");
    public static string PrintScreenTitle => T("Print Screen is reserved", "Impr Pant está reservada");
    public static string PrintScreenText => T(
        "Windows uses Print Screen for Snipping Tool. Click to change it in Settings, or use Ctrl+Shift+S.",
        "Windows usa Impr Pant para Recortes. Haz clic para cambiarlo en Configuración o usa Ctrl+Shift+S.");
    public static string AlreadyRunningTitle => T("SnapTools is already running", "SnapTools ya está en ejecución");
    public static string AlreadyRunningText => T("It is in the notification area.", "Está en el área de notificación de la barra de tareas.");
    public static string CaptureFailedTitle => T("Capture failed", "No se pudo capturar");
    public static string EditorFailedText => T("The editor could not be opened; the capture was copied.", "No se pudo abrir el editor; la captura se ha copiado.");
}
