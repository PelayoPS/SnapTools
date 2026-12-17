using Microsoft.UI.Xaml;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.Imaging;
using SnapTools.Editor;
using SnapTools.Interop;
using Microsoft.UI.Dispatching;
using SnapTools.Capture;
using SnapTools.Core.Document;
using SnapTools.Core.Localization;
using SnapTools.Services.Export;
using SnapTools.Services.History;
using SnapTools.Services.Ipc;
using SnapTools.Services.Settings;
using Windows.Graphics;
using SnapTools.Services.Storage;

namespace SnapTools.App;

/// <summary>
/// Proceso de UI (WinUI 3). Solo existe mientras hay una ventana abierta: al cerrarla el proceso
/// termina y libera toda su memoria (ADR-011).
/// </summary>
public partial class App : Application
{
    private readonly string[] _args;

    public App(string[] args)
    {
        _args = args;
        InitializeComponent();
        UnhandledException += (_, e) => Log.Error("Excepción no controlada en el proceso de UI", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error("Excepción no controlada (dominio)", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => Log.Error("Excepción de tarea no observada", e.Exception);
    }

    public static string DataDirectory => AppPaths.LocalDirectory;

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        Log.Initialize(AppPaths.LogDirectory);
        DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;

        if (_args[0].StartsWith("--spike", StringComparison.Ordinal))
        {
            Log.MinimumLevel = LogLevel.Debug;
            try
            {
                await Spike.SpikeRunner.RunAsync(_args);
            }
            catch (Exception ex)
            {
                Log.Error("El spike falló", ex);
            }
            Exit();
            return;
        }

        if (_args[0] == "--settings")
        {
            OpenSettings();
            return;
        }

        if (_args[0] == "--history")
        {
            OpenHistory();
            return;
        }

        try
        {
            if (_args[0] == "--open" && _args.Length > 1) await OpenFileAsync(_args[1]);
            else await RunEditorAsync();
        }
        catch (Exception ex)
        {
            Log.Error("Error en el proceso del editor", ex);
            Exit();
        }
    }

    private static Mutex? s_settingsMutex;

    /// <summary>Ventana de configuración; si ya hay una abierta, se trae al frente y se sale.</summary>
    private void OpenSettings()
    {
        s_settingsMutex = new Mutex(initiallyOwned: true, @"Local\SnapTools.Settings", out bool created);
        if (!created)
        {
            Strings.SetLanguage(new SettingsService(AppPaths.SettingsFile, _ => { }).Load().Language);
            if (User32.FindWindowW(null, Strings.SettingsTitle) is var existing and not 0)
            {
                User32.ShowWindow(existing, 9 /* SW_RESTORE */);
                User32.SetForegroundWindow(existing);
            }
            Exit();
            return;
        }

        var service = new SettingsService(AppPaths.SettingsFile, action => DispatcherQueue.GetForCurrentThread().TryEnqueue(() => action()));
        service.Load();
        Strings.SetLanguage(service.Current.Language);
        var window = new SettingsWindow(service);
        window.Closed += (_, _) =>
        {
            service.Dispose();
            s_settingsMutex.ReleaseMutex();
            Exit();
        };
        var monitor = Monitors.FromPoint(Monitors.GetAll(), Monitors.CursorPosition());
        window.Place(new RectInt32(monitor.WorkArea.X, monitor.WorkArea.Y, monitor.WorkArea.Width, monitor.WorkArea.Height), monitor.Scale);
        window.Activate();
        User32.SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(window));
        Log.Info($"Configuración abierta en {PerfTimer.FromTimestamp(Program.StartTimestamp).ElapsedMs:F0} ms");
    }

    private static Mutex? s_historyMutex;

