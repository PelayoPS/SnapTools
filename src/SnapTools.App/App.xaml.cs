using Microsoft.UI.Xaml;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.Imaging;
using SnapTools.Editor;
using SnapTools.Interop;
using Microsoft.UI.Dispatching;
using SnapTools.Capture;
using SnapTools.Core.Document;
using SnapTools.Core.Localization;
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

        try
        {
            await RunEditorAsync();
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
        OpenWindow(r.Image, r.Info);
    }

    private void OpenWindow(PixelBuffer image, CaptureInfo info)
    {
        var timer = PerfTimer.Start();
        var host = new EditorHost(new SettingsService(AppPaths.SettingsFile, action => DispatcherQueue.GetForCurrentThread().TryEnqueue(() => action())));
        Strings.SetLanguage(host.Settings.Language);
        var window = new EditorWindow(new EditorDocument(image, info), host);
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
