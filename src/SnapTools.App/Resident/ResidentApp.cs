using SnapTools.Capture;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.Document;
using SnapTools.Core.Imaging;
using SnapTools.Core.Input;
using SnapTools.Core.Localization;
using SnapTools.Core.Settings;
using SnapTools.Interop;
using SnapTools.Overlay;
using SnapTools.Services.Clipboard;
using SnapTools.Services.Export;
using SnapTools.Services.Hotkeys;
using SnapTools.Services.Ipc;
using SnapTools.Services.Settings;
using SnapTools.Services.Storage;
using SnapTools.Services.Tray;

namespace SnapTools.App.Resident;

/// <summary>
/// Proceso residente (ADR-011): Win32 puro, sin WinUI. Bandeja, atajos globales, overlay,
/// portapapeles y guardado rápido. Ocupa unos pocos MB mientras espera.
/// </summary>
internal sealed class ResidentApp : IDisposable
{
    private const uint ASFW_ANY = unchecked((uint)-1);

    private readonly SingleInstance _instance;
    private readonly UiDispatcher _dispatcher;
    private readonly SettingsService _settings;
    private readonly HotkeyService _hotkeys;
    private readonly ClipboardService _clipboard;
    private readonly TrayIcon _tray;
    private readonly EditorLauncher _editor;
    private readonly CaptureController _capture;
    private readonly Dictionary<int, HotkeyAction> _hotkeyIds = [];
    private PerfTimer _idleTrim;

    public static int Run(string[] args)
    {
        var instance = SingleInstance.TryAcquire();
        if (instance is null)
        {
            // Ya hay un residente: le pasamos la orden (o "--show") y terminamos.
            User32.AllowSetForegroundWindow(ASFW_ANY);
            return SingleInstance.SendToPrimary(args.Length > 0 ? args : ["--show"]) ? 0 : 1;
        }

        Log.Initialize(AppPaths.LogDirectory);
        Log.Info($"SnapTools {typeof(ResidentApp).Assembly.GetName().Version} residente iniciado (portable: {AppPaths.IsPortable})");
        using var app = new ResidentApp(instance);
        app.HandleCommand(args, startup: true);
        MessageLoop.Run();
        Log.Info("SnapTools residente cerrado.");
        return 0;
    }

    private ResidentApp(SingleInstance instance)
    {
        _instance = instance;
        _dispatcher = new UiDispatcher();
        SynchronizationContext.SetSynchronizationContext(new Win32SynchronizationContext(_dispatcher));
        DarkMode.EnableForMenus();

        _settings = new SettingsService(AppPaths.SettingsFile, _dispatcher.Post);
        var settings = _settings.Load();
        Strings.SetLanguage(settings.Language);
        _settings.WatchForExternalChanges();
        _settings.Changed += OnSettingsChanged;

        _clipboard = new ClipboardService();
        _tray = new TrayIcon(IconFactory.CreateAppIcon(User32.GetSystemMetrics(SM.CXSMICON) >= 20 ? 32 : 16), "SnapTools")
        {
            MenuProvider = BuildMenu,
        };
        _tray.Activated += () => StartCapture(CaptureCommand.Region, PerfTimer.Start());
        _editor = new EditorLauncher();
        _capture = new CaptureController(_settings, _clipboard, _tray, _editor);

        _hotkeys = new HotkeyService();
        _hotkeys.HotkeyPressed += OnHotkey;
        RegisterHotkeys(settings, notify: true);

        _instance.StartListening(args => _dispatcher.Post(() => HandleCommand(args, startup: false)));

        // Recuperación tras un cierre inesperado del editor (NFR-08), cuando el escritorio ya está listo.
        _ = Task.Delay(TimeSpan.FromSeconds(3)).ContinueWith(_ => _dispatcher.Post(OfferRecovery), TaskScheduler.Default);
    }

    // ---------------------------------------------------------------- Órdenes por línea de comandos

