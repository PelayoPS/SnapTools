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
        settingsService.WatchForExternalChanges(); // la carpeta o el formato pueden cambiar con el editor abierto
    }

    public AppSettings Settings => _settingsService.Current;

    public void SaveSettings(Action<AppSettings> change) => _settingsService.TryUpdate(change, "Editor");

    public UnsavedChoice AskUnsaved(nint owner) =>
        TaskDialog.Choose(owner, "SnapTools", Strings.UnsavedChanges, Strings.UnsavedChangesText,
            Strings.UnsavedSave, Strings.UnsavedSaveAs, Strings.UnsavedDiscard) switch
        {
            0 => UnsavedChoice.Save,
            1 => UnsavedChoice.SaveAs,
            2 => UnsavedChoice.Discard,
            _ => UnsavedChoice.Cancel,
        };

    public void CloseRefused(nint window) => CloseRefusal.Set(window);

    public bool CopyImage(PixelBuffer image) => _clipboard.SetImage(image);

    public Task<string> QuickSaveAsync(PixelBuffer image, CaptureInfo info) => QuickSave.SaveAsync(image, info, Settings);

    /// <summary>Carpeta en la que se abren los diálogos: la última elegida, si sigue existiendo.</summary>
    private string DialogFolder => Directory.Exists(Settings.LastSaveAsFolder) ? Settings.LastSaveAsFolder! : QuickSave.Folder(Settings);

    public async Task<string?> SaveAsAsync(nint owner, EditorDocument document, Func<PixelBuffer> render)
    {
        var info = document.Info;
        ShellDialogs.FileFilter[] filters =
        [
            new(Strings.FormatPng, "*.png", ".png"),
            new(Strings.FormatJpeg, "*.jpg;*.jpeg", ".jpg"),
            new(Strings.FormatWebP, "*.webp", ".webp"),
            new(Strings.FormatBmp, "*.bmp", ".bmp"),
            new(Strings.FormatProject, "*" + ProjectFile.Extension, ProjectFile.Extension),
        ];
        var folder = DialogFolder;
        Directory.CreateDirectory(folder);
        var format = Settings.SaveFormat;
        var size = document.PresentedBounds;
        var suggested = Path.GetFileName(FileNamer.UniquePath(folder,
            FileNamer.Build(Settings.FileNameTemplate, info, size.Width, size.Height), ImageEncoder.Extension(format)));

        // ExportFormat tiene el mismo orden que los filtros.
        var result = ShellDialogs.SaveFile(owner, Strings.SaveAs, folder, suggested, filters, (int)format);
        if (result is not { } chosen) return null;

        if (ProjectFile.IsProject(chosen.Path))
        {
            // El proyecto lleva la imagen original para poder quitar la censura o el recorte después.
            var project = document;
            bool redacted = document.State.HasRedactions, cropped = document.State.Crop is not null;
            if (redacted || cropped)
            {
                int choice = TaskDialog.Choose(owner, "SnapTools", Strings.ProjectKeepsOriginal, Strings.ProjectKeepsOriginalText(redacted, cropped),
                    Strings.ProjectSaveEditable(redacted), redacted ? Strings.ProjectSaveRedacted : Strings.ProjectSaveCropped);
                if (choice < 0) return null;
                if (choice == 1) project = RedactionFlattener.Flatten(document);
            }
            // Sin el título de la ventana: suele llevar nombres de documentos o de personas, y un proyecto se puede compartir.
            var (baseImage, state, projectInfo) = (project.BaseImage, project.State, project.Info with { WindowTitle = null });
            await Task.Run(() => ProjectFile.Save(chosen.Path, baseImage, projectInfo, state));
        }
        else
        {
            var chosenFormat = ImageEncoder.FormatFromPath(chosen.Path) ?? (ExportFormat)Math.Min(chosen.FilterIndex, (int)ExportFormat.Bmp);
            await ImageEncoder.SaveAsync(render(), chosen.Path, chosenFormat, ImageEncoder.QualityFor(chosenFormat, Settings));
        }
        SaveSettings(s => s.LastSaveAsFolder = Path.GetDirectoryName(chosen.Path));
        return chosen.Path;
    }

    public async Task<string> CreateDragFileAsync(PixelBuffer image, CaptureInfo info)
    {
        TempFiles.Cleanup();
        var name = FileNamer.Build(Settings.FileNameTemplate, info, image.Width, image.Height);
        return await ImageEncoder.SaveNewAsync(image, TempFiles.DragDirectory, name, ExportFormat.Png);
    }

    public void ShowInFolder(string path) => ShellDialogs.ShowInFolder(path);

    public void OpenWith(nint owner, string path) => ShellDialogs.OpenWith(owner, path);

    public void OpenFileDialog(nint owner)
    {
        if (ImageFileDialog.Pick(owner, DialogFolder) is { } path) UiProcess.Start(UiProcess.Open, path);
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
        return _clipboard.SetText(text) ? Strings.OcrCopied(text.Length) : Strings.CopyFailed;
    }

    // ---------------------------------------------------------------- Recuperación

    private readonly Lock _recoveryLock = new();
    private (PixelBuffer Image, CaptureInfo Info, DocumentState State)? _recoveryQueued;
    private bool _recoveryWriting, _recoveryClosed;
    private PixelBuffer? _recoveryImage; // la que lleva el archivo: mientras no cambie, solo se guardan las anotaciones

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
                    WriteRecovery(snap.Image, snap.Info, snap.State);
                    Log.Debug($"Recuperación guardada en {timer.ElapsedMs:F0} ms");
                }
                catch (Exception ex)
                {
                    Log.Warn($"No se pudo guardar la copia de recuperación: {ex.Message}");
                }
            }
        });
    }

    private void WriteRecovery(PixelBuffer image, CaptureInfo info, DocumentState state)
    {
        if (ReferenceEquals(image, _recoveryImage))
        {
            try
            {
                ProjectFile.UpdateDocument(RecoveryPath, image, info, state);
                return;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                Log.Debug($"Recuperación: se guarda entera ({ex.Message})");
            }
        }
        _recoveryImage = null;
        ProjectFile.Save(RecoveryPath, image, info, state, CompressionLevel.Fastest);
        _recoveryImage = image;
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
        TempFiles.TryDelete(RecoveryPath); // no existe si no se llegó a cambiar nada
    }

    public void Dispose()
    {
        _clipboard.Dispose(); // WM_RENDERALLFORMATS: el PNG queda en el portapapeles tras salir
        _settingsService.Dispose();
    }
}
