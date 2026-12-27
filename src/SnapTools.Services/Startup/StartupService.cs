using SnapTools.Core.Diagnostics;
using SnapTools.Services.Storage;

namespace SnapTools.Services.Startup;

public enum StartupState
{
    Disabled,
    Enabled,

    /// <summary>El usuario lo desactivó en Windows (Administrador de tareas o Configuración).</summary>
    DisabledByUser,

    /// <summary>Lo decide una directiva del equipo: ni la app ni el usuario pueden cambiarlo.</summary>
    EnabledByPolicy,
    DisabledByPolicy,
}

/// <summary>
/// Iniciar con Windows. La verdad está en Windows, no en settings.json: el usuario también
/// puede cambiarlo desde el Administrador de tareas.
/// </summary>
public interface IStartupRegistration
{
    Task<StartupState> GetStateAsync();

    /// <summary>Activa o desactiva el inicio y devuelve el estado que queda de verdad.</summary>
    Task<StartupState> SetEnabledAsync(bool enabled);
}

public static class StartupService
{
    /// <summary>Argumento con el que Windows arranca la app: sin avisos si ya hay otra en marcha.</summary>
    public const string AutostartArgument = "--autostart";

    /// <summary>Si la app, abierta con esos argumentos, la ha arrancado Windows al iniciar sesión.</summary>
    public static bool IsSignInLaunch(string[] args) => args is [AutostartArgument] || (args.Length == 0 && PackageLaunchedAtSignIn);

    /// <summary>
    /// Windows ha arrancado el paquete MSIX al iniciar sesión. Su tarea de inicio no admite argumentos: es la
    /// única forma de saber que no lo ha abierto el usuario.
    /// </summary>
    private static bool PackageLaunchedAtSignIn
    {
        get
        {
            if (!AppPaths.IsPackaged) return false;
            try
            {
                return Windows.ApplicationModel.AppInstance.GetActivatedEventArgs()?.Kind == Windows.ApplicationModel.Activation.ActivationKind.StartupTask;
            }
            catch (Exception ex)
            {
                Log.Warn($"No se pudo saber cómo se ha abierto la app: {ex.Message}");
                return false;
            }
        }
    }

    /// <summary>El paquete MSIX declara una tarea de inicio; el resto usa la clave Run del usuario.</summary>
    public static IStartupRegistration Current { get; } = AppPaths.IsPackaged
        ? new PackagedStartup()
        : new RunKeyStartup(AppPaths.ExecutablePath);
}
