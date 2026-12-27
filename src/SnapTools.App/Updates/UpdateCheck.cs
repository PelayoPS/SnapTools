using System.Diagnostics;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.Settings;
using SnapTools.Core.Updates;
using SnapTools.Interop;
using SnapTools.Services.Storage;

namespace SnapTools.App.Updates;

/// <summary>
/// Busca versiones nuevas en GitHub. Lo hace un proceso aparte (<c>--check-updates</c>) que dura lo que la
/// consulta: el residente nunca se conecta. No envía nada: pide la lista pública de versiones.
/// </summary>
internal static class UpdateCheck
{
    public const string Command = "--check-updates";

    /// <summary>Solo para las pruebas: otra dirección de la que leer la lista, siempre en este equipo.</summary>
    private const string TestFeedVariable = "SNAPTOOLS_UPDATE_FEED";

    /// <summary>"usuario/repositorio", que pone packaging/build.ps1 al publicar. Sin él no se busca nada.</summary>
    private static readonly string? s_repository = AppInfo.Metadata("UpdateRepository");

    private static readonly Uri? s_testFeed =
        Uri.TryCreate(Environment.GetEnvironmentVariable(TestFeedVariable), UriKind.Absolute, out var uri) && uri.IsLoopback ? uri : null;

    public static bool IsAvailable => Feed is not null && Current is not null;

    public static bool IsTest => s_testFeed is not null;

    private static Uri? Feed => s_testFeed ?? (s_repository is null ? null : new Uri($"https://api.github.com/repos/{s_repository}/releases?per_page=30"));

    private static ReleaseVersion? Current { get; } = ReleaseVersion.Parse(AppInfo.Version);

    /// <summary>Si <paramref name="version"/> es más nueva que esta. Lo guardado puede ser de antes de actualizar.</summary>
    public static bool IsNewer(string? version) => Current is not null && ReleaseVersion.Parse(version) is { } other && other.CompareTo(Current) > 0;

    /// <summary>Versión nueva que ya se conoce, o null.</summary>
    public static string? Available(AppSettings settings) => IsNewer(settings.AvailableUpdate) ? settings.AvailableUpdate : null;

    /// <summary>Anota lo que ha devuelto <see cref="FindAsync"/>.</summary>
    public static void Record(AppSettings settings, string? version)
    {
        if (version is null)
        {
            settings.LastUpdateFailure = DateTime.UtcNow;
            return;
        }
        settings.LastUpdateCheck = DateTime.UtcNow;
        settings.AvailableUpdate = version.Length > 0 ? version : null;
    }

    public static void OpenReleasePage(string version)
    {
        if (s_repository is null || ReleaseVersion.Parse(version) is not { } parsed) return;
        ShellDialogs.Open($"https://github.com/{s_repository}/releases/tag/v{parsed}");
    }

    /// <summary>Dirección de un archivo publicado con esa versión.</summary>
    public static Uri DownloadUri(ReleaseVersion version, string name) => s_testFeed is not null
        ? new Uri(s_testFeed, $"/download/v{version}/{name}")
        : new Uri($"https://github.com/{s_repository}/releases/download/v{version}/{name}");

    /// <summary>El proceso que consulta: escribe la versión nueva, o nada si no la hay. Código 1 si no se pudo saber.</summary>
    public static int Run()
    {
        if (Feed is not { } feed || Current is not { } current) return 1;
        Log.Initialize(AppPaths.LogDirectory);
        try
        {
            WinRT.ComWrappersSupport.InitializeComWrappers();
            // En otro hilo: el principal es STA y esperar en él bloquearía la respuesta.
            var json = Task.Run(() => UpdateHttp.GetTextAsync(feed, "application/vnd.github+json")).GetAwaiter().GetResult();
            if (ReleaseFeed.FindNewer(json, current) is { } version) Console.Out.Write(version);
            return 0;
        }
        catch (Exception ex)
        {
            Log.Warn($"Versiones nuevas: no se pudo consultar: {ex.Message}"); // sin conexión es lo normal
            return 1;
        }
    }

    /// <summary>Lanza la consulta y devuelve la versión nueva, o "" si no la hay. Null si no se pudo saber.</summary>
    public static async Task<string?> FindAsync()
    {
        try
        {
            var start = new ProcessStartInfo(AppPaths.ExecutablePath, Command) { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
            using var process = Process.Start(start)!;
            var output = await process.StandardOutput.ReadToEndAsync();
            await process.WaitForExitAsync();
            if (process.ExitCode != 0) return null;
            return IsNewer(output) ? output : "";
        }
        catch (Exception ex)
        {
            Log.Error("Versiones nuevas: no se pudo lanzar la consulta", ex);
            return null;
        }
    }
}
