using System.Runtime.InteropServices;
using SnapTools.Core.Diagnostics;

namespace SnapTools.Interop;

/// <summary>
/// Accesibilidad de las ventanas pintadas a mano (NFR-09): mensajes para el lector de pantalla y
/// colores de contraste alto. El residente no carga WinUI, así que habla con Windows directamente.
/// </summary>
public static unsafe partial class Accessibility
{
    private const uint SPI_GETSCREENREADER = 0x0046, SPI_GETHIGHCONTRAST = 0x0042;
    private const uint HCF_HIGHCONTRASTON = 0x1;
    private const int NotificationKind_ActionCompleted = 2, NotificationProcessing_ImportantMostRecent = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct HIGHCONTRASTW
    {
        public uint cbSize;
        public uint dwFlags;
        public char* lpszDefaultScheme;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SystemParametersInfoW(uint action, uint param, void* value, uint flags);

    [LibraryImport("user32.dll")]
    private static partial uint GetSysColor(int index);

    [LibraryImport("UIAutomationCore.dll")]
    private static partial int UiaHostProviderFromHwnd(nint hwnd, out nint provider);

    [LibraryImport("UIAutomationCore.dll")]
    private static partial int UiaRaiseNotificationEvent(nint provider, int kind, int processing, nint displayString, nint activityId);

    /// <summary>Hay un lector de pantalla en marcha (Narrador, NVDA, JAWS…).</summary>
    public static bool ScreenReaderActive
    {
        get
        {
            int active = 0;
            return SystemParametersInfoW(SPI_GETSCREENREADER, 0, &active, 0) && active != 0;
        }
    }

    /// <summary>El usuario tiene activado un tema de contraste de Windows.</summary>
    public static bool HighContrast
    {
        get
        {
            var info = new HIGHCONTRASTW { cbSize = (uint)sizeof(HIGHCONTRASTW) };
            return SystemParametersInfoW(SPI_GETHIGHCONTRAST, info.cbSize, &info, 0) && (info.dwFlags & HCF_HIGHCONTRASTON) != 0;
        }
    }

    /// <summary>Color del sistema (COLOR_*) como COLORREF.</summary>
    public static uint SystemColor(int index) => GetSysColor(index);

    /// <summary>
    /// Hace que el lector de pantalla lea <paramref name="text"/> sin mover el foco. Un mensaje nuevo
    /// sustituye al anterior si aún no se ha leído. No hace nada (ni carga UI Automation) si no hay lector.
    /// </summary>
    public static void Announce(nint hwnd, string text)
    {
        if (hwnd == 0 || !ScreenReaderActive) return;
        nint provider = 0, message = 0, activity = 0;
        try
        {
            if (UiaHostProviderFromHwnd(hwnd, out provider) != 0 || provider == 0) return;
            message = Marshal.StringToBSTR(text);
            activity = Marshal.StringToBSTR("SnapTools");
            UiaRaiseNotificationEvent(provider, NotificationKind_ActionCompleted, NotificationProcessing_ImportantMostRecent, message, activity);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            Log.Debug($"Accesibilidad: sin notificaciones de UI Automation ({ex.GetType().Name})");
        }
        finally
        {
            if (message != 0) Marshal.FreeBSTR(message);
            if (activity != 0) Marshal.FreeBSTR(activity);
            if (provider != 0) Marshal.Release(provider);
        }
    }
}
