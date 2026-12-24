using System.Globalization;
using System.IO.Compression;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.Document;
using SnapTools.Core.Imaging;
using SnapTools.Core.Localization;
using SnapTools.Core.Settings;
using SnapTools.Editor;
using SnapTools.Effects;
using SnapTools.Interop;
using SnapTools.Services.Clipboard;
using SnapTools.Services.Export;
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

    /// <param name="settingsService">Ya cargado.</param>
    public EditorHost(SettingsService settingsService)
    {
        _settingsService = settingsService;
        Settings = settingsService.Current;
    }

    public AppSettings Settings { get; }

    /// <summary>
    /// Guarda solo lo que pertenece al editor; lo demás queda como lo tenga el archivo, que el
    /// residente o la ventana de configuración pueden haber cambiado mientras tanto.
    /// </summary>
    public void SaveSettings()
    {
        var editor = Settings.Editor;
        var theme = Settings.Theme;
        var lastFolder = Settings.LastSaveAsFolder;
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
            // El proyecto lleva la imagen original para poder quitar la censura después (§12.1, R-08).
            var project = document;
            if (document.State.HasRedactions)
            {
                int choice = TaskDialog.Choose(owner, "SnapTools", Strings.ProjectKeepsOriginal, Strings.ProjectKeepsOriginalText,
                    Strings.ProjectSaveEditable, Strings.ProjectSaveRedacted);
                if (choice < 0) return null;
                if (choice == 1) project = RedactionFlattener.Flatten(document);
            }
            var (baseImage, state, projectInfo) = (project.BaseImage, project.State, project.Info);
            await Task.Run(() => ProjectFile.Save(chosen.Path, baseImage, projectInfo, state));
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
        TempFiles.Cleanup();
        Directory.CreateDirectory(TempFiles.DragDirectory);
        var name = FileNamer.Build(Settings.FileNameTemplate, info, image.Width, image.Height);
        var path = FileNamer.UniquePath(TempFiles.DragDirectory, name, ".png");
        await ImageEncoder.SaveAsync(image, path, ExportFormat.Png);
        return path;
    }

    public void ShowInFolder(string path) => ShellDialogs.ShowInFolder(path);

    public void OpenWith(nint owner, string path) => ShellDialogs.OpenWith(owner, path);

    public void OpenFileDialog(nint owner)
    {
        var folder = Directory.Exists(Settings.LastSaveAsFolder) ? Settings.LastSaveAsFolder : QuickSave.Folder(Settings);
        if (ImageFileDialog.Pick(owner, folder) is { } path) UiProcess.Start(UiProcess.Open, path);
    }

    public void Pin(PixelBuffer image)
    {
        Directory.CreateDirectory(AppPaths.TempDirectory);
        var path = TempFiles.NewPinPath();
        RawImageFile.Write(path, image);
        // El residente mantiene las imágenes fijadas: sobreviven al cierre del editor.
        UiProcess.SendToResident(UiProcess.Pin, path);
    }

    public void NewCapture(nint owner)
    {
        WindowActivation.MinimizeNow(owner); // si no, el editor taparía lo que se quiere capturar
        UiProcess.SendToResident(UiProcess.NewCapture, owner.ToString(CultureInfo.InvariantCulture));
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
        if (!File.Exists(RecoveryPath)) return; // no se llegó a cambiar nada
        try { File.Delete(RecoveryPath); }
        catch (IOException ex) { Log.Warn($"No se pudo borrar la copia de recuperación: {ex.Message}"); }
    }

    public void Dispose()
    {
        _clipboard.Dispose(); // WM_RENDERALLFORMATS: el PNG queda en el portapapeles tras salir
        _settingsService.Dispose();
    }
}
