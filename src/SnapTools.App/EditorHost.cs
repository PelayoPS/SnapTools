using System.Diagnostics;
using System.IO.Compression;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.Document;
using SnapTools.Core.Imaging;
using SnapTools.Core.Localization;
using SnapTools.Core.Settings;
using SnapTools.Editor;
using SnapTools.Interop;
using SnapTools.Services.Clipboard;
using SnapTools.Services.Export;
using SnapTools.Services.Ipc;
using SnapTools.Services.Ocr;
using SnapTools.Services.Settings;
using SnapTools.Services.Storage;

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

    public async Task<string?> SaveAsAsync(nint owner, EditorDocument document, Func<PixelBuffer> render)
    {
        var info = document.Info;
        var image = render();
        ShellDialogs.FileFilter[] filters =
        [
            new(Strings.FormatPng, "*.png", ".png"),
            new(Strings.FormatJpeg, "*.jpg;*.jpeg", ".jpg"),
            new(Strings.FormatWebP, "*.webp", ".webp"),
            new(Strings.FormatBmp, "*.bmp", ".bmp"),
            new(Strings.FormatProject, "*" + ProjectFile.Extension, ProjectFile.Extension), // SAV-09
        ];
        var folder = Directory.Exists(Settings.LastSaveAsFolder) ? Settings.LastSaveAsFolder! : QuickSave.Folder(Settings);
        Directory.CreateDirectory(folder);
        var format = Settings.SaveFormat;
        var suggested = Path.GetFileName(FileNamer.UniquePath(folder,
            FileNamer.Build(Settings.FileNameTemplate, info, image.Width, image.Height), ImageEncoder.Extension(format)));

        // ExportFormat tiene el mismo orden que los filtros.
        var result = ShellDialogs.SaveFile(owner, Strings.SaveAs, folder, suggested, filters, (int)format);
        if (result is not { } chosen) return null;

        if (ProjectFile.IsProject(chosen.Path))
        {
            var (baseImage, state) = (document.BaseImage, document.State);
            await Task.Run(() => ProjectFile.Save(chosen.Path, baseImage, info, state));
        }
        else
        {
            var chosenFormat = ImageEncoder.FormatFromPath(chosen.Path) ?? (ExportFormat)Math.Min(chosen.FilterIndex, (int)ExportFormat.Bmp);
            await ImageEncoder.SaveAsync(image, chosen.Path, chosenFormat, ImageEncoder.QualityFor(chosenFormat, Settings));
        }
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

    public void OpenFileDialog(nint owner)
    {
        var patterns = string.Join(';', ImageDecoder.Extensions.Append(ProjectFile.Extension).Select(e => "*" + e));
        ShellDialogs.FileFilter[] filters =
        [
            new(Strings.ImagesAndProjects, patterns, ".png"),
            new(Strings.FormatProject, "*" + ProjectFile.Extension, ProjectFile.Extension),
        ];
        var folder = Directory.Exists(Settings.LastSaveAsFolder) ? Settings.LastSaveAsFolder : QuickSave.Folder(Settings);
        if (ShellDialogs.OpenFile(owner, Strings.OpenImageTitle, folder, filters) is not { } path) return;
        StartUiProcess("--open", path);
    }

    /// <summary>Abre otro proceso de UI (cada editor es un proceso: si uno falla, los demás siguen).</summary>
    public static void StartUiProcess(params string[] args)
    {
        var psi = new ProcessStartInfo(AppPaths.ExecutablePath) { UseShellExecute = false };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var _ = Process.Start(psi);
    }

    public void Pin(PixelBuffer image)
    {
        Directory.CreateDirectory(AppPaths.TempDirectory);
        var path = Path.Combine(AppPaths.TempDirectory, $"pin-{Guid.NewGuid():N}.raw");
        RawImageFile.Write(path, image);
        // El residente mantiene las imágenes fijadas: sobreviven al cierre del editor.
        if (!SingleInstance.SendToPrimary(["--pin", path])) StartUiProcess("--pin", path);
    }

    public async Task<string> ExtractTextAsync(PixelBuffer image)
    {
        var text = await OcrService.RecognizeAsync(image);
        if (text is null) return Strings.OcrNoLanguage;
        if (text.Length == 0) return Strings.OcrNothing;
        _clipboard.SetText(text);
        return Strings.OcrCopied(text.Length);
    }

    // ---------------------------------------------------------------- Recuperación (NFR-08)

    private readonly Lock _recoveryLock = new();
    private (PixelBuffer Image, CaptureInfo Info, DocumentState State)? _recoveryQueued;
    private bool _recoveryWriting, _recoveryClosed;

    private static string RecoveryPath => RecoveryStore.PathFor(Environment.ProcessId);

    /// <summary>
    /// Guarda una instantánea en segundo plano. Si ya se está escribiendo, se queda solo la más
    /// reciente: nunca hay dos escrituras a la vez ni se acumula trabajo.
    /// </summary>
    public void SaveRecovery(EditorDocument document)
    {
        lock (_recoveryLock)
        {
            if (_recoveryClosed) return;
            _recoveryQueued = (document.BaseImage, document.Info, document.State);
            if (_recoveryWriting) return;
            _recoveryWriting = true;
        }
        _ = Task.Run(() =>
        {
            while (true)
            {
                (PixelBuffer Image, CaptureInfo Info, DocumentState State) snap;
                lock (_recoveryLock)
                {
                    if (_recoveryClosed || _recoveryQueued is not { } next)
                    {
                        _recoveryWriting = false;
                        return;
                    }
                    snap = next;
                    _recoveryQueued = null;
                }
                try
                {
                    var timer = PerfTimer.Start();
                    Directory.CreateDirectory(RecoveryStore.Folder);
                    ProjectFile.Save(RecoveryPath, snap.Image, snap.Info, snap.State, CompressionLevel.Fastest);
                    Log.Debug($"Recuperación guardada en {timer.ElapsedMs:F0} ms");
                }
                catch (Exception ex)
                {
                    Log.Warn($"No se pudo guardar la copia de recuperación: {ex.Message}");
                }
            }
        });
    }

    public void ClearRecovery()
    {
        lock (_recoveryLock)
        {
            _recoveryClosed = true;
            _recoveryQueued = null;
        }
        // Espera (poco) a que termine una escritura en curso antes de borrar.
        var deadline = Environment.TickCount64 + 3000;
        while (Environment.TickCount64 < deadline)
        {
            lock (_recoveryLock)
            {
                if (!_recoveryWriting) break;
            }
            Thread.Sleep(20);
        }
        try { File.Delete(RecoveryPath); }
        catch (IOException ex) { Log.Warn($"No se pudo borrar la copia de recuperación: {ex.Message}"); }
    }

    public void Dispose()
    {
        _clipboard.Dispose(); // WM_RENDERALLFORMATS: el PNG queda en el portapapeles tras salir
        _settingsService.Dispose();
    }
}
