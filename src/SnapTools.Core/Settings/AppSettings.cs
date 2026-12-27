using System.Text.Json.Serialization;
using SnapTools.Core.Imaging;
using SnapTools.Core.Input;

namespace SnapTools.Core.Settings;

public enum HotkeyAction
{
    CaptureRegion,
    CaptureWindow,
    CaptureScreen,
    CaptureAllScreens,
    CaptureWithTimer,
    RepeatLastRegion,
    Ocr,
    OpenHistory,
}

/// <summary>Qué hacer al confirmar una captura.</summary>
public enum AfterCaptureAction
{
    OpenEditor,
    CopyToClipboard,
    SaveToFile,
    CopyAndSave,
}

/// <summary>Formato de exportación.</summary>
public enum ExportFormat { Png, Jpeg, WebP, Bmp }

/// <summary>
/// Ajustes persistidos en settings.json. Las propiedades nuevas deben tener un valor por
/// defecto razonable: un archivo antiguo sin ellas se carga igual (migración implícita).
/// </summary>
public sealed class AppSettings
{
    public const int MinQuality = 1, MaxQuality = 100;
    public const int MaxHistoryItems = 10_000, MinHistoryMegabytes = 10, MaxHistoryMegabytes = 100_000;

    public const int CurrentSchemaVersion = 1;
    private const string DefaultFileNameTemplate = "SnapTools_{fecha}_{hora}";

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    /// <summary>"system", "es" o "en".</summary>
    public string Language { get; set; } = "system";

    /// <summary>"system", "light" o "dark".</summary>
    public string Theme { get; set; } = "system";

    public EditorSettings Editor { get; set; } = new();

    public Dictionary<HotkeyAction, List<string>> Hotkeys { get; set; } = DefaultHotkeys();

    public AfterCaptureAction AfterCapture { get; set; } = AfterCaptureAction.OpenEditor;

    /// <summary>Carpeta de guardado; null = la predeterminada. En modo portable puede ser relativa al programa.</summary>
    public string? SaveFolder { get; set; }

    public string FileNameTemplate { get; set; } = DefaultFileNameTemplate;

    /// <summary>Formato del guardado rápido y el predeterminado en "Guardar como…".</summary>
    public ExportFormat SaveFormat { get; set; } = ExportFormat.Png;

    /// <summary>Calidad JPG/WebP, 1-100. En WebP, 100 = sin pérdida.</summary>
    public int JpegQuality { get; set; } = 90;

    public int WebPQuality { get; set; } = 90;

    /// <summary>Última carpeta usada en "Guardar como…".</summary>
    public string? LastSaveAsFolder { get; set; }

    /// <summary>Guardar también una copia en la carpeta al capturar, sea cual sea la acción.</summary>
    public bool AutoSave { get; set; }

    public int TimerSeconds { get; set; } = 3;

    /// <summary>Lo elegido en la ventana principal: qué capturar y cuántos segundos esperar antes.</summary>
    public CaptureKind MainCaptureKind { get; set; } = CaptureKind.Region;

    public int MainDelaySeconds { get; set; }

    public bool ShowMagnifier { get; set; } = true;

    /// <summary>Confirmar la región al soltar el ratón, sin pulsar Enter.</summary>
    public bool ConfirmOnMouseUp { get; set; }

    public bool ShowNotifications { get; set; } = true;

    /// <summary>No volver a avisar de que Windows reserva Impr Pant para Recortes.</summary>
    public bool SuppressPrintScreenHint { get; set; }

    /// <summary>Ya se ha mostrado la ventana de bienvenida (primer arranque).</summary>
    public bool WelcomeShown { get; set; }

    /// <summary>Al cerrar la ventana principal, seguir en la bandeja para que funcionen los atajos.</summary>
    public bool KeepInTray { get; set; } = true;

    /// <summary>Ya se ha avisado de que SnapTools sigue en la bandeja.</summary>
    public bool TrayNoticeShown { get; set; }

    /// <summary>Buscar una vez al día si hay una versión nueva en GitHub.</summary>
    public bool CheckForUpdates { get; set; } = true;

    /// <summary>Última consulta que tuvo respuesta (UTC) y la versión nueva que encontró, si la había.</summary>
    public DateTime? LastUpdateCheck { get; set; }

    public string? AvailableUpdate { get; set; }

    /// <summary>Última consulta automática que falló (UTC).</summary>
    public DateTime? LastUpdateFailure { get; set; }

