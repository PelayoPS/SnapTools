using System.Diagnostics;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.Imaging;
using SnapTools.Core.Localization;
using SnapTools.Interop;
using SnapTools.Services.Ipc;
using SnapTools.Services.Storage;

namespace SnapTools.App.Resident;

/// <summary>
/// Lanzamiento especulativo del proceso de UI: se arranca mientras el usuario selecciona
/// la región, para que al confirmar el editor ya esté caliente. Si se cancela, el proceso se cierra.
/// </summary>
internal sealed class EditorLauncher : IDisposable
{
    private sealed record Pending(ImageChannel.Server Server, Process Process);

    private Pending? _pending;

    public void Prepare()
    {
        if (_pending is { } p && !p.Process.HasExited) return;
        CancelPending();

        var pipeName = ImageChannel.NewPipeName();
        var server = new ImageChannel.Server(pipeName);
        var psi = new ProcessStartInfo(AppPaths.ExecutablePath) { UseShellExecute = false };
        psi.ArgumentList.Add(UiProcess.Editor);
        psi.ArgumentList.Add(UiProcess.Pipe);
        psi.ArgumentList.Add(pipeName);
        try
        {
            _pending = new Pending(server, Process.Start(psi) ?? throw new InvalidOperationException(Strings.EditorProcessFailed));
        }
        catch
        {
            server.Dispose();
            throw;
        }
        Log.Debug($"Proceso del editor preparado (pid {_pending.Process.Id})");
    }

    public async Task OpenAsync(PixelBuffer image, CaptureInfo info)
    {
        Prepare();
        var p = _pending!;
        _pending = null;
        // El residente tiene el foco (overlay): cede el derecho a ponerse en primer plano.
        User32.AllowSetForegroundWindow((uint)p.Process.Id);
        try
        {
            await p.Server.SendImageAsync(image, info, TimeSpan.FromSeconds(20));
        }
        finally
        {
            p.Server.Dispose();
            p.Process.Dispose();
        }
    }

    public void CancelPending()
    {
        if (_pending is not { } p) return;
        _pending = null;
        p.Server.Cancel();
        p.Process.Dispose();
    }

    public void Dispose() => CancelPending();
}
