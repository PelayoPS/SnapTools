using System.Diagnostics;
using System.Security.Cryptography;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.Updates;
using SnapTools.Services.Storage;

namespace SnapTools.App.Updates;

internal enum UpdateResult
{
    /// <summary>El instalador está en marcha: cerrará SnapTools y lo volverá a abrir.</summary>
    Started,
    Failed,

    /// <summary>Lo descargado no lleva la firma de quien publica SnapTools. No se ha abierto.</summary>
    Untrusted,
}

/// <summary>
/// Botón «Actualizar» de la copia instalada: descarga el instalador nuevo, comprueba su firma y lo abre. Como la
/// consulta, lo hace un proceso aparte (<c>--install-update VERSIÓN</c>) que termina al acabar.
/// </summary>
internal static class UpdateInstall
{
    public const string Command = "--install-update";

    private const long MaxInstallerBytes = 300L * 1024 * 1024;

    /// <summary>La de packaging/update-key.pub. Sin ella no se puede comprobar nada, así que no se ofrece actualizar.</summary>
    private static readonly string? s_publicKey = AppInfo.Metadata("UpdateKey");

    /// <summary>Solo la copia instalada: el instalador no puede actualizar la portable ni el MSIX.</summary>
    public static bool IsAvailable { get; } = s_publicKey is not null && UpdateCheck.IsAvailable && !AppPaths.IsPackaged && !AppPaths.IsPortable
        && File.Exists(Path.Combine(AppPaths.ExecutableDirectory, "unins000.exe")); // el desinstalador de Inno Setup

    private static string Folder => Path.Combine(AppPaths.LocalDirectory, "updates");

    /// <summary>Descarga y abre el instalador de esa versión.</summary>
    public static async Task<UpdateResult> StartAsync(string version)
    {
        try
        {
            // Sin redirigir la salida: el instalador la heredaría y habría que esperar a que terminase.
            using var process = Process.Start(new ProcessStartInfo(AppPaths.ExecutablePath, [Command, version]) { UseShellExecute = false })!;
            await process.WaitForExitAsync();
            return process.ExitCode switch
            {
                (int)UpdateResult.Started => UpdateResult.Started,
                (int)UpdateResult.Untrusted => UpdateResult.Untrusted,
                _ => UpdateResult.Failed,
            };
        }
        catch (Exception ex)
        {
            Log.Error("Actualizar: no se pudo lanzar la descarga", ex);
            return UpdateResult.Failed;
        }
    }

    /// <summary>El proceso que descarga, comprueba y abre el instalador. El código de salida es un <see cref="UpdateResult"/>.</summary>
    public static int Run(string text)
    {
        if (!IsAvailable || !UpdateCheck.IsNewer(text) || ReleaseVersion.Parse(text) is not { } version) return (int)UpdateResult.Failed;
        Log.Initialize(AppPaths.LogDirectory);
        try
        {
            WinRT.ComWrappersSupport.InitializeComWrappers();
            // En otro hilo: el principal es STA y esperar en él bloquearía la respuesta.
            return (int)Task.Run(() => RunAsync(version)).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            Log.Warn($"Actualizar: no se pudo descargar o abrir el instalador: {ex.Message}");
            return (int)UpdateResult.Failed;
        }
    }

    private static async Task<UpdateResult> RunAsync(ReleaseVersion version)
    {
        var name = UpdatePackage.InstallerName(version);
        var path = Path.Combine(Directory.CreateDirectory(Folder).FullName, name);
        bool started = false;
        try
        {
            // Primero la firma: si esa versión no la tiene, no hace falta descargar lo demás.
            var signature = await UpdateHttp.GetTextAsync(UpdateCheck.DownloadUri(version, name + UpdatePackage.SignatureExtension));
            await UpdateHttp.DownloadAsync(UpdateCheck.DownloadUri(version, name), path, MaxInstallerBytes);

            // Abierto sin dejar escribir a nadie: lo que se ejecuta es lo que se ha comprobado.
            using var installer = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var hash = await SHA256.HashDataAsync(installer);
            if (!UpdatePackage.IsTrusted(s_publicKey!, version, hash, signature))
            {
                Log.Error($"Actualizar: la firma de {name} no es válida. No se abre.");
                return UpdateResult.Untrusted;
            }

            Log.Info($"Actualizar: firma de {name} comprobada. Se abre el instalador.");
            using var process = Process.Start(new ProcessStartInfo(path, ["/SILENT", "/NORESTART", "/UPDATE=1"])
            {
                UseShellExecute = false,
                WorkingDirectory = Folder,
            });
            started = process is not null;
            return started ? UpdateResult.Started : UpdateResult.Failed;
        }
        finally
        {
            if (!started) File.Delete(path);
        }
    }

    /// <summary>Borra los instaladores ya usados. El que siga en marcha queda para la próxima vez.</summary>
    public static void Cleanup() => TempFiles.Cleanup(Folder, TimeSpan.Zero);
}