    /// <summary>Barra de modos arriba, mientras se elige qué capturar.</summary>
    public bool ShowModeBar { get; set; } = true;

    /// <summary>Barra de acciones rápidas al terminar de seleccionar.</summary>
    public bool ShowQuickBar { get; set; } = true;

    /// <summary>Incluir el puntero del ratón en la captura.</summary>
    public bool IncludeCursor { get; set; }

    /// <summary>Imán a los bordes de ventanas y controles al seleccionar.</summary>
    public bool SnapToEdges { get; set; } = true;

    /// <summary>Sombra alrededor de las capturas de ventana.</summary>
    public bool WindowShadow { get; set; }

    /// <summary>Última región capturada, en coordenadas virtuales, para repetirla.</summary>
    public int[]? LastRegion { get; set; }

    /// <summary>Espera más larga que se admite antes de capturar.</summary>
    public const int MaxDelaySeconds = 60;

    /// <summary>Historial de capturas.</summary>
    public bool HistoryEnabled { get; set; } = true;

    public int HistoryMaxItems { get; set; } = 200;

    public int HistoryMaxMegabytes { get; set; } = 500;

    /// <summary>Los atajos de una acción, sin los que no se entienden.</summary>
    public IEnumerable<Hotkey> HotkeysFor(HotkeyAction action)
    {
        foreach (var text in Hotkeys.GetValueOrDefault(action) ?? [])
        {
            if (Hotkey.TryParse(text, out var hotkey)) yield return hotkey;
        }
    }

    public static Dictionary<HotkeyAction, List<string>> DefaultHotkeys() => new()
    {
        [HotkeyAction.CaptureRegion] = ["PrintScreen", "Ctrl+Shift+S"],
        [HotkeyAction.CaptureWindow] = ["Alt+PrintScreen"],
        [HotkeyAction.CaptureScreen] = ["Ctrl+PrintScreen"],
        [HotkeyAction.CaptureAllScreens] = [],
        [HotkeyAction.CaptureWithTimer] = ["Ctrl+Shift+T"],
        [HotkeyAction.RepeatLastRegion] = ["Shift+PrintScreen"],
        [HotkeyAction.Ocr] = ["Ctrl+Shift+O"],
        [HotkeyAction.OpenHistory] = ["Ctrl+Shift+H"],
    };

    /// <summary>Completa valores ausentes o fuera de rango tras cargar un archivo.</summary>
    public AppSettings Normalize()
    {
        Hotkeys ??= [];
        foreach (var (action, keys) in DefaultHotkeys())
        {
            if (!Hotkeys.TryGetValue(action, out var list) || list is null) Hotkeys[action] = keys;
        }
        TimerSeconds = Math.Clamp(TimerSeconds, 1, MaxDelaySeconds);
        MainDelaySeconds = Math.Clamp(MainDelaySeconds, 0, MaxDelaySeconds);
        if (MainCaptureKind is not (CaptureKind.Region or CaptureKind.Window or CaptureKind.Screen or CaptureKind.AllScreens)) MainCaptureKind = CaptureKind.Region;
        HistoryMaxItems = Math.Clamp(HistoryMaxItems, 1, MaxHistoryItems);
        HistoryMaxMegabytes = Math.Clamp(HistoryMaxMegabytes, MinHistoryMegabytes, MaxHistoryMegabytes);
        if (LastRegion is not { Length: 4 } || LastRegion[2] <= 0 || LastRegion[3] <= 0) LastRegion = null;
        JpegQuality = Math.Clamp(JpegQuality, MinQuality, MaxQuality);
        WebPQuality = Math.Clamp(WebPQuality, MinQuality, MaxQuality);
        FileNameTemplate = string.IsNullOrWhiteSpace(FileNameTemplate) ? DefaultFileNameTemplate : FileNameTemplate;
        Language = Language is "es" or "en" ? Language : "system";
        Theme = Theme is "light" or "dark" ? Theme : "system";
        Editor = (Editor ?? new EditorSettings()).Normalize();
        SchemaVersion = CurrentSchemaVersion;
        return this;
    }
}

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    ReadCommentHandling = System.Text.Json.JsonCommentHandling.Skip,
    AllowTrailingCommas = true)]
[JsonSerializable(typeof(AppSettings))]
public sealed partial class SettingsJsonContext : JsonSerializerContext;
