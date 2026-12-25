using SnapTools.Capture;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.Document;
using SnapTools.Core.Geometry;
using SnapTools.Core.Imaging;
using SnapTools.Core.Localization;
using SnapTools.Core.Settings;
using SnapTools.Interop;
using SnapTools.Overlay;
using SnapTools.Services.Clipboard;
using SnapTools.Services.Export;
using SnapTools.Services.History;
using SnapTools.Services.Ocr;
using SnapTools.Services.Settings;
using SnapTools.Services.Tray;

namespace SnapTools.App.Resident;

internal enum CaptureCommand { Region, Window, Screen, AllScreens, Timer, RepeatRegion, Ocr }

/// <summary>
/// Orquesta una captura: pantalla congelada → overlay (o captura directa) → acción: la
/// post-captura configurada o la elegida en la barra rápida: copiar, guardar,
/// editar, extraer texto o fijar. Cada captura entra en el historial.
/// </summary>
internal sealed class CaptureController(
    SettingsService settings,
    ClipboardService clipboard,
    TrayIcon tray,
    EditorLauncher editor) : IDisposable
{
    /// <summary>Lo que se ha pedido al abrir el overlay. Se conserva mientras corre el temporizador.</summary>
    /// <param name="Ocr">La región es para copiar su texto.</param>
    /// <param name="Caller">Ventana que la ha pedido y se ha minimizado: vuelve si no se abre el editor.</param>
    /// <param name="CloseCaller">Es la ventana principal: el editor ocupa su lugar y ella se cierra.</param>
    private sealed record Request(OverlayMode Mode = OverlayMode.Region, bool Ocr = false, nint Caller = 0, bool CloseCaller = false);

    private SelectionOverlay? _overlay;
    private ScreenSnapshot? _snapshot;
    private CountdownWindow? _countdown;
    private Request _request = new();

    public bool IsBusy => _overlay is not null || _countdown is not null;

    public void Start(CaptureCommand command, PerfTimer trigger, nint caller = 0, bool closeCaller = false, int delaySeconds = 0)
    {
        if (IsBusy)
        {
            BringBack(caller);
            return;
        }
        _request = new Request(command == CaptureCommand.Window ? OverlayMode.Window : OverlayMode.Region, command == CaptureCommand.Ocr, caller, closeCaller);
        Try(() =>
        {
            if (delaySeconds > 0) StartCountdown(delaySeconds, () => Begin(command, PerfTimer.Start()));
            else Begin(command, trigger);
        });
    }

    private void Begin(CaptureCommand command, PerfTimer trigger)
    {
        switch (command)
        {
            case CaptureCommand.Region:
            case CaptureCommand.Window:
            case CaptureCommand.Ocr:
                StartOverlay(trigger);
                break;
            case CaptureCommand.Screen:
            case CaptureCommand.AllScreens:
                CaptureDirect(command == CaptureCommand.AllScreens);
                break;
            case CaptureCommand.RepeatRegion:
                RepeatLastRegion();
                break;
            case CaptureCommand.Timer:
                StartCountdown();
                break;
        }
    }

    /// <summary>Si la captura no puede empezar, se avisa y todo queda listo para la siguiente.</summary>
    private void Try(Action start)
    {
        try
        {
            start();
        }
        catch (Exception ex)
        {
            Log.Error("No se pudo empezar la captura", ex);
            _overlay = null;
            _snapshot?.Dispose();
            _snapshot = null;
            editor.CancelPending(); // con el temporizador puede haber uno preparado
            BringBack(_request.Caller);
            tray.ShowBalloon(Strings.CaptureFailedTitle, ex.Message, warning: true);
        }
    }

    private void StartCountdown() => StartCountdown(settings.Current.TimerSeconds, () => StartOverlay(PerfTimer.Start()));

    private void StartCountdown(int seconds, Action then) => _countdown = new CountdownWindow(seconds, () =>
    {
        _countdown = null;
        Try(then);
    });

    /// <summary>La captura ya está hecha: la ventana que la pidió vuelve o, si se abre el editor, le deja el sitio.</summary>
    private static void ReleaseCaller(Request request, bool opensEditor)
    {
        if (!opensEditor) BringBack(request.Caller);
        else if (request.CloseCaller && request.Caller != 0) User32.PostMessageW(request.Caller, WM.CLOSE, 0, 0);
    }

    /// <summary>Vuelve a mostrar la ventana que pidió la captura, si sigue abierta y minimizada.</summary>
    private static void BringBack(nint caller)
    {
        if (User32.IsIconic(caller)) WindowActivation.BringToFront(caller);
    }

    private void StartOverlay(PerfTimer trigger)
    {
        var s = settings.Current;
        bool ocr = _request.Ocr;
        _snapshot = ScreenCapturer.CaptureAll(includeCursor: s.IncludeCursor && !ocr);
        _overlay = new SelectionOverlay();
        _overlay.Completed += OnOverlayCompleted;
        _overlay.ColorPicked += hex => CopyText(hex);
        _overlay.Show(_snapshot, new OverlayOptions(
            _request.Mode,
            s.ShowMagnifier,
            // En modo OCR la barra rápida sobra: al soltar el ratón se reconoce el texto directamente.
            ConfirmOnMouseUp: s.ConfirmOnMouseUp || ocr,
            ShowQuickBar: s.ShowQuickBar && !ocr,
            SnapToEdges: s.SnapToEdges,
            ShowModeBar: s.ShowModeBar,
            TimerSeconds: s.TimerSeconds), trigger);

        // Con el overlay ya visible, arrancamos el editor en paralelo.
        if (s.AfterCapture == AfterCaptureAction.OpenEditor && !ocr)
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
        bool ocr = _request.Ocr;
        try
        {
            if (result.Action == OverlayAction.Timer)
            {
                _request = _request with { Mode = result.Mode };
                StartCountdown(); // el editor preparado sigue esperando: hará falta al acabar
                return;
            }

            var action = result.Action == OverlayAction.Confirm && ocr ? OverlayAction.Ocr : result.Action;
            bool opensEditor = action == OverlayAction.Edit
                || (action == OverlayAction.Confirm && settings.Current.AfterCapture == AfterCaptureAction.OpenEditor);
            if (!opensEditor) editor.CancelPending();
            ReleaseCaller(_request, opensEditor);
            if (action == OverlayAction.Cancel) return;

            var image = snapshot.Extract(result.Region);
            bool isWindow = result.Kind == CaptureKind.Window;
            var info = InfoFor(snapshot, result.Region, result.Kind, result.Window, image);
            snapshot.Dispose();
            snapshot = null!;
            // La región de un OCR no es una captura que se quiera repetir.
            if (result.Kind == CaptureKind.Region && !ocr) RememberRegion(result.Region);

            if (isWindow && action != OverlayAction.Ocr) image = await AddShadowAsync(image);

            if (action == OverlayAction.Ocr)
            {
                await RecognizeAsync(image);
                return; // el texto no entra en el historial
            }

            AddToHistory(image, info); // antes de entregarla: si guardar o abrir el editor falla, no se pierde
            switch (action)
            {
                case OverlayAction.Pin:
                    Pin(image, isWindow ? null : result.Region, info);
                    break;
                case OverlayAction.Edit:
                    await DeliverAsync(image, info, AfterCaptureAction.OpenEditor);
                    break;
                case OverlayAction.Save:
                    await DeliverAsync(image, info, AfterCaptureAction.SaveToFile);
                    break;
                case OverlayAction.Copy:
                    await DeliverAsync(image, info, AfterCaptureAction.CopyToClipboard);
                    break;
                default:
                    await DeliverAsync(image, info, settings.Current.AfterCapture);
                    break;
            }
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
        using var snapshot = ScreenCapturer.CaptureAll(includeWindows: false, includeCursor: settings.Current.IncludeCursor);
        var cursor = Monitors.CursorPosition();
        var region = allMonitors ? snapshot.VirtualBounds : snapshot.MonitorAt(cursor).Monitor.Bounds;
        var image = snapshot.Extract(region);
        var info = InfoFor(snapshot, region, allMonitors ? CaptureKind.AllScreens : CaptureKind.Screen, window: null, image);
        ReleaseCaller(_request, opensEditor: settings.Current.AfterCapture == AfterCaptureAction.OpenEditor);
        _ = DeliverAndRecordAsync(image, info, settings.Current.AfterCapture);
    }

    // ---------------------------------------------------------------- Repetir región

    private void RememberRegion(PixelRect r)
    {
        var current = settings.Current.LastRegion;
        if (current is [var x, var y, var w, var h] && x == r.X && y == r.Y && w == r.Width && h == r.Height) return;
        try
        {
            settings.Update(s => s.LastRegion = [r.X, r.Y, r.Width, r.Height]);
        }
        catch (Exception ex)
        {
            Log.Warn($"No se pudo recordar la región: {ex.Message}"); // la captura sigue adelante
        }
    }

    /// <summary>Captura al instante la misma región que la última vez, sin overlay.</summary>
    private void RepeatLastRegion()
    {
        if (settings.Current.LastRegion is not [var x, var y, var w, var h])
        {
            tray.ShowBalloon(Strings.RepeatLastRegion, Strings.NoLastRegion);
            return;
        }
        using var snapshot = ScreenCapturer.CaptureAll(includeWindows: true, includeCursor: settings.Current.IncludeCursor);
        var region = new PixelRect(x, y, w, h).Intersect(snapshot.VirtualBounds);
        if (region.IsEmpty)
        {
            tray.ShowBalloon(Strings.RepeatLastRegion, Strings.NoLastRegion);
            return;
        }
        var image = snapshot.Extract(region);
        var info = InfoFor(snapshot, region, CaptureKind.Region, window: null, image);
        _ = DeliverAndRecordAsync(image, info, settings.Current.AfterCapture);
    }

    /// <summary>Metadatos: de una región, los de la ventana que hay bajo su centro; de un monitor completo, ninguna.</summary>
    private static CaptureInfo InfoFor(ScreenSnapshot snapshot, PixelRect region, CaptureKind kind, WindowInfo? window, PixelBuffer image)
    {
        if (kind == CaptureKind.Region) window = snapshot.WindowAt(region.Center);
        return new CaptureInfo(snapshot.Timestamp, kind,
            window is null ? null : WindowEnumerator.GetProcessName(window.ProcessId), window?.Title, image.SourceDpi);
    }

    // ---------------------------------------------------------------- Ventana de la lista

    public async Task CaptureWindowAsync(WindowInfo window)
    {
        try
        {
            var image = await AddShadowAsync(await WindowCapturer.CaptureWindowAsync(window.Handle));
            var info = new CaptureInfo(DateTime.Now, CaptureKind.Window, WindowEnumerator.GetProcessName(window.ProcessId), window.Title, image.SourceDpi);
            await DeliverAndRecordAsync(image, info, settings.Current.AfterCapture);
        }
        catch (Exception ex)
        {
            Log.Error("No se pudo capturar la ventana de la lista", ex);
            tray.ShowBalloon(Strings.CaptureFailedTitle, ex.Message, warning: true);
        }
    }

    /// <summary>Sombra opcional de las capturas de ventana, fuera del hilo que atiende los atajos y la bandeja.</summary>
    private async Task<PixelBuffer> AddShadowAsync(PixelBuffer image) =>
        settings.Current.WindowShadow ? await Task.Run(() => ImageOps.DropShadow(image)) : image;

    // ---------------------------------------------------------------- Entrega

    private async Task DeliverAndRecordAsync(PixelBuffer image, CaptureInfo info, AfterCaptureAction action)
    {
        try
        {
            AddToHistory(image, info); // antes de entregarla: si algo falla, no se pierde
            await DeliverAsync(image, info, action);
        }
        catch (Exception ex)
        {
            Log.Error("Fallo al entregar la captura", ex);
            tray.ShowBalloon(Strings.CaptureFailedTitle, ex.Message, warning: true);
        }
    }

    public async Task DeliverAsync(PixelBuffer image, CaptureInfo info, AfterCaptureAction action)
    {
        switch (action)
        {
            case AfterCaptureAction.OpenEditor:
                await OpenEditorAsync(image, info);
                break;
            case AfterCaptureAction.CopyToClipboard:
                Copy(image, info, notify: true);
                break;
            case AfterCaptureAction.SaveToFile:
                await SaveAsync(image, info, notify: true);
                break;
            case AfterCaptureAction.CopyAndSave:
                Copy(image, info, notify: false);
                await SaveAsync(image, info, notify: true);
                break;
        }

        // Guardado automático: una copia en la carpeta aunque la acción no sea guardar.
        if (settings.Current.AutoSave && action is AfterCaptureAction.OpenEditor or AfterCaptureAction.CopyToClipboard)
        {
            try
            {
                await SaveAsync(image, info, notify: false);
            }
            catch (Exception ex)
            {
                Log.Error("Guardado automático fallido", ex);
            }
        }
    }

    public async Task OpenEditorAsync(PixelBuffer image, CaptureInfo info)
    {
        try
        {
            await editor.OpenAsync(image, info);
        }
        catch (Exception ex)
        {
            Log.Error("No se pudo abrir el editor; se copia la captura", ex);
            bool copied = clipboard.SetImage(image);
            tray.ShowBalloon(Strings.CaptureFailedTitle, copied ? Strings.EditorFailedText : Strings.EditorAndCopyFailedText, warning: true);
        }
    }

    private void Copy(PixelBuffer image, CaptureInfo info, bool notify)
    {
        if (!clipboard.SetImage(image))
        {
            NotifyCopyFailed();
            return;
        }
        Log.Info($"Captura copiada ({image.Width}×{image.Height})");
        if (!notify || !settings.Current.ShowNotifications) return;
        ActionToast.Show(Strings.NotifyCopied, Strings.CopiedText(image.Width, image.Height), image,
        [
            new(Strings.NotifyEdit, () => _ = OpenEditorAsync(image, info), Primary: true),
            new(Strings.PinToScreen, () => Pin(image, null, info)),
        ]);
    }

    private bool CopyText(string text)
    {
        if (clipboard.SetText(text)) return true;
        NotifyCopyFailed();
        return false;
    }

    /// <summary>Se avisa aunque las notificaciones estén quitadas: si no, se pegaría lo que había antes.</summary>
    private void NotifyCopyFailed() => tray.ShowBalloon(Strings.CopyFailed, Strings.CopyFailedText, warning: true);

    /// <summary>Guardado pedido desde una imagen fijada: nadie espera el resultado, así que el fallo se avisa aquí.</summary>
    private async Task SavePinnedAsync(PixelBuffer image, CaptureInfo info)
    {
        try
        {
            await SaveAsync(image, info, notify: true);
        }
        catch (Exception ex)
        {
            Log.Error("No se pudo guardar la imagen fijada", ex);
            tray.ShowBalloon("SnapTools", Strings.SaveFailed(ex.Message), warning: true);
        }
    }

    private async Task SaveAsync(PixelBuffer image, CaptureInfo info, bool notify)
    {
        var path = await QuickSave.SaveAsync(image, info, settings.Current);
        Log.Info($"Captura guardada ({image.Width}×{image.Height})");
        if (!notify || !settings.Current.ShowNotifications) return;
        ActionToast.Show(Strings.NotifySaved, path, image,
        [
            new(Strings.NotifyOpen, () => Shell32.ShellExecuteW(0, "open", path, null, null, SW.SHOWNORMAL)),
            new(Strings.NotifyEdit, () => _ = OpenEditorAsync(image, info), Primary: true),
            new(Strings.NotifyFolder, () => ShowInFolder(path)),
        ], onBodyClick: () => ShowInFolder(path));
    }

    private static void ShowInFolder(string path) =>
        Shell32.ShellExecuteW(0, "open", "explorer.exe", $"/select,\"{path}\"", null, SW.SHOWNORMAL);

    // ---------------------------------------------------------------- Fijar

    public void Pin(PixelBuffer image, PixelRect? screenRect, CaptureInfo info)
    {
        _ = new PinWindow(image, screenRect, new PinActions(
            Copy: img => Copy(img, info, notify: false),
            Save: img => _ = SavePinnedAsync(img, info),
            Edit: img => _ = OpenEditorAsync(img, info)));
        Log.Info($"Imagen fijada ({image.Width}×{image.Height}); fijadas: {PinWindow.Count}");
    }

    // ---------------------------------------------------------------- OCR

    private async Task RecognizeAsync(PixelBuffer image)
    {
        var timer = PerfTimer.Start();
        var text = await OcrService.RecognizeAsync(image);
        if (text is null)
        {
            ActionToast.Show(Strings.OcrTitle, Strings.OcrNoLanguage, null,
            [
                new(Strings.Settings, () => Shell32.ShellExecuteW(0, "open", "ms-settings:regionlanguage", null, null, SW.SHOWNORMAL), Primary: true),
            ]);
            return;
        }
        Log.Info($"OCR: {text.Length} caracteres en {timer.ElapsedMs:F0} ms");
        if (text.Length == 0)
        {
            ActionToast.Show(Strings.OcrTitle, Strings.OcrNothing, image, []);
            return;
        }
        if (!CopyText(text)) return;
        var preview = text.Length > 160 ? text[..160] + "…" : text;
        ActionToast.Show(Strings.OcrCopied(text.Length), preview.ReplaceLineEndings(" ⏎ "), null, []);
    }

    // ---------------------------------------------------------------- Historial

    private void AddToHistory(PixelBuffer image, CaptureInfo info)
    {
        var s = settings.Current;
        if (!s.HistoryEnabled) return;
        int maxItems = s.HistoryMaxItems;
        long maxBytes = s.HistoryMaxMegabytes * 1024L * 1024;
        _ = Task.Run(() =>
        {
            try
            {
                var timer = PerfTimer.Start();
                HistoryStore.Default.Add(image, info, maxItems, maxBytes);
                Log.Debug($"Historial: captura añadida en {timer.ElapsedMs:F0} ms");
            }
            catch (Exception ex)
            {
                Log.Warn($"No se pudo añadir la captura al historial: {ex.Message}");
            }
        });
    }

    public void Dispose()
    {
        _overlay?.Dispose();
        _snapshot?.Dispose();
        _countdown?.Dispose();
        PinWindow.CloseAll();
        ActionToast.CloseCurrent();
    }
}
