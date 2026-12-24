namespace SnapTools.Interop;

/// <summary>Quitar de en medio y traer al frente ventanas principales.</summary>
public static unsafe class WindowActivation
{
    /// <summary>
    /// Minimiza una ventana de este proceso sin animación y espera a que deje de verse. Es para capturar la
    /// pantalla justo después: con la animación, la ventana saldría encogiéndose hacia la barra de tareas.
    /// </summary>
    public static void MinimizeNow(nint hwnd)
    {
        SetTransitions(hwnd, enabled: false);
        User32.ShowWindow(hwnd, SW.MINIMIZE);
        Dwmapi.DwmFlush();
        SetTransitions(hwnd, enabled: true);
    }

    private static void SetTransitions(nint hwnd, bool enabled)
    {
        int disabled = enabled ? 0 : 1;
        Dwmapi.DwmSetWindowAttribute(hwnd, DWMWA.TRANSITIONS_FORCEDISABLED, &disabled, sizeof(int));
    }

    /// <summary>Pone delante una ventana, también de otro proceso. Si estaba minimizada, vuelve como estaba.</summary>
    public static void BringToFront(nint hwnd)
    {
        if (User32.IsIconic(hwnd)) User32.ShowWindow(hwnd, SW.RESTORE); // sin mirarlo antes, quitaría el maximizado
        User32.SetForegroundWindow(hwnd);
    }
}
