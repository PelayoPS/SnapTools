using SnapTools.Core.Imaging;
using SnapTools.Core.Settings;

namespace SnapTools.Core.Localization;

/// <summary>Textos del programa en sí (teclas, inicio con Windows, bienvenida, accesibilidad, mensajes de error).</summary>
public static partial class Strings
{
    // Nombres de las teclas al mostrar un atajo (en settings.json se guardan en inglés)
    public static string KeyShift => T("Shift", "Mayús");
    public static string KeyPrintScreen => T("Print Screen", "Impr Pant");
    public static string KeyPause => T("Pause", "Pausa");
    public static string KeyBackspace => T("Backspace", "Retroceso");
    public static string KeyEnter => T("Enter", "Intro");
    public static string KeySpace => T("Space", "Espacio");
    public static string KeyPageUp => T("Page Up", "Re Pág");
    public static string KeyPageDown => T("Page Down", "Av Pág");
    public static string KeyHome => T("Home", "Inicio");
    public static string KeyEnd => T("End", "Fin");
    public static string KeyInsert => T("Insert", "Insertar");
    public static string KeyDelete => T("Delete", "Supr");
    public static string KeyLeft => T("Left", "Izquierda");
    public static string KeyUp => T("Up", "Arriba");
    public static string KeyRight => T("Right", "Derecha");
    public static string KeyDown => T("Down", "Abajo");
    public static string KeyNumPad => T("Num ", "Núm ");

    // Overlay para el lector de pantalla y el teclado
    public static string OverlayNameRegion => T(
        "SnapTools, select a region of the screen. Tab goes through the windows, arrows move the selection, Control plus arrows resize it, Enter confirms and Escape cancels.",
        "SnapTools, selecciona una región de la pantalla. Tabulador recorre las ventanas, las flechas mueven la selección, Control más flechas cambian su tamaño, Intro confirma y Escape cancela.") + ModeKeys;
    public static string OverlayNameWindow => T(
        "SnapTools, choose a window. Tab goes to the next one, Enter captures it and Escape cancels.",
        "SnapTools, elige una ventana. Tabulador pasa a la siguiente, Intro la captura y Escape cancela.") + ModeKeys;
    private static string ModeKeys => T(
        " Keys 1 to 5 choose a region, a window, this monitor, all monitors or the timer.",
        " Las teclas 1 a 5 eligen región, ventana, este monitor, todos los monitores o temporizador.");
    public static string TargetDescription(string name, int w, int h, int position, int count) =>
        T($"{name}, {w} by {h}, {position} of {count}", $"{name}, {w} por {h}, {position} de {count}");
    public static string SelectionDescription(int w, int h, int x, int y) => T($"{w} by {h}, at {x}, {y}", $"{w} por {h}, en {x}, {y}");
    public static string UntitledWindow => T("Untitled window", "Ventana sin título");
    public static string MonitorName(int number) => T($"Monitor {number}, full", $"Monitor {number} completo");
    public static string ColorCopied(string hex) => T($"Color {hex} copied", $"Color {hex} copiado");
    public static string CountdownName => T("SnapTools timer", "Temporizador de SnapTools");
    public static string PinName(int w, int h) => T($"Pinned image, {w} by {h}. Arrows move it, plus and minus zoom, Escape closes it.",
        $"Imagen fijada, {w} por {h}. Las flechas la mueven, más y menos cambian el tamaño y Escape la cierra.");

    // Avisos del residente
    public static string PortableReadOnlyTitle => T("Read-only folder", "Carpeta de solo lectura");
    public static string PortableReadOnlyText => T("SnapTools cannot write in its own folder, so it is using your user profile. Move it to another folder to make it portable.",
        "SnapTools no puede escribir en su carpeta y está usando tu perfil de usuario. Muévelo a otra carpeta para que sea portable.");
    public static string RecoverEdits(int n) => T(n == 1 ? "Recover the unclosed edit" : $"Recover {n} unclosed edits",
        n == 1 ? "Recuperar la edición sin cerrar" : $"Recuperar {n} ediciones sin cerrar");

    // Iniciar con Windows
    public static string StartWithWindows => T("Start with Windows", "Iniciar con Windows");
    public static string StartupDisabledByUser => T("It is turned off in Windows. Turn it on in Startup apps.",
        "Está desactivado en Windows. Actívalo en Aplicaciones de inicio.");
    public static string StartupByPolicy => T("This option is managed by your organization.", "Tu organización administra esta opción.");
    public static string StartupFailed => T("Windows did not allow checking or changing this option.", "Windows no ha dejado consultar o cambiar esta opción.");
    public static string OpenStartupApps => T("Open Startup apps…", "Abrir Aplicaciones de inicio…");

