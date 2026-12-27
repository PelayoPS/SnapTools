using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using SnapTools.App.Updates;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.Document;
using SnapTools.Core.Imaging;
using SnapTools.Core.Input;
using SnapTools.Core.Localization;
using SnapTools.Core.Settings;
using SnapTools.Interop;
using SnapTools.Services.Export;
using SnapTools.Services.Hotkeys;
using SnapTools.Services.Ipc;
using SnapTools.Services.Settings;
using SnapTools.Services.Storage;
using Windows.System;
using static SnapTools.Editor.UiKit;

namespace SnapTools.App;

/// <summary>
/// Ventana de configuración. Corre en el proceso de UI (<c>--settings</c>) y
/// escribe settings.json; el residente vigila el archivo y aplica los cambios (atajos incluidos)
/// sin reiniciar. Todas las secciones están en una página, y el índice de la izquierda lleva a cada
/// una. Solo usa controles verificados con Native AOT: sin NavigationView ni NumberBox.
/// </summary>
public sealed class SettingsWindow : Window
{
    private readonly SettingsService _service;
    private readonly Grid _root = new();
    private readonly StackPanel _page = new() { Spacing = 8, Padding = new Thickness(20, 4, 28, 28), MaxWidth = 820 };
    private readonly StackPanel _index = new() { Spacing = 2, Width = 188, Padding = new Thickness(8, 4, 0, 8) };
    private readonly TextBlock _title = new();
    private readonly ScrollViewer _scroller;
    private readonly List<(TextBlock Heading, ToggleButton Button, Border Mark)> _sections = [];
    private bool _jumping; // el índice ya marca la sección pedida: el desplazamiento no la cambia
    private StackPanel _card = new();
    private readonly TextBlock _templatePreview = Hint("");
    private readonly StackPanel _hotkeys = new();

    public SettingsWindow(SettingsService service)
    {
        _service = service;
        Title = Strings.SettingsTitle;
        SystemBackdrop = new MicaBackdrop();

        _root.Rows(GridLength.Auto, Star);
        _root.Children.Add(TitleBar(this, _title));
        _scroller = VerticalScroller(_page);
        _scroller.ViewChanged += (_, e) =>
        {
            if (!_jumping) MarkSection();
            if (!e.IsIntermediate) _jumping = false;
        };
        Grid.SetColumn(_scroller, 1);
        var index = VerticalScroller(_index);
        var body = new Grid().Columns(GridLength.Auto, Star);
        body.Children.Add(index);
        body.Children.Add(_scroller);
        Grid.SetRow(body, 1);
        _root.Children.Add(body);
        // Con la ventana estrecha, el sitio es para las opciones.
        _root.SizeChanged += (_, e) => index.Visibility = e.NewSize.Width < 700 ? Visibility.Collapsed : Visibility.Visible;
        Content = _root;
        Build();
        ApplyTheme(this, _root, Settings.Theme);
        Closed += (_, _) => PauseHotkeys(false);
    }

    private AppSettings Settings => _service.Current;

    private void Update(Action<AppSettings> change) => _service.TryUpdate(change, "Configuración");

