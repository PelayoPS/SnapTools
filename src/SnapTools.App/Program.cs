using System.Diagnostics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using SnapTools.App.Updates;

namespace SnapTools.App;

/// <summary>
/// Punto de entrada. Un único ejecutable con dos papeles:
/// <list type="bullet">
/// <item>sin argumentos o con <c>--capture …</c>: proceso <b>residente</b> Win32 puro (bandeja, atajos, overlay);</item>
/// <item><c>--editor --pipe NOMBRE</c>: proceso de <b>UI</b> con WinUI 3, que recibe la imagen por la pipe;</item>
/// <item><c>--settings</c>: proceso de UI con la ventana de configuración (una sola instancia).</item>
/// <item><c>--history</c>: proceso de UI con el historial (una sola instancia).</item>
/// <item><c>--main</c>: proceso de UI con la ventana principal, la que se ve al abrir la app (una sola instancia).</item>
/// <item><c>--check-updates</c>: consulta en GitHub si hay una versión nueva, la escribe y termina.</item>
/// <item><c>--install-update VERSIÓN</c>: descarga el instalador de esa versión, comprueba su firma, lo abre y termina.</item>
/// <item><c>--close-all</c>: cierra todo lo que haya abierto de SnapTools y termina. Lo usa el instalador.</item>
/// <item><c>--welcome</c>: proceso de UI con la bienvenida del primer arranque.</item>
/// <item><c>--open RUTA</c> o una ruta suelta ("Abrir con"): proceso de UI con el editor y esa imagen o proyecto.</item>
/// </list>
/// </summary>
public static class Program
{
    /// <summary>Marca de tiempo del arranque del proceso, para medir tiempos de inicio.</summary>
    public static long StartTimestamp { get; private set; }

    [STAThread]
    private static int Main(string[] args)
    {
        StartTimestamp = Stopwatch.GetTimestamp();
#if SPIKE
        if (args is ["--spike-win32", ..]) return Spike.Win32MemorySpike.Run(args);
#endif

        // "Abrir con" del Explorador pasa la ruta sin más: se trata como --open.
        if (args is [var single] && !single.StartsWith("--", StringComparison.Ordinal) && File.Exists(single)) args = [UiProcess.Open, single];

        bool uiProcess = args.Length > 0 && args[0] is UiProcess.Editor or UiProcess.Settings or UiProcess.History or UiProcess.Welcome or UiProcess.Main or UiProcess.Open;
#if SPIKE
        uiProcess |= args is ["--spike", ..];
#endif
        if (args is [UpdateCheck.Command]) return UpdateCheck.Run();
        if (args is [UpdateInstall.Command, var version]) return UpdateInstall.Run(version);
        if (args is [CloseCommand.Command]) return CloseCommand.Run();
        if (!uiProcess) return Resident.ResidentApp.Run(args);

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
