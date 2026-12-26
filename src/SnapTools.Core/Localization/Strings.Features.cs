namespace SnapTools.Core.Localization;

/// <summary>Textos de las funciones (historial, fijar, OCR, barra rápida, contador, foco…).</summary>
public static partial class Strings
{
    // Editor: herramientas nuevas
    public static string ToolCounter => T("Numbered step (N)", "Contador numerado (N)");
    public static string ToolSpotlight => T("Spotlight: dim everything else (F)", "Foco: oscurecer el resto (F)");
    public static string CounterHint => T("Click to place the next number", "Haz clic para colocar el siguiente número");
    public static string SpotlightHint => T("Drag over the area to highlight · Shift: square or circle",
        "Arrastra sobre la zona que quieres destacar · Mayús: cuadrado o círculo");
    public static string Number => T("Number", "Número");
    public static string Dim => T("Dim", "Oscurecer");
    public static string ShapeRectangle => T("Rectangle", "Rectángulo");
    public static string ShapeEllipse => T("Ellipse", "Elipse");

    // Editor: imagen
    public static string RotateRight => T("Rotate right (Ctrl+R)", "Girar a la derecha (Ctrl+R)");
    public static string RotateLeft => T("Rotate left", "Girar a la izquierda");
    public static string FlipHorizontal => T("Flip horizontally", "Voltear horizontalmente");
    public static string FlipVertical => T("Flip vertically", "Voltear verticalmente");
    public static string ResizeImage => T("Resize image…", "Cambiar tamaño de la imagen…");
    public static string ImageWidth => T("Width", "Ancho");
    public static string ImageHeight => T("Height", "Alto");
    public static string KeepAspect => T("Keep aspect ratio", "Mantener proporción");
    public static string Apply => T("Apply", "Aplicar");
    public static string Percent => T("Percent", "Porcentaje");
    public static string OpenFile => T("Open… (Ctrl+O)", "Abrir… (Ctrl+O)");
    public static string OpenImageTitle => T("Open image or project", "Abrir imagen o proyecto");
    public static string ImagesAndProjects => T("Images and projects", "Imágenes y proyectos");
    public static string FormatProject => T("SnapTools project (editable)", "Proyecto de SnapTools (editable)");
    public static string PinToScreen => T("Pin to screen", "Fijar en pantalla");
    public static string ExtractText => T("Extract text (OCR)", "Extraer texto (OCR)");
    public static string OpenFailed(string message) => T($"Could not open the file: {message}", $"No se pudo abrir el archivo: {message}");

    // OCR
    public static string OcrCopied(int chars) => T($"Text copied ({chars} characters)", $"Texto copiado ({chars} caracteres)");
    public static string OcrNothing => T("No text found in the selection", "No se ha encontrado texto en la selección");
    public static string OcrNoLanguage => T("Text recognition is not available: install a language with OCR support in Settings › Time & language › Language",
        "El reconocimiento de texto no está disponible: instala un idioma con OCR en Configuración › Hora e idioma › Idioma");
    public static string OcrTitle => T("Text recognition", "Reconocimiento de texto");

    // Barra rápida del overlay
    public static string QuickCopy => T("Copy (Ctrl+C)", "Copiar (Ctrl+C)");
    public static string QuickSave => T("Save (Ctrl+S)", "Guardar (Ctrl+S)");
    public static string QuickEdit => T("Edit (E)", "Editar (E)");
    public static string QuickOcr => T("Extract text (T)", "Extraer texto (T)");
    public static string QuickPin => T("Pin (P)", "Fijar (P)");
    public static string QuickCancel => T("Cancel (Esc)", "Cancelar (Esc)");

    // Notificación con acciones
    public static string NotifyOpen => T("Open", "Abrir");
    public static string NotifyEdit => T("Edit", "Editar");
    public static string NotifyFolder => T("Folder", "Carpeta");
    public static string NotifySaved => T("Capture saved", "Captura guardada");
    public static string NotifyCopied => T("Capture copied", "Captura copiada");