    // Configuración
    public static string HotkeyNeedsModifier => T("Add Ctrl, Alt or Windows to that key", "Añade Ctrl, Alt o Windows a esa tecla");
    public static string HistoryPrivacy => T("The captures are stored on this device only, exactly as they were taken (before any redaction).",
        "Las capturas se guardan solo en este equipo y tal como se hicieron (antes de censurar nada).");
    public static string SectionAbout => T("About", "Acerca de");
    public static string LicenseName => T("MIT license", "Licencia MIT");
    public static string PrivacySummary => T("SnapTools does not collect any data. It only goes online to look for new versions on GitHub, if you let it, and to download them if you ask.",
        "SnapTools no recoge ningún dato. Solo se conecta a Internet para buscar versiones nuevas en GitHub, si se lo permites, y descargarlas si se lo pides.");

    // Versiones nuevas
    public static string CheckForUpdates => T("Look for new versions once a week", "Buscar versiones nuevas una vez por semana");
    public static string UpdateSearch => T("Look for updates now", "Buscar ahora");
    public static string UpdateSearching => T("Looking…", "Buscando…");
    public static string UpdateNone => T("You have the latest version.", "Tienes la última versión.");
    public static string UpdateFailed => T("Could not check. Try again later.", "No se pudo comprobar. Prueba más tarde.");
    public static string UpdateTitle(string version) => T($"SnapTools {version} is available", $"Ya está disponible SnapTools {version}");
    public static string UpdateText => T("See what is new and download it.", "Mira qué cambia y descárgala.");
    public static string UpdateView => T("View version", "Ver versión");
    public static string UpdateMenu(string version) => T($"New version: {version}", $"Versión nueva: {version}");
    public static string UpdateInstall => T("Update", "Actualizar");
    public static string UpdateRestarts => T("SnapTools will close and open again on its own.", "SnapTools se cerrará y se volverá a abrir solo.");
    public static string UpdateDownloading(string version) => T($"Downloading SnapTools {version}…", $"Descargando SnapTools {version}…");
    public static string UpdateNotInstalled => T("SnapTools has not been updated", "SnapTools no se ha actualizado");
    public static string UpdateDownloadFailed => T("Could not download the new version. Try again later.", "No se pudo descargar la versión nueva. Prueba más tarde.");
    public static string UpdateUntrusted => T("The download is not signed by SnapTools, so it was not opened.", "La descarga no lleva la firma de SnapTools y no se ha abierto.");
    public static string UpdatedTitle(string version) => T($"SnapTools has been updated to {version}", $"SnapTools se ha actualizado a la {version}");
    public static string UpdatedText => T("Your settings and history are still here.", "Tu configuración y tu historial siguen aquí.");
    public static string UserData(string path) => T($"Your settings are in {path}", $"Tu configuración está en {path}");
    public static string PortableData(string path) => T($"Portable mode: everything is stored in {path}", $"Modo portable: todo se guarda en {path}");
    public static string OpenDataFolder => T("Open data folder", "Abrir carpeta de datos");
    public static string OpenLogFolder => T("Open logs", "Abrir registros");
    public static string ShowWelcome => T("Show welcome", "Ver la bienvenida");

    // Bienvenida (primer arranque)
    public static string WelcomeTitle => T("Welcome to SnapTools", "Te damos la bienvenida a SnapTools");
    public static string WelcomeText => T("SnapTools stays in the notification area, next to the clock. Capture at any time with these shortcuts:",
        "SnapTools se queda en el área de notificación, junto al reloj. Captura en cualquier momento con estos atajos:");
    public static string WelcomeOr => T("or", "o");
    public static string WelcomePrintScreen => T("Windows is using Print Screen for Snipping Tool. To use it here, turn off that option in Windows.",
        "Windows está usando Impr Pant para la Herramienta Recortes. Para usarla aquí, desactiva esa opción en Windows.");
    public static string WelcomePrintScreenButton => T("Open Windows settings…", "Abrir la configuración de Windows…");
    public static string WelcomeOptions => T("Options", "Opciones");
    public static string WelcomeStart => T("Get started", "Empezar");

