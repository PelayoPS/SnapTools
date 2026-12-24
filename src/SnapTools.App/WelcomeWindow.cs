using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using SnapTools.App.Updates;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.Input;
using SnapTools.Core.Localization;
using SnapTools.Core.Settings;
using SnapTools.Editor;
using SnapTools.Services.Hotkeys;
using SnapTools.Services.Settings;
using static SnapTools.Editor.UiKit;

namespace SnapTools.App;

/// <summary>
/// Bienvenida del primer arranque (<c>--welcome</c>): dónde está la app, los atajos principales, el
/// aviso de que el historial guarda las capturas en el equipo (§12.1) y el inicio con Windows.
/// </summary>
public sealed class WelcomeWindow : Window
{
    private static readonly HotkeyAction[] Shown =
        [HotkeyAction.CaptureRegion, HotkeyAction.CaptureWindow, HotkeyAction.CaptureScreen, HotkeyAction.RepeatLastRegion, HotkeyAction.Ocr, HotkeyAction.OpenHistory];

    public WelcomeWindow(SettingsService service)
    {
        var settings = service.Current;
        Title = Strings.WelcomeTitle;
        SystemBackdrop = new MicaBackdrop();

        var page = new StackPanel { Spacing = 12, Padding = new Thickness(32, 24, 32, 16) };
        page.Children.Add(Heading(Strings.WelcomeTitle, 26, AutomationHeadingLevel.Level1));
        page.Children.Add(new TextBlock { Text = Strings.WelcomeText, TextWrapping = TextWrapping.Wrap });
        page.Children.Add(Shortcuts(settings));
        if (PrintScreenKey.IsReservedBySnippingTool()) page.Children.Add(PrintScreenNotice());

        var options = Heading(Strings.WelcomeOptions, 18, AutomationHeadingLevel.Level2);
        options.Margin = new Thickness(0, 8, 0, 0);
        page.Children.Add(options);
        page.Children.Add(StartupOption.Create());
        if (UpdateCheck.IsAvailable) page.Children.Add(Check(Strings.CheckForUpdates, settings.CheckForUpdates, v => Save(service, x => x.CheckForUpdates = v)));
        page.Children.Add(Check(Strings.HistoryEnabled, settings.HistoryEnabled, v => Save(service, x => x.HistoryEnabled = v)));
        page.Children.Add(new TextBlock
        {
            Text = $"{Strings.HistoryPrivacy} {Strings.PrivacySummary}",
            Opacity = 0.7,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(28, -8, 0, 0),
        });

        var start = TextButton(Strings.WelcomeStart, () =>
        {
            UiProcess.Start(UiProcess.Main);
            Close();
        }).Accent();
        start.MinWidth = 120;
        var buttons = Horizontal(8, TextButton(Strings.Settings, () => UiProcess.Start(UiProcess.Settings)), start);
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        buttons.Padding = new Thickness(32, 12, 32, 20);

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.Children.Add(VerticalScroller(page));
        Grid.SetRow(buttons, 1);
        root.Children.Add(buttons);
        Content = root;
        ApplyTheme(this, root, settings.Theme);
        root.Loaded += (_, _) => start.Focus(FocusState.Programmatic);
    }

    private static void Save(SettingsService service, Action<AppSettings> change)
    {
        try
        {
            service.Update(change);
        }
        catch (Exception ex)
        {
            Log.Error("Bienvenida: no se pudo guardar", ex);
        }
    }

    /// <summary>Tabla con los atajos que hay configurados de verdad, no los de fábrica.</summary>
    private static Grid Shortcuts(AppSettings settings)
    {
        var grid = new Grid { ColumnSpacing = 20, RowSpacing = 8, Margin = new Thickness(0, 4, 0, 4) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        foreach (var action in Shown)
        {
            var keys = (settings.Hotkeys.GetValueOrDefault(action) ?? [])
                .Select(k => Hotkey.TryParse(k, out var hotkey) ? hotkey.ToDisplayString() : null)
                .OfType<string>()
                .ToList();
            if (keys.Count == 0) continue;

            int row = grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var name = new TextBlock { Text = Strings.HotkeyName(action), VerticalAlignment = VerticalAlignment.Center };
            var combos = Horizontal(8);
            foreach (var key in keys)
            {
                if (combos.Children.Count > 0) combos.Children.Add(new TextBlock { Text = Strings.WelcomeOr, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center });
                combos.Children.Add(KeyCaps(key));
            }
            Grid.SetRow(name, row);
            Grid.SetRow(combos, row);
            Grid.SetColumn(combos, 1);
            grid.Children.Add(name);
            grid.Children.Add(combos);
        }
        return grid;
    }

    /// <summary>"Ctrl+Mayús+S" como tres teclas dibujadas.</summary>
    private static StackPanel KeyCaps(string combination)
    {
        var panel = Horizontal(4);
        foreach (var key in combination.Split('+', StringSplitOptions.RemoveEmptyEntries))
        {
            panel.Children.Add(new Border
            {
                Child = new TextBlock { Text = key, FontSize = 12 },
                Padding = new Thickness(8, 3, 8, 4),
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1, 1, 1, 2),
                BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(0x80, 0x80, 0x80, 0x80)),
            });
        }
        return panel;
    }

    private static Border PrintScreenNotice()
    {
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(new TextBlock { Text = Strings.WelcomePrintScreen, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(TextButton(Strings.WelcomePrintScreenButton, PrintScreenKey.OpenWindowsSetting));
        return new Border
        {
            Child = panel,
            Padding = new Thickness(14, 12, 14, 12),
            CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0x20, 0x80, 0x80, 0x80)),
        };
    }
}