    private void HandleCommand(string[] args, bool startup)
    {
        if (args.Length == 0) return;
        Log.Info($"Orden recibida: {string.Join(' ', args)}");
        switch (args[0])
        {
            case "--exit":
                MessageLoop.Quit();
                break;
            case "--show" when !startup:
                _tray.ShowBalloon(Strings.AlreadyRunningTitle, Strings.AlreadyRunningText);
                break;
            case "--pin" when args.Length > 1:
                PinFromFile(args[1]);
                break;
            case "--paste":
                _ = EditFromClipboardAsync();
                break;
            case "--history":
                OpenHistoryWindow();
                break;
            case "--capture":
                var kind = args.Length > 1 ? args[1] : "region";
                CaptureCommand? cmd = kind switch
                {
                    "region" => CaptureCommand.Region,
                    "window" => CaptureCommand.Window,
                    "screen" => CaptureCommand.Screen,
                    "all" => CaptureCommand.AllScreens,
                    "timer" => CaptureCommand.Timer,
                    "last" => CaptureCommand.RepeatRegion,
                    "ocr" => CaptureCommand.Ocr,
                    _ => null,
                };
                if (cmd is { } c) StartCapture(c, PerfTimer.Start());
                else Log.Warn($"Tipo de captura desconocido: {kind}");
                break;
        }
    }

    // ---------------------------------------------------------------- Atajos

    private void RegisterHotkeys(AppSettings settings, bool notify)
    {
        _hotkeys.UnregisterAll();
        _hotkeyIds.Clear();
        _hotkeySignature = HotkeySignature(settings);
        var failed = new List<string>();
        bool printScreenReserved = PrintScreenKey.IsReservedBySnippingTool();
        bool usesPlainPrintScreen = false;

        foreach (var (action, keys) in settings.Hotkeys)
        {
            for (int i = 0; i < keys.Count; i++)
            {
                if (!Hotkey.TryParse(keys[i], out var hotkey))
                {
                    Log.Warn($"Atajo no válido en la configuración: \"{keys[i]}\" ({action})");
                    continue;
                }
                if (hotkey.Key == VK.SNAPSHOT && hotkey.Modifiers == 0) usesPlainPrintScreen = true;
                int id = (int)action * 16 + i + 1;
                if (_hotkeys.Register(id, (uint)hotkey.Modifiers, (uint)hotkey.Key)) _hotkeyIds[id] = action;
                else failed.Add(hotkey.ToString());
            }
        }
        Log.Info($"Atajos registrados: {_hotkeyIds.Count}; fallidos: {failed.Count}");
        if (!notify) return;

        if (failed.Count > 0)
        {
            _tray.ShowBalloon(Strings.HotkeyFailedTitle, Strings.HotkeyFailedText(string.Join(", ", failed)), warning: true);
        }
        else if (usesPlainPrintScreen && printScreenReserved && !settings.SuppressPrintScreenHint)
        {
            // Windows 11 entrega Impr Pant a Recortes: explicamos cómo recuperarla (solo una vez).
            _tray.ShowBalloon(Strings.PrintScreenTitle, Strings.PrintScreenText, onClick: PrintScreenKey.OpenWindowsSetting);
            _settings.Update(s => s.SuppressPrintScreenHint = true);
        }
    }

    private void OnHotkey(int id, long timestamp)
    {
        if (!_hotkeyIds.TryGetValue(id, out var action)) return;
        var trigger = PerfTimer.FromTimestamp(timestamp);
        switch (action)
        {
            case HotkeyAction.CaptureRegion: StartCapture(CaptureCommand.Region, trigger); break;
            case HotkeyAction.CaptureWindow: StartCapture(CaptureCommand.Window, trigger); break;
            case HotkeyAction.CaptureScreen: StartCapture(CaptureCommand.Screen, trigger); break;
            case HotkeyAction.CaptureAllScreens: StartCapture(CaptureCommand.AllScreens, trigger); break;
            case HotkeyAction.CaptureWithTimer: StartCapture(CaptureCommand.Timer, trigger); break;
            case HotkeyAction.RepeatLastRegion: StartCapture(CaptureCommand.RepeatRegion, trigger); break;
            case HotkeyAction.Ocr: StartCapture(CaptureCommand.Ocr, trigger); break;
            case HotkeyAction.OpenHistory: OpenHistoryWindow(); break;
        }
    }

