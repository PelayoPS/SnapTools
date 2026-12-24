using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.Localization;
using SnapTools.Editor;
using SnapTools.Interop;
using SnapTools.Services.Startup;

namespace SnapTools.App;

/// <summary>
/// Casilla "Iniciar con Windows" (QOL-12). El estado lo da Windows, así que se consulta cada vez; si
/// no deja cambiarlo (directiva, o desactivado en el Administrador de tareas), se explica por qué.
/// </summary>
internal static class StartupOption
{
    public static StackPanel Create()
    {
        var check = new CheckBox { Content = Strings.StartWithWindows, IsEnabled = false };
        var hint = new TextBlock { Opacity = 0.7, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(28, 0, 0, 0), Visibility = Visibility.Collapsed };
        var open = UiKit.TextButton(Strings.OpenStartupApps, () => Shell32.ShellExecuteW(0, "open", "ms-settings:startupapps", null, null, SW.SHOWNORMAL));
        open.Margin = new Thickness(28, 0, 0, 0);
        open.Visibility = Visibility.Collapsed;

        void Show(StartupState state)
        {
            check.IsChecked = state is StartupState.Enabled or StartupState.EnabledByPolicy;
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

        check.Click += (_, _) =>
        {
            bool enabled = check.IsChecked == true;
            Log.Info($"Inicio con Windows: {(enabled ? "activar" : "desactivar")}");
            _ = RunAsync(s => s.SetEnabledAsync(enabled));
        };
        _ = RunAsync(s => s.GetStateAsync());

        var panel = new StackPanel { Spacing = 4 };
        panel.Children.Add(check);
        panel.Children.Add(hint);
        panel.Children.Add(open);
        return panel;
    }
}