    /// <summary>Ventana del historial (QOL-06); una sola instancia, como la configuración.</summary>
    private void OpenHistory()
    {
        var settings = new SettingsService(AppPaths.SettingsFile, _ => { }).Load();
        Strings.SetLanguage(settings.Language);
        s_historyMutex = new Mutex(initiallyOwned: true, @"Local\SnapTools.History", out bool created);
        if (!created)
        {
            if (User32.FindWindowW(null, Strings.HistoryTitle) is var existing and not 0)
            {
                User32.ShowWindow(existing, 9 /* SW_RESTORE */);
                User32.SetForegroundWindow(existing);
            }
            Exit();
            return;
        }
        var window = new HistoryWindow(HistoryStore.Default, settings);
        window.Closed += (_, _) =>
        {
            s_historyMutex.ReleaseMutex();
            Exit();
        };
        var monitor = Monitors.FromPoint(Monitors.GetAll(), Monitors.CursorPosition());
        window.Place(new RectInt32(monitor.WorkArea.X, monitor.WorkArea.Y, monitor.WorkArea.Width, monitor.WorkArea.Height), monitor.Scale);
        window.Activate();
        User32.SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(window));
        Log.Info($"Historial abierto en {PerfTimer.FromTimestamp(Program.StartTimestamp).ElapsedMs:F0} ms");
    }

    /// <summary>
    /// Abre un archivo en el editor (QOL-10): proyecto .snapt (anotaciones editables), una captura
    /// del historial (con sus metadatos) o cualquier imagen.
    /// </summary>
    private async Task OpenFileAsync(string path)
    {
        var timer = PerfTimer.Start();
        EditorDocument document;
        try
        {
            path = Path.GetFullPath(path);
            if (ProjectFile.IsProject(path))
            {
                document = await Task.Run(() => ProjectFile.Load(path));
            }
            else
            {
                var image = await ImageDecoder.DecodeFileAsync(path);
                document = new EditorDocument(image, HistoryInfo(path) ??
                    new CaptureInfo(File.GetLastWriteTime(path), CaptureKind.File, WindowTitle: Path.GetFileNameWithoutExtension(path), SourceDpi: image.SourceDpi));
            }
        }
        catch (Exception ex)
        {
            Log.Error("No se pudo abrir el archivo", ex);
            Strings.SetLanguage(new SettingsService(AppPaths.SettingsFile, _ => { }).Load().Language);
            User32.MessageBoxW(0, Strings.OpenFailed(ex.Message), "SnapTools", 0x10 /* MB_ICONERROR */);
            Exit();
            return;
        }
        Log.Info($"Archivo abierto ({document.BaseImage.Width}×{document.BaseImage.Height}) en {timer.ElapsedMs:F0} ms");
        OpenWindow(document);
    }

    /// <summary>Si la imagen es del historial, recupera la app y el título de su JSON (para {app}, {titulo_ventana}).</summary>
    private static CaptureInfo? HistoryInfo(string path)
    {
        var store = HistoryStore.Default;
        if (!string.Equals(Path.GetDirectoryName(path), Path.GetFullPath(store.Folder), StringComparison.OrdinalIgnoreCase)) return null;
        var id = Path.GetFileNameWithoutExtension(path);
        return store.List().FirstOrDefault(e => e.Id == id)?.ToCaptureInfo();
    }

    private async Task RunEditorAsync()
    {
        var pipe = GetArg("--pipe");
        if (pipe is null)
        {
            Log.Warn("Proceso de UI sin --pipe: nada que abrir.");
            Exit();
            return;
        }

        var ready = PerfTimer.FromTimestamp(Program.StartTimestamp).ElapsedMs;
        Log.Info($"Proceso de UI listo en {ready:F0} ms; esperando la imagen.");
        var received = await ImageChannel.ReceiveAsync(pipe, TimeSpan.FromMinutes(30));
        if (received is not { } r)
        {
            Exit(); // captura cancelada o residente cerrado
            return;
        }
        OpenWindow(new EditorDocument(r.Image, r.Info));
    }

    private void OpenWindow(EditorDocument document)
    {
        var timer = PerfTimer.Start();
        var host = new EditorHost(new SettingsService(AppPaths.SettingsFile, action => DispatcherQueue.GetForCurrentThread().TryEnqueue(() => action())));
        Strings.SetLanguage(host.Settings.Language);
        var window = new EditorWindow(document, host);
        window.FirstDraw += () => Log.Info($"Editor: imagen visible {timer.ElapsedMs:F0} ms después de recibirla");
        window.Closed += (_, _) =>
        {
            host.Dispose();
            Exit();
        };

        var monitor = Monitors.FromPoint(Monitors.GetAll(), Monitors.CursorPosition());
        var area = monitor.WorkArea;
        window.PlaceOnMonitor(new RectInt32(area.X, area.Y, area.Width, area.Height), monitor.Scale);
        window.Activate();
        User32.SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(window));
    }

    private string? GetArg(string name)
    {
        int i = Array.IndexOf(_args, name);
        return i >= 0 && i + 1 < _args.Length ? _args[i + 1] : null;
    }
}
