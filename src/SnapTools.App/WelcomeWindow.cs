using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using SnapTools.App.Updates;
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
/// aviso de que el historial guarda las capturas en el equipo y el inicio con Windows.
/// </summary>
public sealed class WelcomeWindow : Window
{
    private static readonly HotkeyAction[] Shown =
        [HotkeyAction.CaptureRegion, HotkeyAction.CaptureWindow, HotkeyAction.CaptureScreen, HotkeyAction.RepeatLastRegion, HotkeyAction.Ocr, HotkeyAction.OpenHistory];

    public WelcomeWindow(SettingsService service)
    {
        var settings = service.Current;
        void Save(Action<AppSettings> change) => service.TryUpdate(change, "Bienvenida");
        Title = Strings.WelcomeTitle;
        SystemBackdrop = new MicaBackdrop();

        var page = new StackPanel { Spacing = 16, Padding = new Thickness(32, 8, 32, 16) };
        var header = new Grid { ColumnSpacing = 16 }.Columns(GridLength.Auto, Star);
        var title = Heading(Strings.WelcomeTitle, 28, AutomationHeadingLevel.Level1);
        title.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(title, 1);
        header.Children.Add(Logo(52));
        header.Children.Add(title);
        page.Children.Add(header);
        page.Children.Add(new TextBlock { Text = Strings.WelcomeText, TextWrapping = TextWrapping.Wrap, Opacity = 0.8 });
        page.Children.Add(Card(Shortcuts(settings), 16));
        if (PrintScreenKey.IsReservedBySnippingTool()) page.Children.Add(PrintScreenNotice());

        page.Children.Add(Heading(Strings.WelcomeOptions, 16, AutomationHeadingLevel.Level2));
        var options = new StackPanel();
        options.Children.Add(StartupOption.Create());
        if (UpdateCheck.IsAvailable)
        {
            options.Children.Add(Divider());
            options.Children.Add(SettingRow(Strings.CheckForUpdates, Switch(Strings.CheckForUpdates, settings.CheckForUpdates, v => Save(x => x.CheckForUpdates = v))));
        }
        options.Children.Add(Divider());
        options.Children.Add(SettingRow(Strings.HistoryEnabled, Switch(Strings.HistoryEnabled, settings.HistoryEnabled, v => Save(x => x.HistoryEnabled = v)),
            $"{Strings.HistoryPrivacy} {Strings.PrivacySummary}"));
        page.Children.Add(Card(options));

        var start = TextButton(Strings.WelcomeStart, () =>
        {
            UiProcess.Start(UiProcess.Main);
            Close();
        }).Accent();
        start.MinWidth = 120;
        var buttons = Horizontal(8, TextButton(Strings.Settings, () => UiProcess.Start(UiProcess.Settings)), start);
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        buttons.Padding = new Thickness(32, 12, 32, 20);

        var root = new Grid().Rows(GridLength.Auto, Star, GridLength.Auto);
        root.Children.Add(TitleBar(this, new TextBlock { Text = "SnapTools" }));
        var scroller = VerticalScroller(page);
        Grid.SetRow(scroller, 1);
        root.Children.Add(scroller);
        Grid.SetRow(buttons, 2);
        root.Children.Add(buttons);
        Content = root;
        ApplyTheme(this, root, settings.Theme);
        root.Loaded += (_, _) => start.Focus(FocusState.Programmatic);
    }

    /// <summary>Tabla con los atajos que hay configurados de verdad, no los de fábrica.</summary>
    private static Grid Shortcuts(AppSettings settings)
    {
        var grid = new Grid { ColumnSpacing = 24, RowSpacing = 10 }.Columns(GridLength.Auto, Star);
        foreach (var action in Shown)
        {
            var keys = settings.HotkeysFor(action).Select(h => h.ToDisplayString()).ToList();
            if (keys.Count == 0) continue;

            int row = grid.RowDefinitions.Count;
            grid.Rows(GridLength.Auto);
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

    private static Border PrintScreenNotice()
    {
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(new TextBlock { Text = Strings.WelcomePrintScreen, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(TextButton(Strings.WelcomePrintScreenButton, PrintScreenKey.OpenWindowsSetting));
        return Card(panel, 16);
    }
}
