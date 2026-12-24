using System.Diagnostics;
using SnapTools.Core.Diagnostics;
using SnapTools.Interop;
using SnapTools.Services.Storage;

namespace SnapTools.App;

/// <summary>
/// Lanza otro proceso de SnapTools y le cede el primer plano. Cada ventana de WinUI vive en su
/// propio proceso (ADR-011): si una falla, las demás siguen.
/// </summary>
internal static class UiProcess
{
    public const string Settings = "--settings", History = "--history", Open = "--open", Welcome = "--welcome";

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
