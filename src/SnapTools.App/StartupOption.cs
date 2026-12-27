using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.Localization;
using SnapTools.Interop;
using SnapTools.Services.Startup;
using static SnapTools.Editor.UiKit;

namespace SnapTools.App;

/// <summary>
/// Fila con el interruptor "Iniciar con Windows". El estado lo da Windows, así que se consulta cada vez; si
/// no deja cambiarlo (directiva, o desactivado en el Administrador de tareas), se explica por qué.
/// </summary>
internal static class StartupOption
{
    public static StackPanel Create()
    {
        var hint = new TextBlock { Opacity = 0.7, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16, 0, 16, 12), Visibility = Visibility.Collapsed };
        var open = TextButton(Strings.OpenStartupApps, () => ShellDialogs.Open("ms-settings:startupapps"));
        open.Margin = new Thickness(16, 0, 16, 12);
        open.Visibility = Visibility.Collapsed;
        bool showing = false; // al enseñar el estado, el interruptor también avisa de que ha cambiado
        ToggleSwitch check = null!;
        check = Switch(Strings.StartWithWindows, false, enabled =>
        {
            if (showing) return;
            Log.Info($"Inicio con Windows: {(enabled ? "activar" : "desactivar")}");
            _ = RunAsync(s => s.SetEnabledAsync(enabled));
        });
        check.IsEnabled = false;

        void Show(StartupState state)
        {
            showing = true;
            check.IsOn = state is StartupState.Enabled or StartupState.EnabledByPolicy;
            showing = false;
            check.IsEnabled = state is not (StartupState.EnabledByPolicy or StartupState.DisabledByPolicy);
            var text = state switch
            {
                StartupState.DisabledByUser => Strings.StartupDisabledByUser,
                StartupState.EnabledByPolicy or StartupState.DisabledByPolicy => Strings.StartupByPolicy,
                _ => "",
            };
            hint.Text = text;
            hint.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            open.Visibility = state == StartupState.DisabledByUser ? Visibility.Visible : Visibility.Collapsed;
        }

        async Task RunAsync(Func<IStartupRegistration, Task<StartupState>> action)
        {
            try
            {
                Show(await action(StartupService.Current));
            }
            catch (Exception ex)
            {
                Log.Error("Inicio con Windows", ex);
                check.IsEnabled = false;
                hint.Text = Strings.StartupFailed;
                hint.Visibility = Visibility.Visible;
            }
        }

        _ = RunAsync(s => s.GetStateAsync());

        var panel = new StackPanel();
        panel.Children.Add(SettingRow(Strings.StartWithWindows, check));
        panel.Children.Add(hint);
        panel.Children.Add(open);
        return panel;
    }
}
