using System.Text.Json.Serialization;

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

/// <summary>Qué hacer al confirmar una captura (QOL-04).</summary>
public enum AfterCaptureAction
{
    OpenEditor,
    CopyToClipboard,
    SaveToFile,
    CopyAndSave,
}

/// <summary>Formato de exportación (SAV-04).</summary>
public enum ExportFormat { Png, Jpeg, WebP, Bmp }

/// <summary>
/// Ajustes persistidos en settings.json. Las propiedades nuevas deben tener un valor por
/// defecto razonable: un archivo antiguo sin ellas se carga igual (migración implícita).
/// </summary>
public sealed class AppSettings
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    /// <summary>"system", "es" o "en".</summary>
    public string Language { get; set; } = "system";

    /// <summary>"system", "light" o "dark" (QOL-13).</summary>
    public string Theme { get; set; } = "system";

    public EditorSettings Editor { get; set; } = new();

    public Dictionary<HotkeyAction, List<string>> Hotkeys { get; set; } = DefaultHotkeys();

    public AfterCaptureAction AfterCapture { get; set; } = AfterCaptureAction.OpenEditor;

    /// <summary>Carpeta de guardado; null = Imágenes\SnapTools.</summary>
    public string? SaveFolder { get; set; }

    public string FileNameTemplate { get; set; } = "SnapTools_{fecha}_{hora}";

    /// <summary>Formato del guardado rápido y el predeterminado en "Guardar como…".</summary>
    public ExportFormat SaveFormat { get; set; } = ExportFormat.Png;

    /// <summary>Calidad JPG/WebP, 1-100. En WebP, 100 = sin pérdida.</summary>
    public int JpegQuality { get; set; } = 90;

    public int WebPQuality { get; set; } = 90;

    /// <summary>Última carpeta usada en "Guardar como…" (SAV-02).</summary>
    public string? LastSaveAsFolder { get; set; }

    /// <summary>Guardar también una copia en la carpeta al capturar, sea cual sea la acción (SAV-06).</summary>
    public bool AutoSave { get; set; }

    public int TimerSeconds { get; set; } = 3;

    public bool ShowMagnifier { get; set; } = true;

    /// <summary>Confirmar la región al soltar el ratón, sin pulsar Enter.</summary>
    public bool ConfirmOnMouseUp { get; set; }

    public bool ShowNotifications { get; set; } = true;

    /// <summary>No volver a avisar de que Windows reserva Impr Pant para Recortes.</summary>
    public bool SuppressPrintScreenHint { get; set; }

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
        TimerSeconds = Math.Clamp(TimerSeconds, 1, 60);
        JpegQuality = Math.Clamp(JpegQuality, 1, 100);
        WebPQuality = Math.Clamp(WebPQuality, 1, 100);
        FileNameTemplate = string.IsNullOrWhiteSpace(FileNameTemplate) ? "SnapTools_{fecha}_{hora}" : FileNameTemplate;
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
