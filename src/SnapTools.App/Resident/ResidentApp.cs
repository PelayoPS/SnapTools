using System.Globalization;
using SnapTools.App.Updates;
using SnapTools.Capture;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.Imaging;
using SnapTools.Core.Input;
using SnapTools.Core.Localization;
using SnapTools.Core.Settings;
using SnapTools.Core.Updates;
using SnapTools.Interop;
using SnapTools.Overlay;
using SnapTools.Services.Clipboard;
using SnapTools.Services.Export;
using SnapTools.Services.Hotkeys;
using SnapTools.Services.Ipc;
using SnapTools.Services.Settings;
using SnapTools.Services.Startup;
using SnapTools.Services.Storage;
using SnapTools.Services.Tray;

namespace SnapTools.App.Resident;

/// <summary>
/// Proceso residente: Win32 puro, sin WinUI. Bandeja, atajos globales, overlay,
/// portapapeles y guardado rápido. Ocupa unos pocos MB mientras espera.
/// </summary>
internal sealed class ResidentApp : IDisposable
{
    private readonly SingleInstance _instance;
    private readonly UiDispatcher _dispatcher;
    private readonly SettingsService _settings;
    private readonly HotkeyService _hotkeys;
    private readonly ClipboardService _clipboard;
    private readonly TrayIcon _tray;
    private readonly EditorLauncher _editor;
    private readonly CaptureController _capture;
    private readonly UpdateScheduler _updates;
    private readonly PrintScreenWatcher _printScreen;
    private readonly Dictionary<int, HotkeyAction> _hotkeyIds = [];
    private readonly Timer _trim, _resumeHotkeys;
    private List<string> _unclosedEdits = [];

    public static int Run(string[] args)
    {
        var instance = SingleInstance.TryAcquire();
        if (instance is null)
        {
            // Ya hay un residente: le pasamos la orden (o la de mostrarse) y terminamos.
            User32.AllowSetForegroundWindow(ASFW.ANY);
            return SingleInstance.SendToPrimary(args.Length > 0 ? args : [UiProcess.Show]) ? 0 : 1;
        }

        Log.Initialize(AppPaths.LogDirectory);
        Log.Info($"SnapTools {AppInfo.Version} residente iniciado (portable: {AppPaths.IsPortable})");
        bool atSignIn = StartupService.IsSignInLaunch(args);
        using var app = new ResidentApp(instance, interactive: args.Length == 0 && !atSignIn, atSignIn);
        app.HandleCommand(args, startup: true);
        MessageLoop.Run();
        Log.Info("SnapTools residente cerrado.");
        return 0;
    }

    /// <param name="interactive">Lo ha abierto el usuario (no Windows al iniciar sesión ni una orden concreta).</param>
    /// <param name="atSignIn">Lo ha abierto Windows al iniciar sesión.</param>
    private ResidentApp(SingleInstance instance, bool interactive, bool atSignIn)
    {
        _instance = instance;
        _dispatcher = new UiDispatcher();
        SynchronizationContext.SetSynchronizationContext(new Win32SynchronizationContext(_dispatcher));
        DarkMode.EnableForMenus();

        _settings = new SettingsService(AppPaths.SettingsFile, _dispatcher.Post);
        var settings = _settings.Load();
        Strings.SetLanguage(settings.Language);
        ActionToast.Theme = settings.Theme;
        _settings.WatchForExternalChanges();
        _settings.Changed += OnSettingsChanged;

        _clipboard = new ClipboardService();
        _tray = new TrayIcon(AppIcon.Load(User32.GetSystemMetrics(SM.CXSMICON)), "SnapTools")
        {
            MenuProvider = BuildMenu,
        };
        _tray.Activated += () => StartCapture(CaptureCommand.Region, PerfTimer.Start());
        _editor = new EditorLauncher();
        _capture = new CaptureController(_settings, _clipboard, _tray, _editor);
        // Tras una captura o al cerrar una imagen fijada, el proceso queda con memoria de los mapas de bits ya liberados:
        // pasados unos segundos sin actividad, y con el aviso ya cerrado, devolvemos el working set al sistema.
        _trim = new Timer(_ => _dispatcher.Post(TrimMemory));
        _capture.MemoryReleased += () => _trim.Change(TimeSpan.FromSeconds(10), Timeout.InfiniteTimeSpan);

        _updates = new UpdateScheduler(_settings, _dispatcher.Post);

        _hotkeys = new HotkeyService();
        _hotkeys.HotkeyPressed += OnHotkey;
        _resumeHotkeys = new Timer(_ => _dispatcher.Post(ResumeHotkeys));
        // Con un margen: el Explorador suelta o toma la tecla después de guardar la opción.
        _printScreen = new PrintScreenWatcher(() => _resumeHotkeys.Change(TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan));
        // Primer arranque: la bienvenida ya explica los atajos, Impr Pant y el historial local.
        bool isFirstRun = !settings.WelcomeShown;
        bool welcome = interactive && isFirstRun;
        RegisterHotkeys(settings, notify: !welcome);
        if (welcome)
        {
            Update(s => s.WelcomeShown = true);
            UiProcess.Start(UiProcess.Welcome);
        }
        else if (AppPaths.IsPortableFolderReadOnly)
        {
            _tray.ShowBalloon(Strings.PortableReadOnlyTitle, Strings.PortableReadOnlyText, warning: true);
        }
        if (interactive && !welcome) OpenMainWindow(); // la bienvenida la abre al terminar

        _instance.StartListening(args => _dispatcher.Post(() => HandleCommand(args, startup: false)));

        // Lo que puede esperar a que el escritorio esté listo, para no retrasar el arranque.
        _ = Task.Delay(TimeSpan.FromSeconds(3)).ContinueWith(_ =>
        {
            Housekeeping();
            _dispatcher.Post(OfferRecovery);
        }, TaskScheduler.Default);
        _updates.Start(UpdateSchedule.StartupDelay(isFirstRun, atSignIn));
    }

