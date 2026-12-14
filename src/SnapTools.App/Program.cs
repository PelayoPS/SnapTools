using System.Diagnostics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace SnapTools.App;

/// <summary>
/// Punto de entrada propio (DISABLE_XAML_GENERATED_MAIN). Inicia WinUI sin crear ninguna
/// ventana: la app vive en la bandeja y el editor se crea bajo demanda.
/// </summary>
public static class Program
{
    /// <summary>Marca de tiempo del arranque del proceso, para medir tiempos de inicio.</summary>
    public static long StartTimestamp { get; private set; }

    [STAThread]
    private static int Main(string[] args)
    {
        StartTimestamp = Stopwatch.GetTimestamp();
        if (args is ["--spike-win32", ..]) return Spike.Win32MemorySpike.Run(args);
        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(initParams =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            _ = new App(args);
        });
        return 0;
    }
}