    // Fijar
    public static string PinCopy => T("Copy", "Copiar");
    public static string PinSave => T("Save to folder", "Guardar en la carpeta");
    public static string PinEdit => T("Open in editor", "Abrir en el editor");
    public static string PinOpacity(int percent) => T($"Opacity {percent} %", $"Opacidad {percent} %");
    public static string PinZoomReset => T("Actual size (0)", "Tamaño real (0)");
    public static string PinClose => T("Close (Esc)", "Cerrar (Esc)");
    public static string PinEscHint => T("Esc to close", "Esc para cerrar");
    public static string PinCloseAll => T("Close all pins", "Cerrar todas las fijadas");

    // Bandeja
    public static string OpenImage => T("Open image…", "Abrir imagen…");
    public static string PasteFromClipboard => T("Edit image from clipboard", "Editar imagen del portapapeles");
    public static string ClipboardEmpty => T("The clipboard has no image", "El portapapeles no contiene ninguna imagen");
    public static string RepeatLastRegion => T("Repeat last region", "Repetir la última región");
    public static string NoLastRegion => T("There is no previous region to repeat yet", "Todavía no hay ninguna región anterior que repetir");
    public static string CaptureWindowList => T("Capture window from list", "Capturar ventana de la lista");
    public static string Minimized => T("minimized", "minimizada");
    public static string History => T("History…", "Historial…");
    public static string ExtractTextFromScreen => T("Extract text from screen", "Extraer texto de la pantalla");

    // Historial
    public static string HistoryTitle => T("SnapTools · History", "SnapTools · Historial");
    public static string HistorySearch => T("Search by app, window title or date", "Buscar por app, título de ventana o fecha");
    public static string HistoryEmpty => T("No captures yet", "Todavía no hay capturas");
    public static string HistoryNoMatches => T("No captures match the search", "Ninguna captura coincide con la búsqueda");
    public static string HistoryCount(int n, string size) => T(n == 1 ? $"1 capture · {size}" : $"{n} captures · {size}", n == 1 ? $"1 captura · {size}" : $"{n} capturas · {size}");
    public static string HistoryOpen => T("Open in editor", "Abrir en el editor");
    public static string HistoryCopy => T("Copy", "Copiar");
    public static string HistoryShowFile => T("Show in folder", "Mostrar en la carpeta");
    public static string HistoryDelete => T("Delete", "Eliminar");
    public static string HistoryDeleteFailed => T("Could not delete it: another app is using it", "No se pudo eliminar: la está usando otra aplicación");
    public static string HistoryClear => T("Delete all", "Eliminar todo");
    public static string HistoryClearConfirm => T("Delete all captures from the history? This cannot be undone.",
        "¿Eliminar todas las capturas del historial? No se puede deshacer.");

    // Recuperación
    public static string RecoveryTitle => T("SnapTools · Recover", "SnapTools · Recuperar");
    public static string RecoveryFound(int n) => T(
        n == 1 ? "An edit was not closed properly. Do you want to recover it?" : $"{n} edits were not closed properly. Do you want to recover them?",
        n == 1 ? "Una edición no se cerró correctamente. ¿Quieres recuperarla?" : $"{n} ediciones no se cerraron correctamente. ¿Quieres recuperarlas?");

    // Configuración
    public static string SettingsHistory => T("History", "Historial");
    public static string HistoryEnabled => T("Keep a history of captures", "Guardar un historial de capturas");
    public static string HistoryMaxItems => T("Maximum captures", "Máximo de capturas");
    public static string HistoryMaxMegabytes => T("Maximum size (MB)", "Tamaño máximo (MB)");
    public static string ModeBar => T("Show the capture modes at the top of the screen", "Mostrar los modos de captura en la parte superior de la pantalla");
    public static string QuickBar => T("Show the quick action bar after selecting", "Mostrar la barra de acciones rápidas al seleccionar");
    public static string IncludeCursor => T("Include the mouse pointer", "Incluir el puntero del ratón");
    public static string SnapToEdges => T("Snap the selection to window edges (Alt disables)", "Ajustar la selección a los bordes de ventanas (Alt lo desactiva)");
    public static string WindowShadow => T("Add a shadow to window captures", "Añadir sombra a las capturas de ventana");
}