    /// <summary>Limpieza de temporales y entrada de inicio con Windows; se ejecuta en segundo plano.</summary>
    private static void Housekeeping()
    {
        try
        {
            TempFiles.Cleanup();
            RecoveryStore.Cleanup();
            UpdateInstall.Cleanup();
            if (StartupService.Current is RunKeyStartup run && run.RepairPath()) Log.Info("Inicio con Windows: ruta actualizada tras mover el programa.");
        }
        catch (Exception ex)
        {
            Log.Warn($"Tareas de mantenimiento: {ex.Message}");
        }
    }

    // ---------------------------------------------------------------- Órdenes por línea de comandos

    private void HandleCommand(string[] args, bool startup)
    {
        if (args.Length == 0) return;
        Log.Info($"Orden recibida: {args[0]}{(args[0] is UiProcess.Capture or UiProcess.Hotkeys && args.Length > 1 ? " " + args[1] : "")}");
        switch (args[0])
        {
            case UiProcess.Exit:
                Quit();
                break;
            case UiProcess.Updated: // lo abre el instalador después de «Actualizar»
                ActionToast.Show(Strings.UpdatedTitle(AppInfo.Version), Strings.UpdatedText, null,
                    [new(Strings.UpdateView, () => UpdateCheck.OpenReleasePage(AppInfo.Version))], lifetimeMs: 10_000);
                break;
            case UiProcess.Show when !startup:
                OpenMainWindow(); // han vuelto a abrir la app
                break;
            case UiProcess.MainCapture when args.Length > 3 && nint.TryParse(args[1], CultureInfo.InvariantCulture, out var main)
                && ParseCapture(args[2]) is { } chosen && int.TryParse(args[3], CultureInfo.InvariantCulture, out int delay):
                _capture.Start(chosen, PerfTimer.Start(), main, closeCaller: true, delaySeconds: Math.Clamp(delay, 0, AppSettings.MaxDelaySeconds));
                break;
            case UiProcess.NewCapture when args.Length > 1 && nint.TryParse(args[1], CultureInfo.InvariantCulture, out var editor):
                StartCapture(CaptureCommand.Region, PerfTimer.Start(), editor);
                break;
            case UiProcess.MainClosed when !startup:
                OnMainWindowClosed();
                break;
            case UiProcess.Pin when args.Length > 1:
                PinFromFile(args[1]);
                break;
            case UiProcess.Paste:
                _ = EditFromClipboardAsync();
                break;
            case UiProcess.History:
                OpenHistoryWindow();
                break;
            case UiProcess.Hotkeys when args.Length > 1:
                // La ventana de configuración graba atajos: si siguieran activos, dispararían la captura.
                if (args[1] == UiProcess.Pause) PauseHotkeys();
                else ResumeHotkeys();
                break;
            case UiProcess.Capture:
                var kind = args.Length > 1 ? args[1] : UiProcess.Region;
                if (ParseCapture(kind) is { } c) StartCapture(c, PerfTimer.Start());
                else Log.Warn($"Tipo de captura desconocido: {kind}");
                break;
        }
    }