    // Historial
    public static string HistoryFiltered(int visible, int total) => T($"{visible} of {total} captures", $"{visible} de {total} capturas");

    // Tipo de captura (historial)
    public static string CaptureKindName(CaptureKind kind) => kind switch
    {
        CaptureKind.Window => T("Window", "Ventana"),
        CaptureKind.Screen => T("Full screen", "Pantalla completa"),
        CaptureKind.AllScreens => T("All monitors", "Todos los monitores"),
        CaptureKind.File => T("File", "Archivo"),
        CaptureKind.Clipboard => T("Clipboard", "Portapapeles"),
        _ => T("Region", "Región"),
    };

    // Editor: nombres para el lector de pantalla
    public static string CanvasName(int w, int h) => T($"Image, {w} by {h} pixels", $"Imagen, {w} por {h} píxeles");
    public static string CanvasHelp => T("With the Select tool, Tab goes through the objects, arrows move them and Delete removes them.",
        "Con la herramienta Seleccionar, Tabulador recorre los objetos, las flechas los mueven y Suprimir los borra.");
    public static string SelectHint => T("Click or Tab: select an object · Double click: edit a text", "Clic o Tab: elegir un objeto · Doble clic: editar un texto");
    public static string ObjectName(ToolKind kind) => kind switch
    {
        ToolKind.Pen => T("Pen stroke", "Trazo de lápiz"),
        ToolKind.Highlighter => T("Highlight", "Resaltado"),
        ToolKind.Arrow => T("Arrow", "Flecha"),
        ToolKind.Line => T("Line", "Línea"),
        ToolKind.Rectangle => T("Rectangle", "Rectángulo"),
        ToolKind.Ellipse => T("Ellipse", "Elipse"),
        ToolKind.Text => T("Text", "Texto"),
        ToolKind.Redact => T("Redaction", "Censura"),
        ToolKind.Counter => T("Numbered step", "Contador"),
        ToolKind.Spotlight => T("Spotlight", "Foco"),
        _ => T("Object", "Objeto"),
    };
    public static string ObjectPosition(string name, int position, int count) => T($"{name}, {position} of {count}", $"{name}, {position} de {count}");
    public static string ObjectDeleted => T("Deleted", "Eliminado");
    public static string DashStyleName => T("Line style", "Tipo de línea");
    public static string ArrowStyleName => T("Arrowhead", "Tipo de punta");
    public static string FillModeName => T("Fill", "Relleno");
    public static string RedactionKindName => T("Redaction type", "Tipo de censura");
    public static string SpotlightShapeName => T("Spotlight shape", "Forma del foco");
    public static string AspectName => T("Aspect ratio", "Proporción");
    public static string BorderWidthName => T("Border width", "Grosor del borde");
    public static string CornerRadiusName => T("Corner radius", "Radio de las esquinas");
    public static string DecreaseValue(string name) => T($"Decrease: {name}", $"Reducir: {name}");
    public static string IncreaseValue(string name) => T($"Increase: {name}", $"Aumentar: {name}");
    public static string ResizeTooLarge(int w, int h) => T($"{w} × {h} px is too large.", $"{w} × {h} px es demasiado grande.");

    public static string ColorRed => T("Red", "Rojo");
    public static string ColorGreen => T("Green", "Verde");
    public static string ColorBlue => T("Blue", "Azul");
    public static string ColorHex => T("Hexadecimal code", "Código hexadecimal");

    /// <summary>Nombre de los colores de la paleta; los demás se identifican por su código.</summary>
    public static string ColorName(string hex) => hex.ToUpperInvariant() switch
    {
        "#E81123" => ColorRed,
        "#F7630C" => T("Orange", "Naranja"),
        "#FFE600" => T("Yellow", "Amarillo"),
        "#16C60C" => ColorGreen,
        "#00B7C3" => T("Turquoise", "Turquesa"),
        "#0078D4" => ColorBlue,
        "#8764B8" => T("Purple", "Morado"),
        "#E3008C" => T("Pink", "Rosa"),
        "#A80000" => T("Dark red", "Rojo oscuro"),
        "#8E562E" => T("Brown", "Marrón"),
        "#107C10" => T("Dark green", "Verde oscuro"),
        "#003E92" => T("Dark blue", "Azul oscuro"),
        "#000000" => T("Black", "Negro"),
        "#767676" => T("Gray", "Gris"),
        "#CCCCCC" => T("Light gray", "Gris claro"),
        "#FFFFFF" => T("White", "Blanco"),
        _ => hex,
    };

