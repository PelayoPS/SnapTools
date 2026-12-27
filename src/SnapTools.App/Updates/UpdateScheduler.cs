using SnapTools.Core.Diagnostics;
using SnapTools.Core.Localization;
using SnapTools.Core.Updates;
using SnapTools.Overlay;
using SnapTools.Services.Settings;

namespace SnapTools.App.Updates;

/// <summary>Busca versiones nuevas al arrancar y una vez al día como mucho, si no se ha desactivado, avisa una vez de cada una y las instala si se le pide.</summary>
internal sealed class UpdateScheduler(SettingsService settings, Action<Action> post) : IDisposable
{
    /// <summary>Cada cuánto se mira si toca buscar. Solo compara fechas: cuándo toca lo decide <see cref="UpdateSchedule"/>.</summary>
    private static readonly TimeSpan s_pollInterval = TimeSpan.FromMinutes(15);

    private readonly CancellationTokenSource _stop = new();

    /// <summary>Versión nueva que ya se conoce, o null.</summary>
    public string? Available => UpdateCheck.Available(settings.Current);

    /// <summary>Mira si toca buscar cuando pase <paramref name="delay"/>, para no retrasar el arranque, y luego cada cierto tiempo.</summary>
    public void Start(TimeSpan delay)
    {
        if (UpdateCheck.IsAvailable) _ = RunAsync(UpdateCheck.IsTest ? TimeSpan.FromSeconds(1) : delay);
    }

    private async Task RunAsync(TimeSpan delay)
    {
        try
        {
            while (true)
            {
                await Task.Delay(delay, _stop.Token).ConfigureAwait(false);
                delay = s_pollInterval;
                if (!UpdateSchedule.IsDue(settings.Current, DateTime.UtcNow)) continue;
                var version = await UpdateCheck.FindAsync().ConfigureAwait(false);
                post(() => OnChecked(version));
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void OnChecked(string? version)
    {
        if (_stop.IsCancellationRequested) return;
        var known = settings.Current.AvailableUpdate;
        settings.TryUpdate(s => UpdateCheck.Record(s, version), "Actualizaciones");
        if (string.IsNullOrEmpty(version) || version == known) return;
        Log.Info($"Versión nueva disponible: {version}");
        var view = new ActionToast.Action(Strings.UpdateView, () => UpdateCheck.OpenReleasePage(version), Primary: !UpdateInstall.IsAvailable);
        if (UpdateInstall.IsAvailable) ActionToast.Show(Strings.UpdateTitle(version), Strings.UpdateRestarts, null, [new(Strings.UpdateInstall, () => Install(version), Primary: true), view], lifetimeMs: 15_000);
        else ActionToast.Show(Strings.UpdateTitle(version), Strings.UpdateText, null, [view], lifetimeMs: 15_000);
    }

    private bool _installing;

    /// <summary>Descarga y abre el instalador, que cerrará este proceso. Solo desde el hilo principal.</summary>
    public async void Install(string version)
    {
        if (_installing) return;
        _installing = true;
        ActionToast.Show(Strings.UpdateDownloading(version), Strings.UpdateRestarts, null, [], lifetimeMs: 0);
        var result = await UpdateInstall.StartAsync(version);
        _installing = false;
        if (_stop.IsCancellationRequested) return;
        if (result == UpdateResult.Started) ActionToast.CloseCurrent();
        else ActionToast.Show(Strings.UpdateNotInstalled, UpdateError(result), null, [new(Strings.UpdateView, () => UpdateCheck.OpenReleasePage(version), Primary: true)], lifetimeMs: 15_000);
    }

    public static string UpdateError(UpdateResult result) => result == UpdateResult.Untrusted ? Strings.UpdateUntrusted : Strings.UpdateDownloadFailed;

    public void Dispose() => _stop.Cancel();
}