    private void StartCapture(CaptureCommand command, PerfTimer trigger)
    {
        _capture.Start(command, trigger);
        ScheduleTrim();
    }

    /// <summary>
    /// Tras una captura el proceso queda con memoria de los mapas de bits ya liberados:
    /// pasados unos segundos sin actividad, devolvemos el working set al sistema.
    /// </summary>
    private void ScheduleTrim()
    {
        _idleTrim = PerfTimer.Start();
        _ = Task.Delay(TimeSpan.FromSeconds(10)).ContinueWith(_ => _dispatcher.Post(() =>
        {
            if (_capture.IsBusy || _idleTrim.ElapsedMs < 9_500) return;
            GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            ProcessMemory.TrimWorkingSet();
        }), TaskScheduler.Default);
    }

    // ---------------------------------------------------------------- Ajustes

    private void OnSettingsChanged(AppSettings settings)
    {
        Strings.SetLanguage(settings.Language);
        var signature = HotkeySignature(settings);
        if (signature == _hotkeySignature) return;
        RegisterHotkeys(settings, notify: true);
    }

    private string? _hotkeySignature;

    private static string HotkeySignature(AppSettings s) =>
        string.Join(';', s.Hotkeys.OrderBy(p => p.Key).Select(p => $"{p.Key}={string.Join(',', p.Value)}"));

    private void SetAfterCapture(AfterCaptureAction action) => _settings.Update(s => s.AfterCapture = action);

    // ---------------------------------------------------------------- Menú de la bandeja

    private IReadOnlyList<TrayMenuItem> BuildMenu()
    {
        var s = _settings.Current;
        bool busy = _capture.IsBusy;
        return
        [
            new(WithKey(Strings.CaptureRegion, HotkeyAction.CaptureRegion), () => StartCapture(CaptureCommand.Region, PerfTimer.Start()), !busy),
            new(WithKey(Strings.CaptureWindow, HotkeyAction.CaptureWindow), () => StartCapture(CaptureCommand.Window, PerfTimer.Start()), !busy),
            new(WithKey(Strings.CaptureScreen, HotkeyAction.CaptureScreen), () => StartCapture(CaptureCommand.Screen, PerfTimer.Start()), !busy),
            new(WithKey(Strings.CaptureAllScreens, HotkeyAction.CaptureAllScreens), () => StartCapture(CaptureCommand.AllScreens, PerfTimer.Start()), !busy),
            new(WithKey(Strings.CaptureWithTimer(s.TimerSeconds), HotkeyAction.CaptureWithTimer), () => StartCapture(CaptureCommand.Timer, PerfTimer.Start()), !busy),
            new(WithKey(Strings.RepeatLastRegion, HotkeyAction.RepeatLastRegion), () => StartCapture(CaptureCommand.RepeatRegion, PerfTimer.Start()), !busy && s.LastRegion is not null),
            new(Strings.CaptureWindowList, Children: WindowListMenu(busy)),
            new(WithKey(Strings.ExtractTextFromScreen, HotkeyAction.Ocr), () => StartCapture(CaptureCommand.Ocr, PerfTimer.Start()), !busy),
            TrayMenuItem.Separator,
            new(Strings.OpenImage, OpenImageDialog),
            new(Strings.PasteFromClipboard, () => _ = EditFromClipboardAsync()),
            new(WithKey(Strings.History, HotkeyAction.OpenHistory), OpenHistoryWindow),
            .. PinWindow.Count > 0 ? [new TrayMenuItem(Strings.PinCloseAll, PinWindow.CloseAll)] : Array.Empty<TrayMenuItem>(),
            TrayMenuItem.Separator,
            new(Strings.AfterCapture, Children:
            [
                new(Strings.AfterOpenEditor, () => SetAfterCapture(AfterCaptureAction.OpenEditor), Checked: s.AfterCapture == AfterCaptureAction.OpenEditor),
                new(Strings.AfterCopy, () => SetAfterCapture(AfterCaptureAction.CopyToClipboard), Checked: s.AfterCapture == AfterCaptureAction.CopyToClipboard),
                new(Strings.AfterSave, () => SetAfterCapture(AfterCaptureAction.SaveToFile), Checked: s.AfterCapture == AfterCaptureAction.SaveToFile),
                new(Strings.AfterCopyAndSave, () => SetAfterCapture(AfterCaptureAction.CopyAndSave), Checked: s.AfterCapture == AfterCaptureAction.CopyAndSave),
            ]),
            new(Strings.OpenCaptureFolder, OpenCaptureFolder),
            new(Strings.Settings, OpenSettingsWindow),
            new(Strings.OpenSettingsFile, () => Shell32.ShellExecuteW(0, "open", "notepad.exe", $"\"{AppPaths.SettingsFile}\"", null, SW.SHOWNORMAL)),
            new(Strings.UsePrintScreen, PrintScreenKey.OpenWindowsSetting),
            TrayMenuItem.Separator,
            new(Strings.Exit, MessageLoop.Quit),
        ];
    }

