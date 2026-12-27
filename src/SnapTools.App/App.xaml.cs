using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using SnapTools.Capture;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.Document;
using SnapTools.Core.Geometry;
using SnapTools.Core.Imaging;
using SnapTools.Core.Localization;
using SnapTools.Editor;
using SnapTools.Effects;
using SnapTools.Interop;
using SnapTools.Services.Export;
using SnapTools.Services.History;
using SnapTools.Services.Ipc;
using SnapTools.Services.Settings;
using SnapTools.Services.Storage;
using Windows.Graphics;

namespace SnapTools.App;

/// <summary>
/// Proceso de UI (WinUI 3). Solo existe mientras hay una ventana abierta: al cerrarla el proceso
/// termina y libera toda su memoria.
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

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        Log.Initialize(AppPaths.LogDirectory);
        DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
        UiKit.HighContrast = Accessibility.HighContrast;

#if SPIKE
        if (_args[0] == "--spike")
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
#endif

        try
        {
            switch (_args[0])
            {
                case UiProcess.Settings:
                    OpenSingle("Settings", () => Strings.SettingsTitle, service => new SettingsWindow(service), 940, 820);
                    break;
                case UiProcess.History:
                    OpenSingle("History", () => Strings.HistoryTitle, service => new HistoryWindow(HistoryStore.Default, service.Current), 1180, 820);
                    break;
                case UiProcess.Main:
                    OpenSingle("Main", () => Strings.MainTitle, service => new MainWindow(service), MainWindow.DefaultWidth, MainWindow.DefaultHeight);
                    break;
                case UiProcess.Welcome:
                    OpenSingle("Welcome", () => Strings.WelcomeTitle, service => new WelcomeWindow(service), 660, 820);
                    break;
                case UiProcess.Open when _args.Length > 1:
                    await OpenFileAsync(_args[1]);
                    break;
                default:
                    await RunEditorAsync();
                    break;
            }
        }
        catch (Exception ex)
        {
            Log.Error("Error en el proceso de UI", ex);
            Exit();
        }
    }

    private static Mutex? s_singleWindow;

    /// <summary>
    /// Ventana de la que solo puede haber una (principal, configuración, historial, bienvenida): si ya está
    /// abierta en otro proceso, se trae al frente y este termina. El tamaño va en píxeles lógicos.
    /// </summary>
    private void OpenSingle(string name, Func<string> title, Func<SettingsService, Window> create, double width, double height)
    {
        var service = LoadSettings();
        s_singleWindow = new Mutex(initiallyOwned: true, @"Local\SnapTools." + name, out bool created);
        if (!created)
        {
            // Con la clase: una carpeta "SnapTools" abierta en el Explorador puede tener el mismo título.
            if (User32.FindWindowW(UiProcess.WindowClass, title()) is var existing and not 0) WindowActivation.BringToFront(existing);
            Exit();
            return;
        }

        var window = create(service);
        window.Closed += (_, _) =>
        {
            service.Dispose();
            s_singleWindow.ReleaseMutex();
            Exit();
        };
        var monitor = Monitors.AtCursor();
        var (x, y, w, h) = WindowPlacement.Center(monitor.WorkArea, width * monitor.Scale, height * monitor.Scale);
        window.AppWindow.MoveAndResize(new RectInt32(x, y, w, h));
        Show(window);
        Log.Info($"Ventana {name} abierta en {PerfTimer.FromTimestamp(Program.StartTimestamp).ElapsedMs:F0} ms");
    }

    /// <summary>Lee la configuración y fija el idioma. Los cambios externos llegan al hilo de la UI.</summary>
    private static SettingsService LoadSettings()
    {
        var ui = DispatcherQueue.GetForCurrentThread();
        var service = new SettingsService(AppPaths.SettingsFile, action => ui.TryEnqueue(() => action()));
        Strings.SetLanguage(service.Load().Language);
        return service;
    }

    private static void Show(Window window)
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
        AppIcon.SetOn(hwnd);
        window.Activate();
        User32.SetForegroundWindow(hwnd);
    }

    /// <summary>
    /// Abre un archivo en el editor: proyecto .snapt (anotaciones editables), una captura
    /// del historial (con sus metadatos) o cualquier imagen.
    /// </summary>
    private async Task OpenFileAsync(string path)
    {
        var timer = PerfTimer.Start();
        LoadSettings().Dispose(); // el idioma: el texto de un error se escribe al producirse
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
            ShowOpenFailed(ex.Message);
            return;
        }
        Log.Info($"Archivo abierto ({document.BaseImage.Width}×{document.BaseImage.Height}) en {timer.ElapsedMs:F0} ms");
        OpenWindow(document, isProject: ProjectFile.IsProject(path), isRecovered: RecoveryStore.IsClaimed(path));
    }

    private void ShowOpenFailed(string message)
    {
        User32.MessageBoxW(0, Strings.OpenFailed(message), "SnapTools", 0x10 /* MB_ICONERROR */);
        Exit();
    }

    /// <summary>Si la imagen es del historial, recupera la app y el título de su JSON (para {app}, {titulo_ventana}).</summary>
    private static CaptureInfo? HistoryInfo(string path)
    {
        var store = HistoryStore.Default;
        if (!string.Equals(Path.GetDirectoryName(path), Path.GetFullPath(store.Folder), StringComparison.OrdinalIgnoreCase)) return null;
        return store.TryGet(Path.GetFileNameWithoutExtension(path))?.ToCaptureInfo();
    }

    private async Task RunEditorAsync()
    {
        var pipe = GetArg(UiProcess.Pipe);
        if (pipe is null)
        {
            Log.Warn("Proceso de UI sin --pipe: nada que abrir.");
            Exit();
            return;
        }

        var ready = PerfTimer.FromTimestamp(Program.StartTimestamp).ElapsedMs;
        Log.Info($"Proceso de UI listo en {ready:F0} ms; esperando la imagen.");
        // Crear el dispositivo de la GPU tarda: se adelanta mientras se elige la captura. Si falla, ya lo dirá OpenWindow.
        var device = Task.Run(() =>
        {
            try { return RenderDevice.Shared; }
            catch (Exception ex)
            {
                Log.Warn($"No se pudo preparar la GPU: {ex.Message}");
                return null;
            }
        });
        var received = await ImageChannel.ReceiveAsync(pipe, TimeSpan.FromMinutes(30));
        if (received is not { } r)
        {
            Exit(); // captura cancelada o residente cerrado
            return;
        }
        OpenWindow(new EditorDocument(r.Image, r.Info));
        GC.KeepAlive(await device); // Win2D lo suelta si nadie lo usa: ahora ya lo usa el lienzo
    }

    private void OpenWindow(EditorDocument document, bool isProject = false, bool isRecovered = false)
    {
        var timer = PerfTimer.Start();
        var settings = LoadSettings();
        var image = document.BaseImage;
        if (!RenderDevice.Fits(image.Width, image.Height))
        {
            settings.Dispose();
            Log.Warn($"La imagen no cabe en la GPU: {image.Width}×{image.Height}");
            ShowOpenFailed(Strings.ImageTooLarge(image.Width, image.Height));
            return;
        }
        var host = new EditorHost(settings);
        var window = new EditorWindow(document, host, isProject, isRecovered);
        window.FirstDraw += () => Log.Info($"Editor: imagen visible {timer.ElapsedMs:F0} ms después de recibirla");
        window.Closed += (_, _) =>
        {
            host.Dispose();
            Exit();
        };

        var monitor = Monitors.AtCursor();
        window.PlaceOnMonitor(monitor.WorkArea, monitor.Scale);
        Show(window);
    }

    private string? GetArg(string name)
    {
        int i = Array.IndexOf(_args, name);
        return i >= 0 && i + 1 < _args.Length ? _args[i + 1] : null;
    }
}
