using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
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
/// sin reiniciar. Solo usa controles verificados con Native AOT: sin NavigationView,
/// ToggleSwitch ni NumberBox.
/// </summary>
public sealed class SettingsWindow : Window
{
    private readonly SettingsService _service;
    private readonly Grid _root = new();
    private readonly StackPanel _page = new() { Spacing = 8, Padding = new Thickness(28, 20, 28, 28), MaxWidth = 720, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _templatePreview = Hint("");
    private readonly StackPanel _hotkeys = new() { Spacing = 6 };

    public SettingsWindow(SettingsService service)
    {
        _service = service;
        Title = Strings.SettingsTitle;
        SystemBackdrop = new MicaBackdrop();

        _root.Children.Add(VerticalScroller(_page));
        Content = _root;
        Build();
        ApplyTheme(this, _root, Settings.Theme);
        Closed += (_, _) => PauseHotkeys(false);
    }

    private AppSettings Settings => _service.Current;

    private void Update(Action<AppSettings> change)
    {
        try
        {
            _service.Update(change);
        }
        catch (Exception ex)
        {
            Log.Error("Configuración: no se pudo guardar", ex);
        }
    }

    private void Build()
    {
        _page.Children.Clear();
        var s = Settings;
        _page.Children.Add(Heading(Strings.SettingsTitle, 26, AutomationHeadingLevel.Level1));
        _page.Children.Add(new TextBlock { Text = Strings.SettingsSavedHint, Opacity = 0.7 });

        // ---------------------------------------------------------------- General
        Section(Strings.SectionGeneral);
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
        _page.Children.Add(StartupOption.Create());
        _page.Children.Add(TextButton(Strings.UsePrintScreen, PrintScreenKey.OpenWindowsSetting));

        // ---------------------------------------------------------------- Atajos
        Section(Strings.SectionHotkeys);
        _page.Children.Add(_hotkeys);
        BuildHotkeys();

        // ---------------------------------------------------------------- Captura
        Section(Strings.SectionCapture);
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
        Section(Strings.SectionSaving);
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
        _page.Children.Add(Hint(Strings.TemplateTokens));
        _page.Children.Add(_templatePreview);
        UpdatePreview();

        AddCombo(Strings.Format, [Strings.FormatPng, Strings.FormatJpeg, Strings.FormatWebP, Strings.FormatBmp], (int)s.SaveFormat, i =>
        {
            Update(x => x.SaveFormat = (ExportFormat)i);
            UpdatePreview();
        }, 240);
        AddNumber(Strings.JpegQualityOption, s.JpegQuality, 1, 100, (x, v) => x.JpegQuality = v);
        AddNumber(Strings.WebPQualityOption, s.WebPQuality, 1, 100, (x, v) => x.WebPQuality = v);
        AddCheck(Strings.AutoSaveOption, s.AutoSave, (x, v) => x.AutoSave = v);

        // ---------------------------------------------------------------- Historial
        Section(Strings.SettingsHistory);
        AddCheck(Strings.HistoryEnabled, s.HistoryEnabled, (x, v) => x.HistoryEnabled = v);
        _page.Children.Add(Hint(Strings.HistoryPrivacy));
        AddNumber(Strings.HistoryMaxItems, s.HistoryMaxItems, 1, 10000, (x, v) => x.HistoryMaxItems = v);
        AddNumber(Strings.HistoryMaxMegabytes, s.HistoryMaxMegabytes, 10, 100000, (x, v) => x.HistoryMaxMegabytes = v);
        _page.Children.Add(TextButton(Strings.History, () => UiProcess.Start(UiProcess.History)));

        // ---------------------------------------------------------------- Editor
        Section(Strings.SectionEditor);
        AddCheck(Strings.ApplyToNewCaptures + " (" + Strings.Frame.ToLowerInvariant() + ")", s.Editor.Presentation.ApplyByDefault,
            (x, v) => x.Editor.Presentation.ApplyByDefault = v);
        _page.Children.Add(TextButton(Strings.ResetToolStyles, () => Update(x => x.Editor.Tools.Clear())));

        // ---------------------------------------------------------------- Acerca de
        Section(Strings.SectionAbout);
        _page.Children.Add(new TextBlock { Text = $"SnapTools {AppInfo.Version} · {Strings.LicenseName}" });
        if (UpdateCheck.IsAvailable) AddUpdates();
        _page.Children.Add(Hint(Strings.PrivacySummary));
        _page.Children.Add(Hint(AppPaths.IsPortable ? Strings.PortableData(AppPaths.DataDirectory) : Strings.UserData(AppPaths.DataDirectory)));
        _page.Children.Add(Horizontal(8,
            TextButton(Strings.OpenDataFolder, () => OpenFolder(AppPaths.DataDirectory)),
            TextButton(Strings.OpenLogFolder, () => OpenFolder(AppPaths.LogDirectory)),
            TextButton(Strings.ShowWelcome, () => UiProcess.Start(UiProcess.Welcome))));
    }

    /// <summary>Búsqueda semanal de versiones nuevas y botón para buscar ahora.</summary>
    private void AddUpdates()
    {
        AddCheck(Strings.CheckForUpdates, Settings.CheckForUpdates, (x, v) => x.CheckForUpdates = v);
        var result = new TextBlock { TextWrapping = TextWrapping.Wrap };
        string? found = UpdateCheck.IsNewer(Settings.AvailableUpdate) ? Settings.AvailableUpdate : null;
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
            if (version is not null)
            {
                Update(x =>
                {
                    x.LastUpdateCheck = DateTime.UtcNow;
                    x.AvailableUpdate = version.Length > 0 ? version : null;
                });
            }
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
        _page.Children.Add(Horizontal(8, search, install, view));
        _page.Children.Add(result);
    }

    private static void OpenFolder(string path)
    {
        Directory.CreateDirectory(path);
        Shell32.ShellExecuteW(0, "open", path, null, null, SW.SHOWNORMAL);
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
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            row.Children.Add(new TextBlock { Text = Strings.HotkeyName(action), Width = 230, VerticalAlignment = VerticalAlignment.Center });
            for (int i = 0; i < keys.Count; i++) row.Children.Add(Recorder(action, keys[i], i));
            if (keys.Count < 2) row.Children.Add(Recorder(action, null, keys.Count));
            _hotkeys.Children.Add(row);
        }
        _hotkeys.Children.Add(TextButton(Strings.ResetDefaults, () =>
        {
            Update(x => x.Hotkeys = AppSettings.DefaultHotkeys());
            BuildHotkeys();
        }));
    }