    /// <summary>Muestra el primer atajo de la acción alineado a la derecha del menú (separador \t).</summary>
    private string WithKey(string text, HotkeyAction action)
    {
        var keys = _settings.Current.Hotkeys.GetValueOrDefault(action);
        return keys is { Count: > 0 } && Hotkey.TryParse(keys[0], out var hk) ? $"{text}\t{hk}" : text;
    }

    private static void OpenSettingsWindow() => StartUiProcess("--settings");

    private static void OpenHistoryWindow() => StartUiProcess("--history");

    /// <summary>Lanza un proceso de UI (configuración, historial, abrir archivo) y le cede el primer plano.</summary>
    private static void StartUiProcess(params string[] args)
    {
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo(AppPaths.ExecutablePath) { UseShellExecute = false };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var process = System.Diagnostics.Process.Start(psi);
            if (process is not null) User32.AllowSetForegroundWindow((uint)process.Id);
        }
        catch (Exception ex)
        {
            Log.Error($"No se pudo abrir {string.Join(' ', args)}", ex);
        }
    }

    /// <summary>Ventanas de otras apps (también minimizadas o tapadas) para capturarlas directamente (CAP-07).</summary>
    private List<TrayMenuItem> WindowListMenu(bool busy)
    {
        var items = new List<TrayMenuItem>();
        foreach (var w in WindowEnumerator.CapturableWindows().Take(30))
        {
            var title = w.Title.Length > 60 ? w.Title[..57] + "…" : w.Title;
            if (w.IsMinimized) title += $" ({Strings.Minimized})";
            var window = w;
            items.Add(new TrayMenuItem(title.Replace("&", "&&"), () => _ = _capture.CaptureWindowAsync(window), !busy));
        }
        if (items.Count == 0) items.Add(new TrayMenuItem("—", null, Enabled: false));
        return items;
    }

    // ---------------------------------------------------------------- Abrir, pegar, fijar (QOL-07, QOL-10, QOL-11)

    private void OpenImageDialog()
    {
        var patterns = string.Join(';', ImageDecoder.Extensions.Append(ProjectFile.Extension).Select(e => "*" + e));
        var folder = string.IsNullOrWhiteSpace(_settings.Current.SaveFolder) ? AppPaths.DefaultSaveFolder : _settings.Current.SaveFolder;
        var path = ShellDialogs.OpenFile(0, Strings.OpenImageTitle, Directory.Exists(folder) ? folder : null,
            [new ShellDialogs.FileFilter(Strings.ImagesAndProjects, patterns, ".png")]);
        if (path is not null) StartUiProcess("--open", path);
    }

    private async Task EditFromClipboardAsync()
    {
        try
        {
            var content = _clipboard.GetImage();
            PixelBuffer? image = content switch
            {
                { Pixels: { } px } => px,
                { Encoded: { } bytes } => await ImageDecoder.DecodeAsync(bytes),
                { FilePath: { } file } when ImageDecoder.IsSupported(file) || ProjectFile.IsProject(file) => null,
                _ => null,
            };
            if (image is null && content?.FilePath is { } path && (ImageDecoder.IsSupported(path) || ProjectFile.IsProject(path)))
            {
                StartUiProcess("--open", path);
                return;
            }
            if (image is null)
            {
                _tray.ShowBalloon(Strings.PasteFromClipboard, Strings.ClipboardEmpty);
                return;
            }
            await _capture.OpenEditorAsync(image, new CaptureInfo(DateTime.Now, CaptureKind.Clipboard, SourceDpi: image.SourceDpi));
        }
        catch (Exception ex)
        {
            Log.Error("No se pudo abrir la imagen del portapapeles", ex);
            _tray.ShowBalloon(Strings.PasteFromClipboard, ex.Message, warning: true);
        }
    }

    /// <summary>El editor pide fijar una imagen: llega como archivo temporal sin comprimir.</summary>
    private void PinFromFile(string path)
    {
        try
        {
            var full = Path.GetFullPath(path);
            // Solo se aceptan temporales propios: la pipe es del usuario, pero no se abre cualquier ruta.
            if (!full.StartsWith(Path.GetFullPath(AppPaths.TempDirectory), StringComparison.OrdinalIgnoreCase)) return;
            var image = RawImageFile.Read(full);
            File.Delete(full);
            _capture.Pin(image, null, new CaptureInfo(DateTime.Now, CaptureKind.File, SourceDpi: image.SourceDpi));
        }
        catch (Exception ex)
        {
            Log.Error("No se pudo fijar la imagen", ex);
        }
    }

    // ---------------------------------------------------------------- Recuperación (NFR-08)

    private void OfferRecovery()
    {
        List<string> orphans;
        try { orphans = RecoveryStore.FindOrphans(); }
        catch (Exception ex)
        {
            Log.Warn($"Recuperación: no se pudo revisar la carpeta: {ex.Message}");
            return;
        }
        if (orphans.Count == 0) return;
        Log.Info($"Recuperación: {orphans.Count} edición(es) sin cerrar");
        ActionToast.Show(Strings.RecoveryTitle, Strings.RecoveryFound(orphans.Count), null,
        [
            new(Strings.NotifyOpen, () =>
            {
                foreach (var file in orphans)
                {
                    try { StartUiProcess("--open", RecoveryStore.Claim(file)); }
                    catch (Exception ex) { Log.Error("Recuperación: no se pudo abrir", ex); }
                }
            }, Primary: true),
            new(Strings.HistoryDelete, () =>
            {
                foreach (var file in orphans)
                {
                    try { File.Delete(file); }
                    catch (IOException) { }
                }
            }),
        ], lifetimeMs: 0);
    }

    private void OpenCaptureFolder()
    {
        var folder = string.IsNullOrWhiteSpace(_settings.Current.SaveFolder) ? AppPaths.DefaultSaveFolder : _settings.Current.SaveFolder;
        Directory.CreateDirectory(folder);
        Shell32.ShellExecuteW(0, "open", folder, null, null, SW.SHOWNORMAL);
    }

    public void Dispose()
    {
        _capture.Dispose();
        _editor.Dispose();
        _hotkeys.Dispose();
        _tray.Dispose();
        _clipboard.Dispose(); // WM_RENDERALLFORMATS deja el PNG en el portapapeles antes de cerrar
        _settings.Dispose();
        _dispatcher.Dispose();
        _instance.Dispose();
    }
}
