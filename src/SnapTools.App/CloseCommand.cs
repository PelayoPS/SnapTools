using System.ComponentModel;
using System.Diagnostics;
using SnapTools.Capture;
using SnapTools.Interop;
using SnapTools.Services.Ipc;
using SnapTools.Services.Storage;

namespace SnapTools.App;

/// <summary>
/// <c>--close-all</c>: cierra SnapTools para que el instalador pueda cambiar o quitar sus archivos. Las ventanas se
/// cierran como si lo hiciera el usuario, así que el editor pregunta por los cambios sin guardar. Nada se cierra a la fuerza.
/// </summary>
internal static class CloseCommand
{
    public const string Command = "--close-all";

    /// <summary>Lo que se espera a una ventana que no está preguntando nada: puede estar guardando.</summary>
    private static readonly TimeSpan s_windowTimeout = TimeSpan.FromSeconds(6), s_processTimeout = TimeSpan.FromSeconds(10);

    /// <summary>0 si ya no queda nada abierto; 1 si el usuario ha cancelado o algo no se ha cerrado. Lo lee packaging/installer.iss.</summary>
    public static int Run()
    {
        if (!CloseWindows()) return 1; // el residente se queda: todo sigue como estaba
        // También el de otra copia, como la portable: solo puede haber uno y recibiría las órdenes de la instalada.
        // Sin esperar aquí: si está colgado, la orden no termina de enviarse nunca.
        _ = Task.Run(() => SingleInstance.SendToPrimary([UiProcess.Exit]));

        var clock = Stopwatch.StartNew();
        while (SingleInstance.IsRunning || Others().Count > 0)
        {
            if (clock.Elapsed > s_processTimeout) return 1;
            Thread.Sleep(100);
        }
        return 0;
    }

    private static bool CloseWindows()
    {
        var asked = new HashSet<nint>();
        var asking = new HashSet<nint>();
        var clock = Stopwatch.StartNew();
        while (true)
        {
            var windows = Others().Where(w => w != 0 && WindowEnumerator.GetClassName(w) == UiProcess.WindowClass).ToList();
            if (windows.Count == 0) return true;
            foreach (var window in windows)
            {
                if (!User32.IsWindowEnabled(window))
                {
                    // Tiene un diálogo abierto: se espera lo que haga falta a que el usuario conteste.
                    if (asking.Add(window)) WindowActivation.BringToFront(window);
                    clock.Restart();
                }
                else if (asked.Add(window))
                {
                    CloseRefusal.Clear(window);
                    User32.PostMessageW(window, WM.CLOSE, 0, 0);
                    clock.Restart();
                }
            }
            // Si el usuario ha cancelado en una, no hay más que esperar, salvo que otra siga preguntando.
            bool refused = windows.Any(w => asked.Contains(w) && CloseRefusal.IsSet(w)) && windows.All(User32.IsWindowEnabled);
            if (refused || clock.Elapsed > s_windowTimeout) return false;
            Thread.Sleep(100);
        }
    }

    /// <summary>La ventana principal (0 si no tiene) de cada proceso de esta misma copia, sin contar este.</summary>
    private static List<nint> Others()
    {
        var result = new List<nint>();
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(AppPaths.ExecutablePath)))
        {
            using (process)
            {
                try
                {
                    if (process.Id != Environment.ProcessId && string.Equals(process.MainModule?.FileName, AppPaths.ExecutablePath, StringComparison.OrdinalIgnoreCase))
                    {
                        result.Add(process.MainWindowHandle);
                    }
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
                {
                    // Ya se ha cerrado, o es de otro usuario.
                }
            }
        }
        return result;
    }
}
