using Microsoft.UI.Xaml;
using SnapTools.Capture;
using SnapTools.Core.Diagnostics;
using SnapTools.Interop;
using SnapTools.Overlay;
using SnapTools.Services.Hotkeys;
using SnapTools.Services.Tray;

namespace SnapTools.App;

public partial class App : Application
{
    private const int HotkeyRegion = 1;

    private readonly string[] _args;
    private HotkeyService? _hotkeys;
    private TrayIcon? _tray;
    private SelectionOverlay? _overlay;

    public App(string[] args)
    {
        _args = args;
        InitializeComponent();
        UnhandledException += (_, e) => Log.Error("Excepción no controlada", e.Exception);
    }

    public static string DataDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SnapTools");

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        Log.Initialize(Path.Combine(DataDirectory, "logs"));
        // La app no termina al cerrar la última ventana: vive en la bandeja.
        DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
        Log.Info($"Arranque: WinUI listo en {PerfTimer.FromTimestamp(Program.StartTimestamp).ElapsedMs:F0} ms");

        if (_args.Length > 0 && _args[0].StartsWith("--spike", StringComparison.Ordinal))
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

        StartResident();
    }

    private void StartResident()
    {
        _overlay = new SelectionOverlay();
        _hotkeys = new HotkeyService();
        _hotkeys.HotkeyPressed += OnHotkey;
        _hotkeys.Register(HotkeyRegion, MOD.CONTROL | MOD.SHIFT, (uint)'S');

        _tray = new TrayIcon(User32.LoadIconW(0, 32512 /* IDI_APPLICATION */), "SnapTools")
        {
            MenuProvider = () =>
            [
                new TrayMenuItem("Capturar región\tCtrl+Shift+S", () => StartCapture(PerfTimer.Start())),
                TrayMenuItem.Separator,
                new TrayMenuItem("Salir", Shutdown),
            ],
        };
        _tray.Activated += () => StartCapture(PerfTimer.Start());
    }

    private void OnHotkey(int id, long timestamp)
    {
        if (id == HotkeyRegion) StartCapture(PerfTimer.FromTimestamp(timestamp));
    }

    private void StartCapture(PerfTimer sinceTrigger)
    {
        if (_overlay is null || _overlay.IsOpen) return;
        var snapshot = ScreenCapturer.CaptureAll();
        _overlay.Closed += Cleanup;
        _overlay.Show(snapshot, sinceTrigger);

        void Cleanup()
        {
            _overlay.Closed -= Cleanup;
            snapshot.Dispose();
        }
    }

    private void Shutdown()
    {
        _overlay?.Dispose();
        _hotkeys?.Dispose();
        _tray?.Dispose();
        Exit();
    }
}
