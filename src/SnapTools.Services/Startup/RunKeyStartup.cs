using Microsoft.Win32;

namespace SnapTools.Services.Startup;

/// <summary>
/// Inicio con Windows mediante <c>HKCU\…\Run</c>: sin elevación y visible en el Administrador de
/// tareas, que guarda su propio interruptor en <c>StartupApproved</c>.
/// </summary>
public sealed class RunKeyStartup(string executable, string root = @"Software\Microsoft\Windows\CurrentVersion") : IStartupRegistration
{
    public const string ValueName = "SnapTools";

    private readonly string _runKey = root + @"\Run";
    private readonly string _approvedKey = root + @"\Explorer\StartupApproved\Run";

    private string Command => $"\"{executable}\" {StartupService.AutostartArgument}";

    public Task<StartupState> GetStateAsync() => Task.FromResult(GetState());

    public Task<StartupState> SetEnabledAsync(bool enabled)
    {
        SetEnabled(enabled);
        return Task.FromResult(GetState());
    }

    public StartupState GetState()
    {
        if (RegisteredExecutable() is null) return StartupState.Disabled;
        using var approved = Registry.CurrentUser.OpenSubKey(_approvedKey);
        // Primer byte impar = desactivado en el Administrador de tareas; sin valor = activado.
        return approved?.GetValue(ValueName) is byte[] { Length: > 0 } flags && (flags[0] & 1) != 0
            ? StartupState.DisabledByUser
            : StartupState.Enabled;
    }

    public void SetEnabled(bool enabled)
    {
        using var run = Registry.CurrentUser.CreateSubKey(_runKey);
        if (enabled) run.SetValue(ValueName, Command);
        else run.DeleteValue(ValueName, throwOnMissingValue: false);

        // La última decisión es la que se acaba de tomar aquí: se quita el interruptor anterior.
        using var approved = Registry.CurrentUser.OpenSubKey(_approvedKey, writable: true);
        approved?.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    /// <summary>
    /// Si el programa se ha movido (lo normal en modo portable), la entrada apunta a un archivo que ya
    /// no existe: se corrige. Si apunta a otra copia que sí existe, no se toca.
    /// </summary>
    public bool RepairPath()
    {
        if (RegisteredExecutable() is not { } registered || File.Exists(registered)) return false;
        using var run = Registry.CurrentUser.CreateSubKey(_runKey);
        run.SetValue(ValueName, Command);
        return true;
    }

    /// <summary>Ejecutable de la entrada actual; null si no hay entrada.</summary>
    private string? RegisteredExecutable()
    {
        using var run = Registry.CurrentUser.OpenSubKey(_runKey);
        return run?.GetValue(ValueName) is string command ? ExecutableOf(command) : null;
    }

    internal static string ExecutableOf(string command)
    {
        command = command.Trim();
        if (command.StartsWith('"'))
        {
            int end = command.IndexOf('"', 1);
            return end > 0 ? command[1..end] : command[1..];
        }
        int exe = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return exe > 0 ? command[..(exe + 4)] : command;
    }
}