    private void Build()
    {
        // Lo que se reutiliza sale antes de su tarjeta anterior.
        (_hotkeys.Parent as Panel)?.Children.Remove(_hotkeys);
        _page.Children.Clear();
        _index.Children.Clear();
        _sections.Clear();
        _title.Text = Strings.SettingsTitle;
        var s = Settings;
        _page.Children.Add(Heading(Strings.Settings.TrimEnd('…'), 28, AutomationHeadingLevel.Level1));
        _page.Children.Add(new TextBlock { Text = Strings.SettingsSavedHint, Opacity = 0.7 });

        // ---------------------------------------------------------------- General
        Section(Strings.SectionGeneral, "\uE713");
        AddCombo(Strings.Language, [Strings.LanguageSystem, "Español", "English"], s.Language switch { "es" => 1, "en" => 2, _ => 0 }, i =>
        {
            Update(x => x.Language = i switch { 1 => "es", 2 => "en", _ => "system" });
            Strings.SetLanguage(Settings.Language);
            Title = Strings.SettingsTitle;
            DispatcherQueue.TryEnqueue(Build);
        });
        AddCombo(Strings.Theme, [Strings.ThemeSystem, Strings.ThemeLight, Strings.ThemeDark], s.Theme switch { "light" => 1, "dark" => 2, _ => 0 }, i =>
        {
            var theme = i switch { 1 => "light", 2 => "dark", _ => "system" };
            Update(x => x.Theme = theme);
            ApplyTheme(this, _root, theme);
        });
        AddCheck(Strings.ShowNotificationsOption, s.ShowNotifications, (x, v) => x.ShowNotifications = v);
        AddCheck(Strings.KeepInTray, s.KeepInTray, (x, v) => x.KeepInTray = v);
        AddToCard(StartupOption.Create());
        AddToCard(Footer(TextButton(Strings.UsePrintScreen, PrintScreenKey.OpenWindowsSetting)));

        // ---------------------------------------------------------------- Atajos
        Section(Strings.SectionHotkeys, "\uE765");
        AddToCard(_hotkeys);
        BuildHotkeys();

        // ---------------------------------------------------------------- Captura
        Section(Strings.SectionCapture, "\uE722");
        AddCombo(Strings.AfterCapture, [Strings.AfterOpenEditor, Strings.AfterCopy, Strings.AfterSave, Strings.AfterCopyAndSave], (int)s.AfterCapture,
            i => Update(x => x.AfterCapture = (AfterCaptureAction)i), 240);
        AddNumber(Strings.TimerSecondsOption, s.TimerSeconds, 1, 30, (x, v) => x.TimerSeconds = v);
        AddCheck(Strings.MagnifierOption, s.ShowMagnifier, (x, v) => x.ShowMagnifier = v);
        AddCheck(Strings.ConfirmOnMouseUpOption, s.ConfirmOnMouseUp, (x, v) => x.ConfirmOnMouseUp = v);
        AddCheck(Strings.ModeBar, s.ShowModeBar, (x, v) => x.ShowModeBar = v);
        AddCheck(Strings.QuickBar, s.ShowQuickBar, (x, v) => x.ShowQuickBar = v);
        AddCheck(Strings.SnapToEdges, s.SnapToEdges, (x, v) => x.SnapToEdges = v);
        AddCheck(Strings.IncludeCursor, s.IncludeCursor, (x, v) => x.IncludeCursor = v);
        AddCheck(Strings.WindowShadow, s.WindowShadow, (x, v) => x.WindowShadow = v);

        // ---------------------------------------------------------------- Guardado
        Section(Strings.SectionSaving, "\uE74E");
        var folder = new TextBox { Text = QuickSave.Folder(s), Width = 300, IsReadOnly = true }.Named(Strings.SaveFolder);
        var browse = TextButton(Strings.Browse, () =>
        {
            if (ShellDialogs.PickFolder(Hwnd, Strings.SaveFolder, folder.Text) is not { } picked) return;
            folder.Text = picked;
            Update(x => x.SaveFolder = AppPaths.ToStored(picked)); // en modo portable, relativa al programa
        });
        AddRow(Strings.SaveFolder, Horizontal(8, folder, browse));

        var template = new TextBox { Text = s.FileNameTemplate, Width = 300 }.Named(Strings.FileNameTemplate);
        AutomationProperties.SetHelpText(template, Strings.TemplateTokens);
        template.TextChanged += (_, _) =>
        {
            Update(x => x.FileNameTemplate = template.Text);
            UpdatePreview();
        };
        AddRow(Strings.FileNameTemplate, template);
        (_templatePreview.Parent as Panel)?.Children.Remove(_templatePreview);
        var tokens = new StackPanel { Spacing = 4, Padding = new Thickness(16, 0, 16, 12) };
        tokens.Children.Add(Hint(Strings.TemplateTokens));
        tokens.Children.Add(_templatePreview);
        _card.Children.Add(tokens); // sin línea: explica la fila de encima
        UpdatePreview();

        AddCombo(Strings.Format, [Strings.FormatPng, Strings.FormatJpeg, Strings.FormatWebP, Strings.FormatBmp], (int)s.SaveFormat, i =>
        {
            Update(x => x.SaveFormat = (ExportFormat)i);
            UpdatePreview();
        }, 240);
        AddNumber(Strings.JpegQualityOption, s.JpegQuality, AppSettings.MinQuality, AppSettings.MaxQuality, (x, v) => x.JpegQuality = v);
        AddNumber(Strings.WebPQualityOption, s.WebPQuality, AppSettings.MinQuality, AppSettings.MaxQuality, (x, v) => x.WebPQuality = v);
        AddCheck(Strings.AutoSaveOption, s.AutoSave, (x, v) => x.AutoSave = v);

        // ---------------------------------------------------------------- Historial
        Section(Strings.SettingsHistory, "\uE81C");
        AddCheck(Strings.HistoryEnabled, s.HistoryEnabled, (x, v) => x.HistoryEnabled = v, Strings.HistoryPrivacy);
        AddNumber(Strings.HistoryMaxItems, s.HistoryMaxItems, 1, AppSettings.MaxHistoryItems, (x, v) => x.HistoryMaxItems = v);
        AddNumber(Strings.HistoryMaxMegabytes, s.HistoryMaxMegabytes, AppSettings.MinHistoryMegabytes, AppSettings.MaxHistoryMegabytes, (x, v) => x.HistoryMaxMegabytes = v);
        AddToCard(Footer(TextButton(Strings.History, () => UiProcess.Start(UiProcess.History))));

        // ---------------------------------------------------------------- Editor
        Section(Strings.SectionEditor, "\uE70F");
        AddCheck(Strings.ApplyToNewCaptures + " (" + Strings.Frame.ToLowerInvariant() + ")", s.Editor.Presentation.ApplyByDefault,
            (x, v) => x.Editor.Presentation.ApplyByDefault = v);
        AddToCard(Footer(TextButton(Strings.ResetToolStyles, () => Update(x => x.Editor.Tools.Clear()))));

        // ---------------------------------------------------------------- Acerca de
        Section(Strings.SectionAbout, "\uE946");
        var about = Horizontal(12, Logo(32), new TextBlock { Text = $"SnapTools {AppInfo.Version} · {Strings.LicenseName}", VerticalAlignment = VerticalAlignment.Center });
        about.Padding = new Thickness(16, 14, 16, 14);
        AddToCard(about);
        if (UpdateCheck.IsAvailable) AddUpdates();
        var privacy = new StackPanel { Spacing = 6, Padding = new Thickness(16, 12, 16, 12) };
        privacy.Children.Add(Hint(Strings.PrivacySummary));
        privacy.Children.Add(Hint(AppPaths.IsPortable ? Strings.PortableData(AppPaths.DataDirectory) : Strings.UserData(AppPaths.DataDirectory)));
        AddToCard(privacy);
        AddToCard(Footer(
            TextButton(Strings.OpenDataFolder, () => ShellDialogs.OpenFolder(AppPaths.DataDirectory)),
            TextButton(Strings.OpenLogFolder, () => ShellDialogs.OpenFolder(AppPaths.LogDirectory)),
            TextButton(Strings.ShowWelcome, () => UiProcess.Start(UiProcess.Welcome))));
        MarkSection();
    }