    /// <summary>Al cerrar la ventana principal se sigue en la bandeja, avisando la primera vez, o se sale.</summary>
    private void OnMainWindowClosed()
    {
        var settings = _settings.Current;
        if (!settings.KeepInTray)
        {
            // Salir cerraría también las imágenes fijadas o una captura a medias.
            if (PinWindow.Count == 0 && !_capture.IsBusy) MessageLoop.Quit();
            return;
        }
        if (settings.TrayNoticeShown) return;
        Update(s => s.TrayNoticeShown = true);
        ActionToast.Show(Strings.TrayNoticeTitle, Strings.TrayNoticeText, null, [new(Strings.Settings, OpenSettingsWindow)], lifetimeMs: 10_000);
    }

    private void Update(Action<AppSettings> change) => _settings.TryUpdate(change, "Residente");

    private static CaptureCommand? ParseCapture(string kind) => kind switch
    {
        UiProcess.Region => CaptureCommand.Region,
        UiProcess.Window => CaptureCommand.Window,
        UiProcess.Screen => CaptureCommand.Screen,
        UiProcess.AllScreens => CaptureCommand.AllScreens,
        UiProcess.Timer => CaptureCommand.Timer,
        UiProcess.Last => CaptureCommand.RepeatRegion,
        UiProcess.Ocr => CaptureCommand.Ocr,
        _ => null,
    };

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
                if (hotkey.IsPlainPrintScreen) usesPlainPrintScreen = true;
                int id = (int)action * 16 + i + 1;
                if (_hotkeys.Register(id, (uint)hotkey.Modifiers, (uint)hotkey.Key)) _hotkeyIds[id] = action;
                else failed.Add(hotkey.ToDisplayString());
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
            Update(s => s.SuppressPrintScreenHint = true);
        }
    }

    /// <summary>Suelta los atajos mientras se graba uno. Si nadie los reanuda (la ventana se cerró), vuelven solos.</summary>
    private void PauseHotkeys()
    {
        _hotkeys.UnregisterAll();
        _hotkeyIds.Clear();
        _resumeHotkeys.Change(TimeSpan.FromSeconds(30), Timeout.InfiniteTimeSpan);
    }

    private void ResumeHotkeys()
    {
        _resumeHotkeys.Change(Timeout.Infinite, Timeout.Infinite);
        RegisterHotkeys(_settings.Current, notify: false);
    }

    private void OnHotkey(int id, long timestamp)
    {
        if (!_hotkeyIds.TryGetValue(id, out var action)) return;
        if (CommandFor(action) is { } command) StartCapture(command, PerfTimer.FromTimestamp(timestamp));
        else if (action == HotkeyAction.OpenHistory) OpenHistoryWindow();
    }

    /// <summary>La captura que hace una acción, o null si no es de captura.</summary>
    private static CaptureCommand? CommandFor(HotkeyAction action) => action switch
    {
        HotkeyAction.CaptureRegion => CaptureCommand.Region,
        HotkeyAction.CaptureWindow => CaptureCommand.Window,
        HotkeyAction.CaptureScreen => CaptureCommand.Screen,
        HotkeyAction.CaptureAllScreens => CaptureCommand.AllScreens,
        HotkeyAction.CaptureWithTimer => CaptureCommand.Timer,
        HotkeyAction.RepeatLastRegion => CaptureCommand.RepeatRegion,
        HotkeyAction.Ocr => CaptureCommand.Ocr,
        _ => null,
    };

    /// <param name="caller">Editor minimizado que pide la captura, o 0.</param>
    private void StartCapture(CaptureCommand command, PerfTimer trigger, nint caller = 0) => _capture.Start(command, trigger, caller);

    private void TrimMemory()
    {
        if (_capture.IsBusy) return; // al terminar se volverá a pedir
        GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        ProcessMemory.TrimWorkingSet();
    }

    // ---------------------------------------------------------------- Ajustes

    private void OnSettingsChanged(AppSettings settings)
    {
        Strings.SetLanguage(settings.Language);
        ActionToast.Theme = settings.Theme;
        var signature = HotkeySignature(settings);
        if (signature == _hotkeySignature) return;
        RegisterHotkeys(settings, notify: true);
    }

    private string? _hotkeySignature;

    private static string HotkeySignature(AppSettings s) =>
        string.Join(';', s.Hotkeys.OrderBy(p => p.Key).Select(p => $"{p.Key}={string.Join(',', p.Value)}"));

    // ---------------------------------------------------------------- Menú de la bandeja

    private IReadOnlyList<PopupMenuItem> BuildMenu()
    {
        var s = _settings.Current;
        bool busy = _capture.IsBusy;

        PopupMenuItem Capture(string text, HotkeyAction action, bool enabled = true) =>
            new(WithKey(text, action), () => StartCapture(CommandFor(action)!.Value, PerfTimer.Start()), !busy && enabled);

        PopupMenuItem After(AfterCaptureAction action) =>
            new(Strings.AfterCaptureName(action), () => Update(x => x.AfterCapture = action), Checked: s.AfterCapture == action);

        return
        [
            new(Strings.OpenApp, OpenMainWindow),
            .. _updates.Available is { } update ? [UpdateMenu(update)] : Array.Empty<PopupMenuItem>(),
            PopupMenuItem.Separator,
            Capture(Strings.CaptureRegion, HotkeyAction.CaptureRegion),
            Capture(Strings.CaptureWindow, HotkeyAction.CaptureWindow),
            Capture(Strings.CaptureScreen, HotkeyAction.CaptureScreen),
            Capture(Strings.CaptureAllScreens, HotkeyAction.CaptureAllScreens),
            Capture(Strings.CaptureWithTimer(s.TimerSeconds), HotkeyAction.CaptureWithTimer),
            Capture(Strings.RepeatLastRegion, HotkeyAction.RepeatLastRegion, s.LastRegion is not null),
            new(Strings.CaptureWindowList, Children: WindowListMenu(busy)),
            Capture(Strings.ExtractTextFromScreen, HotkeyAction.Ocr),
            PopupMenuItem.Separator,
            new(Strings.OpenImage, OpenImageDialog),
            new(Strings.PasteFromClipboard, () => _ = EditFromClipboardAsync()),
            new(WithKey(Strings.History, HotkeyAction.OpenHistory), OpenHistoryWindow),
            .. PinWindow.Count > 0 ? [new PopupMenuItem(Strings.PinCloseAll, PinWindow.CloseAll)] : Array.Empty<PopupMenuItem>(),
            .. _unclosedEdits.Count > 0 ? [new PopupMenuItem(Strings.RecoverEdits(_unclosedEdits.Count), RecoverEdits)] : Array.Empty<PopupMenuItem>(),
            PopupMenuItem.Separator,
            new(Strings.AfterCapture, Children: [.. Enum.GetValues<AfterCaptureAction>().Select(After)]),
            new(Strings.OpenCaptureFolder, () => ShellDialogs.OpenFolder(QuickSave.Folder(_settings.Current))),
            new(Strings.Settings, OpenSettingsWindow),
            new(Strings.OpenSettingsFile, () => ShellDialogs.Open(Path.Combine(Environment.SystemDirectory, "notepad.exe"), $"\"{AppPaths.SettingsFile}\"")),
            new(Strings.UsePrintScreen, PrintScreenKey.OpenWindowsSetting),
            PopupMenuItem.Separator,
            new(Strings.Exit, Quit),
        ];
    }

    private PopupMenuItem UpdateMenu(string version)
    {
        void View() => UpdateCheck.OpenReleasePage(version);
        return UpdateInstall.IsAvailable
            ? new(Strings.UpdateMenu(version), Children: [new(Strings.UpdateInstall, () => _updates.Install(version)), new(Strings.UpdateView, View)])
            : new(Strings.UpdateMenu(version), View);
    }

    /// <summary>Muestra el primer atajo de la acción alineado a la derecha del menú (separador \t).</summary>
    private string WithKey(string text, HotkeyAction action)
    {
        var keys = _settings.Current.HotkeysFor(action).Select(h => h.ToDisplayString()).FirstOrDefault();
        return keys is null ? text : $"{text}\t{keys}";
    }

    /// <summary>Sale de la app. La ventana principal se cierra también: sin el residente, volvería a arrancarlo al capturar.</summary>
    private static void Quit()
    {
        var main = User32.FindWindowW(UiProcess.WindowClass, Strings.MainTitle);
        if (main != 0) User32.PostMessageW(main, WM.CLOSE, 0, 0);
        MessageLoop.Quit();
    }

    private static void OpenMainWindow() => UiProcess.Start(UiProcess.Main);

    private static void OpenSettingsWindow() => UiProcess.Start(UiProcess.Settings);

    private static void OpenHistoryWindow() => UiProcess.Start(UiProcess.History);

    /// <summary>Ventanas de otras apps (también minimizadas o tapadas) para capturarlas directamente.</summary>
    private List<PopupMenuItem> WindowListMenu(bool busy)
    {
        var items = new List<PopupMenuItem>();
        foreach (var window in WindowEnumerator.CapturableWindows().Take(30))
        {
            var title = window.Title.Length > 60 ? window.Title[..57] + "…" : window.Title;
            if (window.IsMinimized) title += $" ({Strings.Minimized})";
            items.Add(new PopupMenuItem(title.Replace("&", "&&"), () => _ = _capture.CaptureWindowAsync(window), !busy));
        }
        if (items.Count == 0) items.Add(new PopupMenuItem("—", null, Enabled: false));
        return items;
    }

    // ---------------------------------------------------------------- Abrir, pegar, fijar

    private void OpenImageDialog()
    {
        if (ImageFileDialog.Pick(0, QuickSave.Folder(_settings.Current)) is { } path) UiProcess.Start(UiProcess.Open, path);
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
                _ => null, // una ruta de archivo se abre en el editor justo debajo
            };
            if (image is null && content?.FilePath is { } path && ImageFileDialog.CanOpen(path))
            {
                UiProcess.Start(UiProcess.Open, path);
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
            if (!TempFiles.Contains(full)) return;
            var image = RawImageFile.Read(full);
            TempFiles.TryDelete(full);
            _capture.Pin(image, null, new CaptureInfo(DateTime.Now, CaptureKind.File, SourceDpi: image.SourceDpi));
        }
        catch (Exception ex)
        {
            Log.Error("No se pudo fijar la imagen", ex);
        }
    }

    // ---------------------------------------------------------------- Recuperación

    private void OfferRecovery()
    {
        try { _unclosedEdits = RecoveryStore.FindOrphans(); }
        catch (Exception ex)
        {
            Log.Warn($"Recuperación: no se pudo revisar la carpeta: {ex.Message}");
            return;
        }
        if (_unclosedEdits.Count == 0) return;
        Log.Info($"Recuperación: {_unclosedEdits.Count} edición(es) sin cerrar");
        ActionToast.Show(Strings.RecoveryTitle, Strings.RecoveryFound(_unclosedEdits.Count), null,
        [
            new(Strings.NotifyOpen, RecoverEdits, Primary: true),
            new(Strings.HistoryDelete, DiscardEdits),
        ], lifetimeMs: 0);
    }

    /// <summary>También está en el menú de la bandeja: el aviso no se puede manejar con el teclado.</summary>
    private void RecoverEdits()
    {
        ActionToast.CloseCurrent();
        foreach (var file in TakeUnclosedEdits())
        {
            try { UiProcess.Start(UiProcess.Open, RecoveryStore.Claim(file)); }
            catch (Exception ex) { Log.Error("Recuperación: no se pudo abrir", ex); }
        }
    }

    private void DiscardEdits()
    {
        foreach (var file in TakeUnclosedEdits()) TempFiles.TryDelete(file);
    }

    private List<string> TakeUnclosedEdits()
    {
        var files = _unclosedEdits;
        _unclosedEdits = [];
        return files;
    }

    public void Dispose()
    {
        _updates.Dispose();
        _capture.Dispose(); // cierra las imágenes fijadas, que aún piden devolver memoria
        _trim.Dispose();
        _printScreen.Dispose();
        _resumeHotkeys.Dispose();
        _editor.Dispose();
        _hotkeys.Dispose();
        _tray.Dispose();
        _clipboard.Dispose(); // WM_RENDERALLFORMATS deja el PNG en el portapapeles antes de cerrar
        _settings.Dispose();
        _dispatcher.Dispose();
        _instance.Dispose();
        TempFiles.Cleanup();
    }
}