    /// <summary>
    /// Mientras se graba un atajo, el residente suelta los suyos: si no, pulsar uno que ya existe haría
    /// una captura en vez de grabarse. En segundo plano: si no hay residente, tarda en saberse.
    /// </summary>
    private static void PauseHotkeys(bool pause) =>
        _ = Task.Run(() => SingleInstance.SendToPrimary(["--hotkeys", pause ? "pause" : "resume"], timeoutMs: 500));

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

    private void Section(string title)
    {
        var heading = Heading(title, 18, AutomationHeadingLevel.Level2);
        heading.Margin = new Thickness(0, 18, 0, 2);
        _page.Children.Add(heading);
    }

    private static TextBlock Hint(string text) => new() { Text = text, Opacity = 0.7, FontSize = 12, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };

    private void AddRow(string label, UIElement control) => _page.Children.Add(Horizontal(12,
        new TextBlock { Text = label, Width = 200, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap }, control));

    private void AddCombo(string label, IReadOnlyList<string> items, int selected, Action<int> onChange, double width = 180) =>
        AddRow(label, Combo(label, items, selected, onChange, width));

    private void AddNumber(string label, int value, int min, int max, Action<AppSettings, int> set) =>
        AddRow(label, Number(label, value, min, max, v => Update(x => set(x, (int)v))).View);

    private void AddCheck(string text, bool value, Action<AppSettings, bool> set) =>
        _page.Children.Add(Check(text, value, v => Update(x => set(x, v))));
}