    /// <summary>Búsqueda diaria de versiones nuevas y botón para buscar ahora.</summary>
    private void AddUpdates()
    {
        AddCheck(Strings.CheckForUpdates, Settings.CheckForUpdates, (x, v) => x.CheckForUpdates = v);
        var result = new TextBlock { TextWrapping = TextWrapping.Wrap };
        string? found = UpdateCheck.Available(Settings);
        var view = TextButton(Strings.UpdateView, () => { if (found is not null) UpdateCheck.OpenReleasePage(found); });
        Button search = null!, install = null!;
        install = TextButton(Strings.UpdateInstall, async () =>
        {
            if (found is null) return;
            search.IsEnabled = install.IsEnabled = false;
            result.Text = Strings.UpdateDownloading(found);
            Announce(install, result.Text);
            var outcome = await UpdateInstall.StartAsync(found); // si va bien, el instalador cierra esta ventana
            search.IsEnabled = install.IsEnabled = true;
            result.Text = outcome == UpdateResult.Started ? Strings.UpdateRestarts : UpdateScheduler.UpdateError(outcome);
            Announce(install, result.Text);
        });
        search = TextButton(Strings.UpdateSearch, async () =>
        {
            search.IsEnabled = false;
            result.Text = Strings.UpdateSearching;
            var version = await UpdateCheck.FindAsync();
            search.IsEnabled = true;
            if (version is not null) Update(x => UpdateCheck.Record(x, version)); // un fallo aquí no retrasa la búsqueda automática
            found = version is { Length: > 0 } ? version : null;
            Show(version switch { null => Strings.UpdateFailed, "" => Strings.UpdateNone, _ => Strings.UpdateTitle(version) });
            Announce(search, result.Text);
        });

        void Show(string text)
        {
            result.Text = text;
            view.Visibility = found is null ? Visibility.Collapsed : Visibility.Visible;
            install.Visibility = UpdateInstall.IsAvailable ? view.Visibility : Visibility.Collapsed;
        }

        Show(found is null ? "" : Strings.UpdateTitle(found));
        result.VerticalAlignment = VerticalAlignment.Center;
        var updates = new StackPanel { Spacing = 8, Padding = new Thickness(16, 12, 16, 12) };
        updates.Children.Add(Horizontal(8, search, install, view));
        updates.Children.Add(result);
        AddToCard(updates);
    }

