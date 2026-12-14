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

    // Editor: herramientas (con su tecla)
    public static string ToolSelect => T("Select (V)", "Seleccionar (V)");
    public static string ToolPen => T("Pen (P)", "Lápiz (P)");
    public static string ToolHighlighter => T("Highlighter (H)", "Resaltador (H)");
    public static string ToolArrow => T("Arrow (A)", "Flecha (A)");
    public static string ToolLine => T("Line (L) · Shift: 45°", "Línea (L) · Mayús: 45°");
    public static string ToolRectangle => T("Rectangle (R) · Shift: square", "Rectángulo (R) · Mayús: cuadrado");
    public static string ToolEllipse => T("Ellipse (E) · Shift: circle", "Elipse (E) · Mayús: círculo");
    public static string ToolText => T("Text (T)", "Texto (T)");
    public static string ToolEraser => T("Eraser (X)", "Borrador (X)");
    public static string ToolCrop => T("Crop (C)", "Recortar (C)");
    public static string ToolEyedropper => T("Eyedropper (I)", "Cuentagotas (I)");

    // Editor: acciones
    public static string Undo => T("Undo (Ctrl+Z)", "Deshacer (Ctrl+Z)");
    public static string Redo => T("Redo (Ctrl+Y)", "Rehacer (Ctrl+Y)");
    public static string ZoomIn => T("Zoom in (Ctrl++)", "Acercar (Ctrl++)");
    public static string ZoomOut => T("Zoom out (Ctrl+-)", "Alejar (Ctrl+-)");
    public static string ZoomFit => T("Fit to window (Ctrl+0)", "Ajustar a la ventana (Ctrl+0)");
    public static string ZoomActual => T("Actual size (Ctrl+1)", "Tamaño real (Ctrl+1)");
    public static string Copy => T("Copy", "Copiar");
    public static string CopyTip => T("Copy image (Ctrl+C)", "Copiar imagen (Ctrl+C)");
    public static string Save => T("Save", "Guardar");
    public static string SaveTip => T("Save PNG to the captures folder (Ctrl+S)", "Guardar PNG en la carpeta de capturas (Ctrl+S)");
    public static string More => T("More options", "Más opciones");
    public static string Delete => T("Delete (Del)", "Eliminar (Supr)");
    public static string Theme => T("Theme", "Tema");
    public static string ThemeSystem => T("System", "Sistema");
    public static string ThemeLight => T("Light", "Claro");
    public static string ThemeDark => T("Dark", "Oscuro");

    // Editor: propiedades
    public static string Color => T("Color", "Color");
    public static string Width => T("Width", "Grosor");
    public static string Opacity => T("Opacity", "Opacidad");
    public static string DashSolid => T("Solid", "Continuo");
    public static string DashDash => T("Dashed", "Discontinuo");
    public static string DashDot => T("Dotted", "Punteado");
    public static string ArrowFilled => T("Filled head", "Punta rellena");
    public static string ArrowOpen => T("Open head", "Punta abierta");
    public static string ArrowDouble => T("Double", "Doble");
    public static string FillOutline => T("Outline", "Contorno");
    public static string FillFill => T("Fill", "Relleno");
    public static string FillBoth => T("Outline + fill", "Contorno y relleno");
    public static string FillColor => T("Fill color", "Color de relleno");
    public static string Font => T("Font", "Fuente");
    public static string Size => T("Size", "Tamaño");
    public static string Bold => T("Bold", "Negrita");
    public static string TextBackground => T("Background", "Fondo");
    public static string TextOutline => T("Outline", "Contorno");
    public static string RecentColors => T("Recent", "Recientes");
    public static string MoreColors => T("More colors…", "Más colores…");
    public static string PickFromImage => T("Pick from image", "Tomar de la imagen");
    public static string AspectFree => T("Free", "Libre");
    public static string ApplyCrop => T("Apply (Enter)", "Aplicar (Enter)");
    public static string ResetCrop => T("Remove crop", "Quitar recorte");
    public static string CropHint => T("Drag the handles or draw a new area · Esc: cancel", "Arrastra los tiradores o dibuja una zona nueva · Esc: cancelar");
    public static string EyedropperHint => T("Click the image to pick a color · Esc: cancel", "Haz clic en la imagen para tomar un color · Esc: cancelar");
    public static string SelectionCount(int n) => T(n == 1 ? "1 object selected" : $"{n} objects selected", n == 1 ? "1 objeto seleccionado" : $"{n} objetos seleccionados");

    // Editor: mensajes
    public static string EditorTitle => T("SnapTools editor", "Editor de SnapTools");
    public static string CopiedToClipboard => T("Copied to the clipboard", "Copiado al portapapeles");
    public static string CopyFailed => T("Could not open the clipboard", "No se pudo abrir el portapapeles");
    public static string SavedTo(string path) => T($"Saved: {path}", $"Guardado: {path}");
    public static string SaveFailed(string error) => T($"Could not save: {error}", $"No se pudo guardar: {error}");
    public static string ColorPicked(string hex) => T($"Color {hex}", $"Color {hex}");
}
