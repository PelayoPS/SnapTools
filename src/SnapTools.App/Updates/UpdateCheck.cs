using System.Diagnostics;
using System.Reflection;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.Updates;
using SnapTools.Interop;
using SnapTools.Services.Storage;
using Windows.Web.Http;
using Windows.Web.Http.Filters;
using HttpClient = Windows.Web.Http.HttpClient; // la de Windows: no engorda el ejecutable

namespace SnapTools.App.Updates;

/// <summary>
/// Busca versiones nuevas en GitHub (QOL-17, ADR-023). La única conexión de SnapTools la hace un proceso aparte
/// (<c>--check-updates</c>) que dura lo que la consulta. No envía nada: pide la lista pública de versiones.
/// </summary>
internal static class UpdateCheck
{
    public const string Command = "--check-updates";

    /// <summary>Solo para las pruebas: otra dirección de la que leer la lista, siempre en este equipo.</summary>
    private const string TestFeedVariable = "SNAPTOOLS_UPDATE_FEED";

    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(20);

    /// <summary>"usuario/repositorio", que pone packaging/build.ps1 al publicar. Sin él no se busca nada.</summary>
    private static readonly string? s_repository = typeof(UpdateCheck).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(a => a.Key == "UpdateRepository")?.Value is { Length: > 0 } repository ? repository : null;

    private static readonly Uri? s_testFeed =
        Uri.TryCreate(Environment.GetEnvironmentVariable(TestFeedVariable), UriKind.Absolute, out var uri) && uri.IsLoopback ? uri : null;

    public static bool IsAvailable => Feed is not null && Current is not null;

    public static bool IsTest => s_testFeed is not null;

    private static Uri? Feed => s_testFeed ?? (s_repository is null ? null : new Uri($"https://api.github.com/repos/{s_repository}/releases?per_page=30"));

    private static ReleaseVersion? Current { get; } = ReleaseVersion.Parse(AppInfo.Version);

    /// <summary>Si <paramref name="version"/> es más nueva que esta. Lo guardado puede ser de antes de actualizar.</summary>
    public static bool IsNewer(string? version) => Current is not null && ReleaseVersion.Parse(version) is { } other && other.CompareTo(Current) > 0;

    public static void OpenReleasePage(string version)
    {
        if (s_repository is null || ReleaseVersion.Parse(version) is not { } parsed) return;
        Shell32.ShellExecuteW(0, "open", $"https://github.com/{s_repository}/releases/tag/v{parsed}", null, null, SW.SHOWNORMAL);
    }

    /// <summary>El proceso que consulta: escribe la versión nueva, o nada si no la hay. Código 1 si no se pudo saber.</summary>
    public static int Run()
    {
        if (Feed is not { } feed || Current is not { } current) return 1;
        Log.Initialize(AppPaths.LogDirectory);
        try
        {
            WinRT.ComWrappersSupport.InitializeComWrappers();
            // En otro hilo: el principal es STA y esperar en él bloquearía la respuesta.
            var json = Task.Run(() => DownloadAsync(feed)).GetAwaiter().GetResult();
            if (ReleaseFeed.FindNewer(json, current) is { } version) Console.Out.Write(version);
            return 0;
        }
        catch (Exception ex)
        {
            Log.Warn($"Versiones nuevas: no se pudo consultar: {ex.Message}"); // sin conexión es lo normal
            return 1;
        }
    }

    private static async Task<string> DownloadAsync(Uri feed)
    {
        using var filter = new HttpBaseProtocolFilter { AllowUI = false, CookieUsageBehavior = HttpCookieUsageBehavior.NoCookies };
        filter.CacheControl.ReadBehavior = HttpCacheReadBehavior.NoCache;
        filter.CacheControl.WriteBehavior = HttpCacheWriteBehavior.NoCache;
        using var client = new HttpClient(filter);
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SnapTools"); // GitHub lo exige
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        using var timeout = new CancellationTokenSource(s_timeout);
        using var response = await client.GetAsync(feed).AsTask(timeout.Token);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync().AsTask(timeout.Token);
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