    private void UpdatePreview()
    {
        var info = new CaptureInfo(DateTime.Now, CaptureKind.Window, "notepad", Strings.IsSpanish ? "Documento" : "Document", 96);
        string name;
        try
        {
            name = FileNamer.Build(Settings.FileNameTemplate, info, 1920, 1080).Replace(FileNamer.CounterToken, "001", StringComparison.Ordinal);
        }
        catch (Exception)
        {
            name = "?";
        }
        _templatePreview.Text = Strings.Preview(name + ImageEncoder.Extension(Settings.SaveFormat));
    }

    // ---------------------------------------------------------------- Atajos

    private void BuildHotkeys()
    {
        _hotkeys.Children.Clear();
        foreach (var action in Enum.GetValues<HotkeyAction>())
        {
            var keys = Settings.Hotkeys.GetValueOrDefault(action) ?? [];
            var recorders = Horizontal(6);
            for (int i = 0; i < keys.Count; i++) recorders.Children.Add(Recorder(action, keys[i], i));
            if (keys.Count < 2) recorders.Children.Add(Recorder(action, null, keys.Count));
            _hotkeys.Children.Add(SettingRow(Strings.HotkeyName(action), recorders));
            _hotkeys.Children.Add(Divider());
        }
        _hotkeys.Children.Add(Footer(TextButton(Strings.ResetDefaults, () =>
        {
            Update(x => x.Hotkeys = AppSettings.DefaultHotkeys());
            BuildHotkeys();
        })));
    }

    /// <summary>
    /// Mientras se graba un atajo, el residente suelta los suyos: si no, pulsar uno que ya existe haría
    /// una captura en vez de grabarse. En segundo plano: si no hay residente, tarda en saberse.
    /// </summary>
    private static void PauseHotkeys(bool pause) =>
        _ = Task.Run(() => SingleInstance.SendToPrimary([UiProcess.Hotkeys, pause ? UiProcess.Pause : UiProcess.Resume], timeoutMs: 500));

