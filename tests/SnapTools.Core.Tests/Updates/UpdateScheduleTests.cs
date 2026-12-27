using Shouldly;
using SnapTools.Core.Settings;
using SnapTools.Core.Updates;

namespace SnapTools.Core.Tests.Updates;

public sealed class UpdateScheduleTests
{
    private static readonly DateTime s_now = new(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>Minutos desde la última búsqueda con respuesta y desde la última que falló. Negativos: el reloj estaba adelantado.</summary>
    [Theory]
    [InlineData(null, null, true)] // nunca se ha buscado
    [InlineData(1, null, false)]
    [InlineData((24 * 60) - 1, null, false)]
    [InlineData(24 * 60, null, true)]
    [InlineData(null, 59, false)] // sin conexión: abrir SnapTools otra vez no lo reintenta
    [InlineData(null, 60, true)]
    [InlineData(48 * 60, 59, false)]
    [InlineData(48 * 60, 60, true)]
    [InlineData(60, 120, false)] // falló, pero después se consiguió
    [InlineData(-60, null, true)]
    [InlineData(null, -60, true)]
    public void Looks_once_a_day_and_retries_after_an_hour(int? sinceCheck, int? sinceFailure, bool expected)
    {
        var settings = new AppSettings { LastUpdateCheck = Ago(sinceCheck), LastUpdateFailure = Ago(sinceFailure) };
        UpdateSchedule.IsDue(settings, s_now).ShouldBe(expected);

        settings.CheckForUpdates = false;
        UpdateSchedule.IsDue(settings, s_now).ShouldBeFalse("está desactivado");
    }

    [Theory]
    [InlineData(false, false, 10)] // lo abre el usuario
    [InlineData(false, true, 2 * 60)] // lo abre Windows
    [InlineData(true, false, 5 * 60)]
    [InlineData(true, true, 5 * 60)]
    public void Waits_longer_at_sign_in_and_on_the_first_run(bool isFirstRun, bool atSignIn, int seconds) =>
        UpdateSchedule.StartupDelay(isFirstRun, atSignIn).ShouldBe(TimeSpan.FromSeconds(seconds));

    private static DateTime? Ago(int? minutes) => minutes is { } value ? s_now.AddMinutes(-value) : null;
}
