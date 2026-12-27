using System.Globalization;
using SnapTools.Core.Settings;

namespace SnapTools.Core.Localization;

/// <summary>
/// Todos los textos de la app, en español e inglés. No se usan los .resw de WinUI porque el
/// proceso residente no carga Windows App SDK y así los dos procesos comparten los mismos.
/// </summary>
public static partial class Strings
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
        "Drag to select · Click or Tab: pick a window · Space: window mode · Arrows: move cursor · Esc: cancel",
        "Arrastra para seleccionar · Clic o Tab: elegir ventana · Espacio: modo ventana · Flechas: mover cursor · Esc: cancelar");
    public static string HintWindow => T(
        "Click a window to capture it · Tab: next window · Enter: capture · Space: region mode · Esc: cancel",
        "Haz clic en una ventana para capturarla · Tab: siguiente ventana · Intro: capturar · Espacio: modo región · Esc: cancelar");
    public static string HintSelected => T(
        "Enter: confirm · Ctrl+C: copy · Arrows: move (Shift ×10) · Ctrl+arrows: resize · Tab: next window · Right click: clear",
        "Intro: confirmar · Ctrl+C: copiar · Flechas: mover (Mayús ×10) · Ctrl+flechas: tamaño · Tab: otra ventana · Clic derecho: deshacer");

    // Barra de modos del overlay: se leen debajo de la barra, con la tecla entre paréntesis
    public static string ModeRegion => T("Capture a region (1)", "Capturar una región (1)");
    public static string ModeWindow => T("Capture a window (2)", "Capturar una ventana (2)");
    public static string ModeScreen => T("Capture this whole monitor (3)", "Capturar este monitor completo (3)");
    public static string ModeAllScreens => T("Capture all monitors (4)", "Capturar todos los monitores (4)");
    public static string ModeTimer(int s) => T($"Wait {s} s, then choose what to capture (5)", $"Esperar {s} s y después elegir qué capturar (5)");

    // Ventana principal
    public static string MainTitle => "SnapTools";
    public static string MainHint(string keys) => T($"Press {keys} to start a capture", $"Pulsa {keys} para empezar una captura");
    public static string MainHintNoShortcut => T("Choose New to start a capture", "Elige Nueva para empezar una captura");
    public static string WhatToCapture => T("What to capture", "Qué capturar");
    public static string DelayTip(int s) => T("Wait before capturing: ", "Esperar antes de capturar: ") + (s == 0 ? T("no", "no") : Seconds(s));
    private static string Seconds(int s) => s == 1 ? T("1 second", "1 segundo") : T($"{s} seconds", $"{s} segundos");
    public static string KeepInTray => T("Keep SnapTools in the notification area when its window is closed", "Al cerrar la ventana, seguir en la bandeja");
    public static string TrayNoticeTitle => T("SnapTools is still running", "SnapTools sigue en la bandeja");
    public static string TrayNoticeText => T("That way the shortcuts keep working.", "Así siguen funcionando los atajos.");
    public static string OpenApp => T("Open SnapTools", "Abrir SnapTools");
    public static string ExitApp => T("Exit SnapTools", "Salir de SnapTools");

    // Avisos
    public static string CopiedText(int w, int h) => T($"{w} × {h} px on the clipboard", $"{w} × {h} px en el portapapeles");
    public static string HotkeyFailedTitle => T("Shortcut unavailable", "Atajo no disponible");
    public static string HotkeyFailedText(string keys) =>
        T($"{keys} is already used by another app.", $"{keys} ya lo usa otra aplicación.");
    public static string PrintScreenTitle => T("Print Screen is reserved", "Impr Pant está reservada");
    public static string PrintScreenText => T(
        "Windows uses Print Screen for Snipping Tool. Click to change it in Settings, or use Ctrl+Shift+S.",
        "Windows usa Impr Pant para Recortes. Haz clic para cambiarlo en Configuración o usa Ctrl+Mayús+S.");
    public static string CaptureFailedTitle => T("Capture failed", "No se pudo capturar");
    public static string EditorAndCopyFailedText => T("The editor could not be opened and the capture could not be copied.", "No se pudo abrir el editor ni copiar la captura.");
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
    public static string ToolRedact => T("Redact: box, pixelate or blur (B)", "Censurar: tapar, pixelar o desenfocar (B)");

    /// <summary>Nombre corto de la herramienta, sin tecla ni explicación.</summary>
    public static string ToolName(ToolKind kind) => kind switch
    {
        ToolKind.Select => T("Select", "Seleccionar"),
        ToolKind.Pen => T("Pen", "Lápiz"),
        ToolKind.Highlighter => T("Highlighter", "Resaltador"),
        ToolKind.Redact => T("Redact", "Censurar"),
        ToolKind.Eraser => T("Eraser", "Borrador"),
        ToolKind.Crop => T("Crop", "Recortar"),
        ToolKind.Eyedropper => T("Eyedropper", "Cuentagotas"),
        _ => ObjectName(kind),
    };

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
    public static string SaveTip => T("Save to the captures folder (Ctrl+S)", "Guardar en la carpeta de capturas (Ctrl+S)");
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
    public static string ApplyCrop => T("Apply (Enter)", "Aplicar (Intro)");
    public static string ResetCrop => T("Remove crop", "Quitar recorte");
    public static string CropHint => T("Drag the handles or draw a new area · Esc: cancel", "Arrastra los tiradores o dibuja una zona nueva · Esc: cancelar");
    public static string EyedropperHint => T("Click the image to pick a color · Esc: cancel", "Haz clic en la imagen para tomar un color · Esc: cancelar");
    public static string SelectionCount(int n) => T(n == 1 ? "1 object selected" : $"{n} objects selected", n == 1 ? "1 objeto seleccionado" : $"{n} objetos seleccionados");

    // Editor: mensajes
    public static string NewCapture => T("New", "Nueva");
    public static string NewCaptureTip => T("New capture (Ctrl+N)", "Nueva captura (Ctrl+N)");
    public static string EditorTitle => T("SnapTools editor", "Editor de SnapTools");
    public static string CopiedToClipboard => T("Copied to the clipboard", "Copiado al portapapeles");
    public static string CopyFailed => T("Could not open the clipboard", "No se pudo abrir el portapapeles");
    public static string CopyFailedText => T("Another app may be using it. Try again.", "Puede que lo esté usando otra aplicación. Inténtalo de nuevo.");
    public static string SavedTo(string path) => T($"Saved: {path}", $"Guardado: {path}");
    public static string SaveFailed(string error) => T($"Could not save: {error}", $"No se pudo guardar: {error}");
    public static string ColorPicked(string hex) => T($"Color {hex}", $"Color {hex}");

    // Censura, presentación y exportación
    public static string RedactPixelate => T("Pixelate", "Pixelar");
    public static string RedactBlur => T("Blur", "Desenfocar");
    public static string RedactSolid => T("Solid box", "Caja sólida");
    public static string BlockSize => T("Block", "Bloque");
    public static string Strength => T("Strength", "Intensidad");
    public static string RedactHint => T("Drag over the area to hide · The original pixels are replaced on export",
        "Arrastra sobre la zona que quieres ocultar · Al exportar se sustituyen los píxeles originales");
    public static string Frame => T("Border and shadow", "Borde y sombra");
    public static string Border => T("Border", "Borde");
    public static string Corners => T("Rounded corners", "Esquinas redondeadas");
    public static string Shadow => T("Shadow", "Sombra");
    public static string ShadowBlur => T("Blur", "Difuminado");
    public static string ShadowOffset => T("Offset", "Desplazamiento");
    public static string ApplyToNewCaptures => T("Apply to every new capture", "Aplicar a cada captura nueva");
    public static string SaveAs => T("Save as…", "Guardar como…");
    public static string SaveAsTip => T("Save as… (F12)", "Guardar como… (F12)");
    public static string ShowInFolder => T("Show in folder", "Mostrar en la carpeta");
    public static string OpenWith => T("Open with…", "Abrir con…");
    public static string DragImage => T("Drag the image to another app", "Arrastra la imagen a otra aplicación");
    public static string FormatPng => T("PNG image", "Imagen PNG");
    public static string FormatJpeg => T("JPEG image", "Imagen JPEG");
    public static string FormatWebP => T("WebP image", "Imagen WebP");
    public static string FormatBmp => T("Bitmap image", "Imagen de mapa de bits");
    public static string Settings => T("Settings…", "Configuración…");

    // Ventana de configuración
    public static string SettingsTitle => T("SnapTools settings", "Configuración de SnapTools");
    public static string SectionGeneral => T("General", "General");
    public static string SectionHotkeys => T("Hotkeys", "Atajos");
    public static string SectionCapture => T("Capture", "Captura");
    public static string SectionSaving => T("Saving", "Guardado");
    public static string SectionEditor => T("Editor", "Editor");
    public static string Language => T("Language", "Idioma");
    public static string LanguageSystem => T("System", "Sistema");
    public static string ShowNotificationsOption => T("Show notifications after copying or saving", "Mostrar notificaciones al copiar o guardar");
    public static string RecordHotkey => T("Press the key combination… (Esc cancels, Backspace clears)", "Pulsa la combinación… (Esc cancela, Retroceso borra)");
    public static string AddHotkey => T("Add", "Añadir");
    public static string ResetDefaults => T("Restore defaults", "Restaurar valores por defecto");
    public static string HotkeyInUse(string action) => T($"Already used by \"{action}\"", $"Ya lo usa «{action}»");
    public static string AfterCaptureName(AfterCaptureAction a) => a switch
    {
        AfterCaptureAction.CopyToClipboard => AfterCopy,
        AfterCaptureAction.SaveToFile => AfterSave,
        AfterCaptureAction.CopyAndSave => AfterCopyAndSave,
        _ => AfterOpenEditor,
    };

    public static string HotkeyName(HotkeyAction a) => a switch
    {
        HotkeyAction.CaptureRegion => CaptureRegion,
        HotkeyAction.CaptureWindow => CaptureWindow,
        HotkeyAction.CaptureScreen => CaptureScreen,
        HotkeyAction.CaptureAllScreens => CaptureAllScreens,
        HotkeyAction.CaptureWithTimer => T("Capture with timer", "Captura con temporizador"),
        HotkeyAction.RepeatLastRegion => T("Repeat last region", "Repetir última región"),
        HotkeyAction.Ocr => T("Extract text (OCR)", "Extraer texto (OCR)"),
        HotkeyAction.OpenHistory => T("Open history", "Abrir historial"),
        _ => a.ToString(),
    };
    public static string TimerSecondsOption => T("Timer (seconds)", "Temporizador (segundos)");
    public static string MagnifierOption => T("Show magnifier while selecting", "Mostrar lupa al seleccionar");
    public static string ConfirmOnMouseUpOption => T("Confirm the region when releasing the mouse", "Confirmar la región al soltar el ratón");
    public static string SaveFolder => T("Captures folder", "Carpeta de capturas");
    public static string Browse => T("Browse…", "Examinar…");
    public static string FileNameTemplate => T("File name", "Nombre de archivo");
    public static string TemplateTokens => T("Tokens: {date} {time} {app} {window_title} {width} {height} {counter}", "Variables: {fecha} {hora} {app} {titulo_ventana} {ancho} {alto} {contador}");
    public static string Preview(string text) => T($"Preview: {text}", $"Vista previa: {text}");
    public static string Format => T("Format", "Formato");
    public static string JpegQualityOption => T("JPEG quality", "Calidad JPEG");
    public static string WebPQualityOption => T("WebP quality (100 = lossless)", "Calidad WebP (100 = sin pérdida)");
    public static string AutoSaveOption => T("Also save a copy of every capture automatically", "Guardar también una copia de cada captura automáticamente");
    public static string ResetToolStyles => T("Reset tool styles", "Restablecer estilos de las herramientas");
    public static string SettingsSavedHint => T("Changes apply immediately.", "Los cambios se aplican al momento.");
}
