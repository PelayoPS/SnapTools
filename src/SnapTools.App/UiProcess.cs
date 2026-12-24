using System.Diagnostics;
using SnapTools.Core.Diagnostics;
using SnapTools.Interop;
using SnapTools.Services.Ipc;
using SnapTools.Services.Storage;

namespace SnapTools.App;

/// <summary>
/// Habla con los demás procesos de SnapTools y les cede el primer plano. Cada ventana de WinUI vive en su
/// propio proceso (ADR-011): si una falla, las demás siguen.
/// </summary>
internal static class UiProcess
{
    public const string Settings = "--settings", History = "--history", Open = "--open", Welcome = "--welcome", Main = "--main";

    /// <summary>Órdenes para el residente que solo usan el editor y la ventana principal.</summary>
    public const string Pin = "--pin", NewCapture = "--new-capture", MainCapture = "--main-capture", MainClosed = "--main-closed";

    /// <summary>Da una orden al residente. Si no hay ninguno en marcha, arranca uno: la cumple y se queda en la bandeja.</summary>
    public static void SendToResident(params string[] args)
    {
        User32.AllowSetForegroundWindow(ASFW.ANY);
        if (!SingleInstance.SendToPrimary(args)) Start(args);
    }

    public static void Start(params string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo(AppPaths.ExecutablePath) { UseShellExecute = false };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var process = Process.Start(psi);
            if (process is not null) User32.AllowSetForegroundWindow((uint)process.Id);
        }
        catch (Exception ex)
        {
            Log.Error($"No se pudo abrir {args.FirstOrDefault()}", ex);
        }
    }
}