    /// <summary>
    /// Botón que graba una combinación: al pulsarlo escucha el teclado. Esc cancela,
    /// Retroceso borra. Si la combinación ya la usa otra acción, se avisa y no se guarda.
    /// </summary>
    private Button Recorder(HotkeyAction action, string? current, int index)
    {
        string Display() => current is null ? Strings.AddHotkey : Hotkey.TryParse(current, out var hk) ? hk.ToDisplayString() : current;
        var button = new Button { MinWidth = 130 };
        bool recording = false;

        void Show(string text)
        {
            button.Content = text;
            button.Named($"{Strings.HotkeyName(action)}: {text}");
        }

        void Stop(string? text = null)
        {
            recording = false;
            Show(text ?? Display());
            PauseHotkeys(false);
            if (text is not null) Announce(button, text);
        }

        void Commit(string? value)
        {
            Update(x =>
            {
                var list = x.Hotkeys.GetValueOrDefault(action) ?? [];
                if (index < list.Count)
                {
                    if (value is null) list.RemoveAt(index);
                    else list[index] = value;
                }
                else if (value is not null)
                {
                    list.Add(value);
                }
                x.Hotkeys[action] = list;
            });
            Log.Info($"Configuración: atajo {action} = {value ?? "(ninguno)"}");
            DispatcherQueue.TryEnqueue(BuildHotkeys);
        }

        void OnKey(KeyRoutedEventArgs e)
        {
            if (!recording) return;
            e.Handled = true;
            if (e.KeyStatus.WasKeyDown && e.Key != VirtualKey.Snapshot) return; // repetición (p. ej. del Intro que pulsó el botón)
            var key = e.Key;
            if (key is VirtualKey.Control or VirtualKey.Shift or VirtualKey.Menu or VirtualKey.LeftWindows or VirtualKey.RightWindows
                or VirtualKey.LeftControl or VirtualKey.RightControl or VirtualKey.LeftShift or VirtualKey.RightShift or VirtualKey.LeftMenu or VirtualKey.RightMenu)
            {
                return; // esperando la tecla principal
            }
            var mods = KeyModifiers.None;
            if (IsDown(VirtualKey.Control)) mods |= KeyModifiers.Control;
            if (IsDown(VirtualKey.Shift)) mods |= KeyModifiers.Shift;
            if (IsDown(VirtualKey.Menu)) mods |= KeyModifiers.Alt;
            if (IsDown(VirtualKey.LeftWindows) || IsDown(VirtualKey.RightWindows)) mods |= KeyModifiers.Win;

            if (mods == KeyModifiers.None && key == VirtualKey.Escape)
            {
                Stop();
                return;
            }
            if (mods == KeyModifiers.None && key == VirtualKey.Back)
            {
                Stop();
                if (current is not null) Commit(null);
                return;
            }

            var hotkey = new Hotkey(mods, (int)key);
            if (!hotkey.IsUsableAsGlobal)
            {
                // Una letra sola dejaría de poder escribirse en cualquier programa: se sigue escuchando.
                Show(Strings.HotkeyNeedsModifier);
                Announce(button, Strings.HotkeyNeedsModifier);
                return;
            }
            var owner = Settings.Hotkeys.Where(p => p.Key != action && p.Value.Any(v => Hotkey.TryParse(v, out var used) && used == hotkey))
                .Select(p => (HotkeyAction?)p.Key).FirstOrDefault();
            if (owner is { } other)
            {
                Stop($"{hotkey.ToDisplayString()} — {Strings.HotkeyInUse(Strings.HotkeyName(other))}");
                return;
            }
            Stop(hotkey.ToDisplayString());
            Commit(hotkey.ToString());
        }

        Show(Display());
        button.Click += (_, _) =>
        {
            recording = true;
            PauseHotkeys(true);
            Show(Strings.RecordHotkey);
            Announce(button, Strings.RecordHotkey);
        };
        button.LostFocus += (_, _) => { if (recording) Stop(); };
        button.PreviewKeyDown += (_, e) => OnKey(e);
        // Impr Pant solo llega como KeyUp.
        button.PreviewKeyUp += (_, e) => { if (e.Key == VirtualKey.Snapshot) OnKey(e); };
        return button;
    }

