using SnapTools.Capture;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.Geometry;
using SnapTools.Core.Imaging;
using SnapTools.Core.Localization;
using SnapTools.Core.Settings;
using SnapTools.Interop;
using SnapTools.Overlay;
using SnapTools.Services.Clipboard;
using SnapTools.Services.Export;
using SnapTools.Services.Settings;
using SnapTools.Services.Storage;
using SnapTools.Services.Tray;

namespace SnapTools.App.Resident;

internal enum CaptureCommand { Region, Window, Screen, AllScreens, Timer }

/// <summary>
/// Orquesta una captura: pantalla congelada → overlay (o captura directa) → acción post-captura
/// (QOL-04): abrir editor, copiar, guardar o copiar y guardar.
/// </summary>
internal sealed class CaptureController(
    SettingsService settings,
    ClipboardService clipboard,
    TrayIcon tray,
    EditorLauncher editor) : IDisposable
{
    private SelectionOverlay? _overlay;
    private ScreenSnapshot? _snapshot;
    private CountdownWindow? _countdown;

    public bool IsBusy => _overlay is not null || _countdown is not null;

    public void Start(CaptureCommand command, PerfTimer trigger)
    {
        if (IsBusy) return;
        try
        {
            switch (command)
            {
                case CaptureCommand.Region:
                    StartOverlay(OverlayMode.Region, trigger);
                    break;
                case CaptureCommand.Window:
                    StartOverlay(OverlayMode.Window, trigger);
                    break;
                case CaptureCommand.Screen:
                case CaptureCommand.AllScreens:
                    CaptureDirect(command == CaptureCommand.AllScreens);
                    break;
                case CaptureCommand.Timer:
                    _countdown = new CountdownWindow(settings.Current.TimerSeconds, () =>
                    {
                        _countdown = null;
                        StartOverlay(OverlayMode.Region, PerfTimer.Start());
                    });
                    break;
            }
        }
        catch (Exception ex)
        {
            Log.Error($"Fallo al capturar ({command})", ex);
            _overlay = null;
            _snapshot?.Dispose();
            _snapshot = null;
            tray.ShowBalloon(Strings.CaptureFailedTitle, ex.Message, warning: true);
        }
    }

    private void StartOverlay(OverlayMode mode, PerfTimer trigger)
    {
        var s = settings.Current;
        _snapshot = ScreenCapturer.CaptureAll();
        _overlay = new SelectionOverlay();
        _overlay.Completed += OnOverlayCompleted;
        _overlay.ColorPicked += bgra =>
        {
            var hex = $"#{(bgra >> 16) & 0xFF:X2}{(bgra >> 8) & 0xFF:X2}{bgra & 0xFF:X2}";
            clipboard.SetText(hex);
            Log.Debug($"Color copiado: {hex}");
        };
        _overlay.Show(_snapshot, new OverlayOptions(mode, s.ShowMagnifier, s.ConfirmOnMouseUp), trigger);

        // Con el overlay ya visible, arrancamos el editor en paralelo (ADR-011).
        if (s.AfterCapture == AfterCaptureAction.OpenEditor)
        {
            try { editor.Prepare(); }
            catch (Exception ex) { Log.Warn($"No se pudo preparar el editor: {ex.Message}"); }
        }
    }

    private async void OnOverlayCompleted(OverlayResult result)
    {
        var snapshot = _snapshot!;
        _snapshot = null;
        _overlay = null;
        try
        {
            if (result.Action == OverlayAction.Cancel)
            {
                editor.CancelPending();
                return;
            }

            var image = snapshot.Extract(result.Region);
            var center = new PixelPoint(result.Region.X + result.Region.Width / 2, result.Region.Y + result.Region.Height / 2);
            var window = result.Window ?? snapshot.WindowAt(center);
            var info = new CaptureInfo(snapshot.Timestamp, result.Window is not null ? CaptureKind.Window : CaptureKind.Region,
                window is null ? null : WindowEnumerator.GetProcessName(window.ProcessId), window?.Title, image.SourceDpi);
            snapshot.Dispose();
            snapshot = null!;

            var action = result.Action == OverlayAction.Copy ? AfterCaptureAction.CopyToClipboard : settings.Current.AfterCapture;
            if (action != AfterCaptureAction.OpenEditor) editor.CancelPending();
            await DeliverAsync(image, info, action);
        }
        catch (Exception ex)
        {
            Log.Error("Fallo al procesar la captura", ex);
            tray.ShowBalloon(Strings.CaptureFailedTitle, ex.Message, warning: true);
        }
        finally
        {
            snapshot?.Dispose();
        }
    }

    private void CaptureDirect(bool allMonitors)
    {
        using var snapshot = ScreenCapturer.CaptureAll();
        var cursor = Monitors.CursorPosition();
        var region = allMonitors ? snapshot.VirtualBounds : snapshot.MonitorAt(cursor).Monitor.Bounds;
        var image = snapshot.Extract(region);
        var info = new CaptureInfo(snapshot.Timestamp, allMonitors ? CaptureKind.AllScreens : CaptureKind.Screen, SourceDpi: image.SourceDpi);
        _ = DeliverAsync(image, info, settings.Current.AfterCapture);
    }

    private async Task DeliverAsync(PixelBuffer image, CaptureInfo info, AfterCaptureAction action)
    {
        switch (action)
        {
            case AfterCaptureAction.OpenEditor:
                try
                {
                    await editor.OpenAsync(image, info);
                }
                catch (Exception ex)
                {
                    Log.Error("No se pudo abrir el editor; se copia la captura", ex);
                    clipboard.SetImage(image);
                    tray.ShowBalloon(Strings.CaptureFailedTitle, Strings.EditorFailedText, warning: true);
                }
                break;
            case AfterCaptureAction.CopyToClipboard:
                Copy(image, notify: true);
                break;
            case AfterCaptureAction.SaveToFile:
                await SaveAsync(image, info, notify: true);
                break;
            case AfterCaptureAction.CopyAndSave:
                Copy(image, notify: false);
                await SaveAsync(image, info, notify: true);
                break;
        }
    }

    private void Copy(PixelBuffer image, bool notify)
    {
        if (!clipboard.SetImage(image)) return;
        Log.Info($"Captura copiada ({image.Width}×{image.Height})");
        if (notify && settings.Current.ShowNotifications)
        {
            tray.ShowBalloon(Strings.CopiedTitle, Strings.CopiedText(image.Width, image.Height));
        }
    }

    private async Task SaveAsync(PixelBuffer image, CaptureInfo info, bool notify)
    {
        var s = settings.Current;
        var folder = string.IsNullOrWhiteSpace(s.SaveFolder) ? AppPaths.DefaultSaveFolder : s.SaveFolder;
        Directory.CreateDirectory(folder);
        var path = FileNamer.UniquePath(folder, FileNamer.Build(s.FileNameTemplate, info, image.Width, image.Height), ".png");
        // PngWriter propio: el residente no carga WinRT para codificar (ADR-011, memoria mínima).
        await Task.Run(() =>
        {
            var temp = path + ".tmp";
            using (var file = File.Create(temp)) PngWriter.Encode(image, file, System.IO.Compression.CompressionLevel.Optimal);
            File.Move(temp, path);
        });
        Log.Info($"Captura guardada ({image.Width}×{image.Height})");
        if (notify && s.ShowNotifications)
        {
            tray.ShowBalloon(Strings.SavedTitle, path, onClick: () =>
                Shell32.ShellExecuteW(0, "open", "explorer.exe", $"/select,\"{path}\"", null, SW.SHOWNORMAL));
        }
    }

    public void Dispose()
    {
        _overlay?.Dispose();
        _snapshot?.Dispose();
        _countdown?.Dispose();
    }
}
