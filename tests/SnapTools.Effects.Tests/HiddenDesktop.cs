using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using SnapTools.Capture;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.Geometry;
using SnapTools.Core.Imaging;
using SnapTools.Interop;
using SnapTools.Overlay;

namespace SnapTools.Effects.Tests;

/// <summary>
/// Un escritorio de Windows aparte, que no se ve: las ventanas del overlay taparían la pantalla de quien
/// ejecuta los tests. Las clases que lo usan comparten colección para no abrir dos overlays a la vez.
/// </summary>
internal static partial class HiddenDesktop
{
    public const string Collection = "Escritorio aparte";

    public static void Run(Action test)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            var desktop = CreateDesktopW("SnapTools.Overlay.Tests", 0, 0, 0, 0x10000000 /* GENERIC_ALL */, 0);
            try
            {
                if (desktop == 0 || !SetThreadDesktop(desktop)) throw new System.ComponentModel.Win32Exception();
                test();
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }
            finally
            {
                CloseDesktop(desktop);
            }
        });
        thread.Start();
        thread.Join();
        failure?.Throw();
    }

    [LibraryImport("user32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateDesktopW(string name, nint device, nint mode, uint flags, uint access, nint security);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetThreadDesktop(nint desktop);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseDesktop(nint desktop);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint FindWindowExW(nint parent, nint after, string className, string? title);
}

/// <summary>El overlay abierto sobre monitores simulados, en blanco, y con un ratón que mueve el test.</summary>
internal sealed class OverlayStage : IDisposable
{
    private PixelPoint _mouse;

    public OverlayStage(OverlayOptions options, PixelPoint mouse, WindowInfo[] windows, params (PixelRect Bounds, uint Dpi)[] monitors)
    {
        _mouse = mouse;
        var captures = monitors.Select((m, i) =>
        {
            var white = new PixelBuffer(m.Bounds.Width, m.Bounds.Height);
            white.Data.AsSpan().Fill(255);
            return new MonitorCapture(new MonitorInfo(i + 1, "simulado", m.Bounds, m.Bounds, IsPrimary: i == 0, m.Dpi), DibBitmap.FromPixelBuffer(white));
        }).ToList();
        Snapshot = new ScreenSnapshot(captures, windows);
        Overlay = new SelectionOverlay { CursorPosition = () => _mouse };
        Overlay.Completed += r => Result = r;
        Overlay.Show(Snapshot, options, PerfTimer.Start());
    }

    public ScreenSnapshot Snapshot { get; }

    public SelectionOverlay Overlay { get; }

    /// <summary>Con qué ha terminado, o null si sigue abierto.</summary>
    public OverlayResult? Result { get; private set; }

    /// <summary>Las ventanas del overlay, en el orden de los monitores.</summary>
    public static IReadOnlyList<nint> Windows
    {
        get
        {
            var windows = new List<nint>();
            for (nint w = 0; (w = HiddenDesktop.FindWindowExW(0, w, "SnapTools.Overlay", null)) != 0;) windows.Add(w);
            return windows.OrderBy(w => User32.GetWindowRect(w, out var r) ? r.Left : 0).ToList();
        }
    }

    public static nint Window => Windows[0];

    public void MoveTo(PixelPoint p)
    {
        _mouse = p;
        User32.SendMessageW(Window, WM.MOUSEMOVE, 0, 0);
    }

    public void Press() => User32.SendMessageW(Window, WM.LBUTTONDOWN, 0, 0);

    public void Release() => User32.SendMessageW(Window, WM.LBUTTONUP, 0, 0);

    public void Click(PixelPoint p)
    {
        MoveTo(p);
        Press();
        Release();
    }

    /// <summary>Centro de un botón de la barra de modos.</summary>
    public PixelPoint ButtonOf(ModeCommand command)
    {
        int index = Overlay.ModeButtons.ToList().FindIndex(b => b.Command == command);
        return Overlay.ModeBar().ButtonRect(index).Center;
    }

    public void Dispose()
    {
        Overlay.Dispose();
        Snapshot.Dispose();
    }
}