    // Cerrar el editor con cambios
    public static string UnsavedChanges => T("Save the changes before closing?", "¿Guardar los cambios antes de cerrar?");
    public static string UnsavedChangesText => T("If you close now, what you have changed since you last saved or copied the image will be lost.",
        "Si cierras ahora, se perderá lo que has cambiado desde la última vez que guardaste o copiaste la imagen.");
    public static string UnsavedSave => T("Save the image\nIn your captures folder.", "Guardar la imagen\nEn tu carpeta de capturas.");
    public static string UnsavedSaveAs => T("Save as…\nChoose the folder and the format, or an editable project.", "Guardar como…\nElige la carpeta y el formato, o un proyecto editable.");
    public static string UnsavedDiscard => T("Close without saving", "Cerrar sin guardar");

    // Proyecto con censuras o recorte
    public static string ProjectKeepsOriginal => T("The project keeps the original image", "El proyecto conserva la imagen original");
    public static string ProjectKeepsOriginalText(bool redacted, bool cropped) => (redacted, cropped) switch
    {
        (true, true) => T(
            "Anyone who opens the .snapt file could remove the redaction or the crop and see what they hide.",
            "Quien abra el archivo .snapt podría quitar la censura o el recorte y ver lo que ocultan."),
        (false, true) => T(
            "Anyone who opens the .snapt file could remove the crop and see what was left out.",
            "Quien abra el archivo .snapt podría quitar el recorte y ver lo que queda fuera."),
        _ => T(
            "Anyone who opens the .snapt file could remove the redaction and see what is underneath.",
            "Quien abra el archivo .snapt podría quitar la censura y ver lo que hay debajo."),
    };
    public static string ProjectSaveEditable(bool redacted) => redacted
        ? T("Save it editable\nFor your own use: the redaction can be changed or removed later.",
            "Guardarlo editable\nPara ti: podrás cambiar o quitar la censura más adelante.")
        : T("Save it editable\nFor your own use: the crop can be changed or removed later.",
            "Guardarlo editable\nPara ti: podrás cambiar o quitar el recorte más adelante.");
    public static string ProjectSaveCropped => T(
        "Save only the cropped area\nTo share it: what is cropped out is not in the file. What you drew stays editable.",
        "Guardar solo la zona recortada\nPara compartirlo: lo que queda fuera no va en el archivo. Lo dibujado sigue siendo editable.");
    public static string ProjectSaveRedacted => T(
        "Save it with the redaction applied\nTo share it: what is redacted or cropped out is not in the file. What you drew on top stays editable.",
        "Guardarlo con la censura aplicada\nPara compartirlo: lo censurado y lo recortado no van en el archivo. Lo dibujado encima sigue siendo editable.");

    // Errores al abrir archivos
    public static string ProjectNoDocument => T("the project has no document.json.", "el proyecto no contiene document.json.");
    public static string ProjectNoImage => T("the project has no image.", "el proyecto no contiene la imagen.");
    public static string ProjectTooNew(int version) => T($"the project was made with a newer version of SnapTools (format {version}).",
        $"el proyecto es de una versión más nueva de SnapTools (formato {version}).");
    public static string ProjectBadSize => T("the size of the project image is not valid.", "el tamaño de la imagen del proyecto no es válido.");
    public static string ProjectDamaged => T("the project file is damaged.", "el archivo del proyecto está dañado.");
    public static string ImageTooLarge(long width, long height) => T($"the image is too large ({width} × {height} px).", $"la imagen es demasiado grande ({width} × {height} px).");
    public static string WebPTooLarge(int max) => T($"WebP images cannot be larger than {max} px per side; choose another format.",
        $"las imágenes WebP no pueden pasar de {max} px de lado; elige otro formato.");
    public static string WebPFailed => T("the image could not be converted to WebP.", "no se pudo convertir la imagen a WebP.");
    public static string WebPInvalid => T("it is not a valid WebP image.", "no es una imagen WebP válida.");

    // Errores al capturar
    public static string WindowGone => T("The window no longer exists.", "La ventana ya no existe.");
    public static string WindowEmpty => T("The window has no visible content.", "La ventana no tiene contenido visible.");
    public static string WindowCaptureFailed => T("Windows could not provide an image of this window.", "Windows no ha podido dar una imagen de esta ventana.");
    public static string EditorProcessFailed => T("The editor could not be started.", "No se pudo iniciar el editor.");
}
