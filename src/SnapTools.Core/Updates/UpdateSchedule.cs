using SnapTools.Core.Settings;

namespace SnapTools.Core.Updates;

/// <summary>Cuándo toca buscar versiones nuevas. Depende solo de lo guardado: abrir SnapTools muchas veces no busca más.</summary>
public static class UpdateSchedule
{
    /// <summary>Lo que se espera tras una búsqueda con respuesta y tras una que ha fallado (sin conexión, por ejemplo).</summary>
    public static readonly TimeSpan Period = TimeSpan.FromDays(1), RetryPeriod = TimeSpan.FromHours(1);

    /// <summary>Lo que se espera al arrancar antes de mirar si toca.</summary>
    /// <param name="isFirstRun">Da tiempo a desactivar la búsqueda en la bienvenida.</param>
    /// <param name="atSignIn">Lo ha abierto Windows: el equipo está ocupado y puede que aún no haya red.</param>
    public static TimeSpan StartupDelay(bool isFirstRun, bool atSignIn) =>
        isFirstRun ? TimeSpan.FromMinutes(5) : atSignIn ? TimeSpan.FromMinutes(2) : TimeSpan.FromSeconds(10);

    /// <param name="now">La hora actual (UTC).</param>
    public static bool IsDue(AppSettings settings, DateTime now) =>
        settings.CheckForUpdates && HasPassed(Period, settings.LastUpdateCheck, now) && HasPassed(RetryPeriod, settings.LastUpdateFailure, now);

    private static bool HasPassed(TimeSpan period, DateTime? last, DateTime now) =>
        last is not { } time || now - time >= period || time > now; // una fecha futura es un reloj mal puesto
}