    // ---------------------------------------------------------------- Filas

    private nint Hwnd => Win32Interop.GetWindowFromWindowId(AppWindow.Id);

    /// <summary>Empieza una sección: su título, una tarjeta para sus filas y su entrada en el índice.</summary>
    private void Section(string title, string glyph)
    {
        var heading = Heading(title, 16, AutomationHeadingLevel.Level2);
        heading.Margin = new Thickness(0, 20, 0, 2);
        _page.Children.Add(heading);
        _card = new StackPanel();
        _page.Children.Add(Card(_card));

        var mark = IndexMark();
        var button = new ToggleButton
        {
            Content = Horizontal(12, mark, Icon(glyph), new TextBlock { Text = title }),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(0, 8, 12, 8),
        }.Subtle().SoftChecked(outlined: false).Named(title);
        button.Click += (_, _) =>
        {
            double top = heading.TransformToVisual(_page).TransformPoint(default).Y;
            double target = Math.Clamp(top - 8, 0, _scroller.ScrollableHeight);
            _jumping = Math.Abs(target - _scroller.VerticalOffset) > 1 && _scroller.ChangeView(null, target, null);
            Mark(button);
        };
        _index.Children.Add(button);
        _sections.Add((heading, button, mark));
    }

    /// <summary>Marca en el índice la sección que se está viendo: la última cuyo título ya ha llegado arriba.</summary>
    private void MarkSection()
    {
        if (_sections.Count == 0) return;
        if (_scroller.ViewportHeight == 0)
        {
            Mark(_sections[0].Button); // aún sin colocar: no se sabe dónde está cada una
            return;
        }
        bool atEnd = _scroller.ScrollableHeight > 0 && _scroller.VerticalOffset >= _scroller.ScrollableHeight - 1;
        var current = atEnd ? _sections[^1] : _sections[0];
        if (!atEnd)
        {
            foreach (var section in _sections)
            {
                if (section.Heading.TransformToVisual(_page).TransformPoint(default).Y > _scroller.VerticalOffset + 60) break;
                current = section;
            }
        }
        Mark(current.Button);
    }

    private void Mark(ToggleButton current)
    {
        foreach (var (_, button, mark) in _sections)
        {
            button.IsChecked = button == current;
            mark.Opacity = button == current ? 1 : 0;
        }
    }

    private static TextBlock Hint(string text) => new() { Text = text, Opacity = 0.7, FontSize = 12, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };

    /// <summary>Añade algo a la tarjeta de la sección, separado de lo anterior por una línea.</summary>
    private void AddToCard(UIElement item)
    {
        if (_card.Children.Count > 0) _card.Children.Add(Divider());
        _card.Children.Add(item);
    }

    /// <summary>Fila de botones de una tarjeta.</summary>
    private static StackPanel Footer(params UIElement[] buttons)
    {
        var row = Horizontal(8, buttons);
        row.Padding = new Thickness(16, 12, 16, 12);
        return row;
    }

    private void AddRow(string label, FrameworkElement control, string? hint = null) => AddToCard(SettingRow(label, control, hint));

    private void AddCombo(string label, IReadOnlyList<string> items, int selected, Action<int> onChange, double width = 180) =>
        AddRow(label, Combo(label, items, selected, onChange, width));

    private void AddNumber(string label, int value, int min, int max, Action<AppSettings, int> set) =>
        AddRow(label, Number(label, value, min, max, v => Update(x => set(x, (int)v))).View);

    private void AddCheck(string text, bool value, Action<AppSettings, bool> set, string? hint = null) =>
        AddRow(text, Switch(text, value, v => Update(x => set(x, v))), hint);
}
