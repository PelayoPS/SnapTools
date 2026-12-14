using SnapTools.Core.Imaging;
using SnapTools.Core.Settings;
using SnapTools.Editor;
using SnapTools.Services.Clipboard;
using SnapTools.Services.Export;
using SnapTools.Services.Settings;

namespace SnapTools.App;

/// <summary>
/// Servicios del proceso de UI para el editor. El portapapeles es el mismo servicio Win32 que usa
/// el residente: DIBV5 inmediato y PNG diferido; al cerrar el editor, el PNG se deja generado.
/// </summary>
internal sealed class EditorHost : IEditorHost, IDisposable
{
    private readonly SettingsService _settingsService;
    private readonly ClipboardService _clipboard = new();

    public EditorHost(SettingsService settingsService)
    {
        _settingsService = settingsService;
        Settings = settingsService.Load();
    }

    public AppSettings Settings { get; }

    /// <summary>
    /// Relee el archivo antes de escribir y solo cambia lo que pertenece al editor, para no pisar
    /// cambios que el residente haya guardado mientras el editor estaba abierto.
    /// </summary>
    public void SaveSettings()
    {
        var editor = Settings.Editor;
        var theme = Settings.Theme;
        _settingsService.Load();
        _settingsService.Update(s =>
        {
            s.Editor = editor;
            s.Theme = theme;
        });
    }

    public bool CopyImage(PixelBuffer image) => _clipboard.SetImage(image);

    public Task<string> QuickSaveAsync(PixelBuffer image, CaptureInfo info) => QuickSave.SaveAsync(image, info, Settings);

    public void Dispose()
    {
        _clipboard.Dispose(); // WM_RENDERALLFORMATS: el PNG queda en el portapapeles tras salir
        _settingsService.Dispose();
    }
}
