using SnapTools.Core.Imaging;
using SnapTools.Core.Localization;
using SnapTools.Core.Settings;
using SnapTools.Editor;
using SnapTools.Interop;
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
        var lastFolder = Settings.LastSaveAsFolder;
        _settingsService.Load();
        _settingsService.Update(s =>
        {
            s.Editor = editor;
            s.Theme = theme;
            s.LastSaveAsFolder = lastFolder;
        });
    }

    public bool CopyImage(PixelBuffer image) => _clipboard.SetImage(image);

    public Task<string> QuickSaveAsync(PixelBuffer image, CaptureInfo info) => QuickSave.SaveAsync(image, info, Settings);

    public async Task<string?> SaveAsAsync(nint owner, PixelBuffer image, CaptureInfo info)
    {
        ShellDialogs.FileFilter[] filters =
        [
            new(Strings.FormatPng, "*.png", ".png"),
            new(Strings.FormatJpeg, "*.jpg;*.jpeg", ".jpg"),
            new(Strings.FormatWebP, "*.webp", ".webp"),
            new(Strings.FormatBmp, "*.bmp", ".bmp"),
        ];
        var folder = Directory.Exists(Settings.LastSaveAsFolder) ? Settings.LastSaveAsFolder! : QuickSave.Folder(Settings);
        Directory.CreateDirectory(folder);
        var format = Settings.SaveFormat;
        var suggested = Path.GetFileName(FileNamer.UniquePath(folder,
            FileNamer.Build(Settings.FileNameTemplate, info, image.Width, image.Height), ImageEncoder.Extension(format)));

        // ExportFormat tiene el mismo orden que los filtros.
        var result = ShellDialogs.SaveFile(owner, Strings.SaveAs, folder, suggested, filters, (int)format);
        if (result is not { } chosen) return null;

        var chosenFormat = ImageEncoder.FormatFromPath(chosen.Path) ?? (ExportFormat)chosen.FilterIndex;
        await ImageEncoder.SaveAsync(image, chosen.Path, chosenFormat, ImageEncoder.QualityFor(chosenFormat, Settings));
        Settings.LastSaveAsFolder = Path.GetDirectoryName(chosen.Path);
        SaveSettings();
        return chosen.Path;
    }

    public async Task<string> CreateDragFileAsync(PixelBuffer image, CaptureInfo info)
    {
        var folder = Path.Combine(Path.GetTempPath(), "SnapTools", "drag");
        Directory.CreateDirectory(folder);
        // Limpieza de arrastres anteriores (más de un día): el destino ya tiene su copia.
        foreach (var old in Directory.EnumerateFiles(folder))
        {
            try
            {
                if (File.GetLastWriteTimeUtc(old) < DateTime.UtcNow.AddDays(-1)) File.Delete(old);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        var name = FileNamer.Build(Settings.FileNameTemplate, info, image.Width, image.Height);
        var path = FileNamer.UniquePath(folder, name, ".png");
        await ImageEncoder.SaveAsync(image, path, ExportFormat.Png);
        return path;
    }

    public void ShowInFolder(string path) => ShellDialogs.ShowInFolder(path);

    public void OpenWith(nint owner, string path) => ShellDialogs.OpenWith(owner, path);

    public void Dispose()
    {
        _clipboard.Dispose(); // WM_RENDERALLFORMATS: el PNG queda en el portapapeles tras salir
        _settingsService.Dispose();
    }
}
