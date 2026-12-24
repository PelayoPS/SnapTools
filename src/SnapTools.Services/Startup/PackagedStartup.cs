using Windows.ApplicationModel;

namespace SnapTools.Services.Startup;

/// <summary>
/// Inicio con Windows en la versión MSIX: la tarea que declara el manifiesto del paquete. Si el
/// usuario la desactivó en Windows, solo él puede volver a activarla allí.
/// </summary>
public sealed class PackagedStartup : IStartupRegistration
{
    /// <summary>Debe coincidir con <c>desktop:StartupTask</c> en Package.appxmanifest.</summary>
    public const string TaskId = "SnapToolsStartup";

    public async Task<StartupState> GetStateAsync() => Map((await StartupTask.GetAsync(TaskId)).State);

    public async Task<StartupState> SetEnabledAsync(bool enabled)
    {
        var task = await StartupTask.GetAsync(TaskId);
        if (enabled) return Map(await task.RequestEnableAsync());
        task.Disable();
        return Map(task.State);
    }

    private static StartupState Map(StartupTaskState state) => state switch
    {
        StartupTaskState.Enabled => StartupState.Enabled,
        StartupTaskState.DisabledByUser => StartupState.DisabledByUser,
        StartupTaskState.EnabledByPolicy => StartupState.EnabledByPolicy,
        StartupTaskState.DisabledByPolicy => StartupState.DisabledByPolicy,
        _ => StartupState.Disabled,
    };
}
