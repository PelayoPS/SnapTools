using SnapTools.Core.Diagnostics;
using SnapTools.Core.Localization;
using SnapTools.Overlay;
using SnapTools.Services.Settings;

namespace SnapTools.App.Updates;

/// <summary>Busca versiones nuevas una vez por semana, si no se ha desactivado, avisa una vez de cada una y las instala si se le pide.</summary>
internal sealed class UpdateScheduler(SettingsService settings, Action<Action> post) : IDisposable
{
    private static readonly TimeSpan s_period = TimeSpan.FromDays(7);

    private readonly CancellationTokenSource _stop = new();

    /// <summary>Versión nueva que ya se conoce, o null.</summary>
    public string? Available => UpdateCheck.IsNewer(settings.Current.AvailableUpdate) ? settings.Current.AvailableUpdate : null;

    /// <summary>
    /// La primera consulta espera unos minutos: da tiempo a desactivarla en la bienvenida y no compite con el
    /// arranque de Windows. Después se mira cada pocas horas si ya toca; sin conexión se reintenta entonces.
    /// </summary>
    public void Start()
    {
        if (UpdateCheck.IsAvailable) _ = RunAsync(UpdateCheck.IsTest ? TimeSpan.FromSeconds(1) : TimeSpan.FromMinutes(5));
    }

    private async Task RunAsync(TimeSpan delay)
    {
        try
        {
            while (true)
            {
                await Task.Delay(delay, _stop.Token).ConfigureAwait(false);
                delay = TimeSpan.FromHours(6);
                if (!IsDue(settings.Current.CheckForUpdates, settings.Current.LastUpdateCheck, DateTime.UtcNow)) continue;
                if (await UpdateCheck.FindAsync().ConfigureAwait(false) is { } version) post(() => OnChecked(version));
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static bool IsDue(bool enabled, DateTime? last, DateTime now) =>
        enabled && (last is not { } time || now - time >= s_period || time > now); // una fecha futura es un reloj mal puesto

    private void OnChecked(string version)
    {
        if (_stop.IsCancellationRequested) return;
        bool isNews = version.Length > 0 && version != settings.Current.AvailableUpdate;
        settings.Update(s =>
        {
            s.LastUpdateCheck = DateTime.UtcNow;
            s.AvailableUpdate = version.Length > 0 ? version : null;
        });
        if (!isNews) return;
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
