using SnapTools.Core.Diagnostics;
using SnapTools.Interop;
using SnapTools.Overlay;
using SnapTools.Capture;
using SnapTools.Services.Hotkeys;
using SnapTools.Services.Tray;

namespace SnapTools.App.Spike;

/// <summary>
/// T0.7 caso (a): memoria con solo bandeja + atajos + overlay en Win32 puro, sin inicializar WinUI.
/// Uso: SnapTools.exe --spike-win32 --out informe.txt
/// </summary>
internal static class Win32MemorySpike
{
    public static int Run(string[] args)
    {
        int i = Array.IndexOf(args, "--out");
        string outPath = i >= 0 && i + 1 < args.Length ? args[i + 1] : "spike-win32.txt";

        using var hotkeys = new HotkeyService();
        hotkeys.Register(1, MOD.CONTROL | MOD.SHIFT, (uint)'S');
        using var tray = new TrayIcon(User32.LoadIconW(0, 32512), "SnapTools (spike)");
        using var timerWindow = new TimerWindow();
        var lines = new List<string>();

        int step = 0;
        timerWindow.Tick += () =>
        {
            step++;
            if (step == 1)
            {
                var m = ProcessMemory.GetCurrent();
                lines.Add($"Reposo Win32 (bandeja + atajos): privada {m.PrivateMb:F1} MB, working set {m.WorkingSetMb:F1} MB");
                // Un ciclo de overlay para medir lo que queda retenido después.
                var overlay = new SelectionOverlay();
                var t = PerfTimer.Start();
                var snap = ScreenCapturer.CaptureAll();
                overlay.Show(snap, new OverlayOptions(), t);
                lines.Add($"Overlay en {t.ElapsedMs:F1} ms");
                overlay.Close();
                snap.Dispose();
            }
            else if (step == 2)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                var m = ProcessMemory.GetCurrent();
                lines.Add($"Tras un overlay: privada {m.PrivateMb:F1} MB, working set {m.WorkingSetMb:F1} MB");
                File.WriteAllLines(outPath, lines);
                User32.PostQuitMessage(0);
            }
        };
        timerWindow.Start(3000);

        while (User32.GetMessageW(out var msg, 0, 0, 0) > 0)
        {
            User32.TranslateMessage(msg);
            User32.DispatchMessageW(msg);
        }
        return 0;
    }

    private sealed class TimerWindow : NativeWindow
    {
        public event Action? Tick;
        public TimerWindow() => CreateHandle("SnapTools.SpikeTimer", 0, 0, 0, 0, 0, 0, HWND_.MESSAGE, cursorId: 0);
        public void Start(uint ms) => User32.SetTimer(Handle, 1, ms, 0);
        protected override nint WndProc(uint msg, nint wParam, nint lParam, ref bool handled)
        {
            if (msg == WM.TIMER) { Tick?.Invoke(); handled = true; }
            return 0;
        }
    }
}
