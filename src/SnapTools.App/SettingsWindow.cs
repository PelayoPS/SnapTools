using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.Document;
using SnapTools.Core.Imaging;
using SnapTools.Core.Input;
using SnapTools.Core.Localization;
using SnapTools.Core.Settings;
using SnapTools.Editor;
using SnapTools.Interop;
using SnapTools.Services.Export;
using SnapTools.Services.Hotkeys;
using SnapTools.Services.Settings;
using SnapTools.Services.Storage;
using Windows.Graphics;
using Windows.System;

namespace SnapTools.App;

/// <summary>
/// Ventana de configuración (T3.9, QOL-02). Corre en el proceso de UI (<c>--settings</c>) y
/// escribe settings.json; el residente vigila el archivo y aplica los cambios (atajos incluidos)
/// sin reiniciar. Solo usa controles verificados con Native AOT (ADR-014): sin NavigationView,
/// ToggleSwitch ni NumberBox.
/// </summary>
public sealed class SettingsWindow : Window
{
    private readonly SettingsService _service;
    private readonly Grid _root = new();
    private readonly StackPanel _page = new() { Spacing = 8, Padding = new Thickness(28, 20, 28, 28), MaxWidth = 720, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _templatePreview = new() { Opacity = 0.7, FontSize = 12, TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _hotkeys = new() { Spacing = 6 };

    public SettingsWindow(SettingsService service)
    {
        _service = service;
        Title = Strings.SettingsTitle;
        SystemBackdrop = new MicaBackdrop();

        _root.Children.Add(new ScrollViewer { Content = _page });
        Content = _root;
        Build();
        ApplyTheme(Settings.Theme);
    }

    private AppSettings Settings => _service.Current;

    /// <summary>Tamaño fijo en píxeles lógicos, centrado en el monitor del cursor.</summary>
    public void Place(RectInt32 workArea, double scale)
    {
        int w = (int)(760 * scale), h = (int)Math.Min(820 * scale, workArea.Height * 0.9);
        AppWindow.MoveAndResize(new RectInt32(workArea.X + (workArea.Width - w) / 2, workArea.Y + (workArea.Height - h) / 2, w, h));
    }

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
        _page.Children.Add(new TextBlock { Text = Strings.SettingsTitle, FontSize = 26, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        _page.Children.Add(new TextBlock { Text = Strings.SettingsSavedHint, Opacity = 0.7 });

        // ---------------------------------------------------------------- General
        Section(Strings.SectionGeneral);
        Row(Strings.Language, Combo([Strings.LanguageSystem, "Español", "English"], s.Language switch { "es" => 1, "en" => 2, _ => 0 }, i =>
        {
            Update(x => x.Language = i switch { 1 => "es", 2 => "en", _ => "system" });
            Strings.SetLanguage(Settings.Language);
            Title = Strings.SettingsTitle;
            DispatcherQueue.TryEnqueue(Build);
        }));
        Row(Strings.Theme, Combo([Strings.ThemeSystem, Strings.ThemeLight, Strings.ThemeDark], s.Theme switch { "light" => 1, "dark" => 2, _ => 0 }, i =>
        {
            var theme = i switch { 1 => "light", 2 => "dark", _ => "system" };
            Update(x => x.Theme = theme);
            ApplyTheme(theme);
        }));
        _page.Children.Add(Check(Strings.ShowNotificationsOption, s.ShowNotifications, v => Update(x => x.ShowNotifications = v)));
        _page.Children.Add(LinkButton(Strings.UsePrintScreen, PrintScreenKey.OpenWindowsSetting));

        // ---------------------------------------------------------------- Atajos
        Section(Strings.SectionHotkeys);
        _page.Children.Add(_hotkeys);
        BuildHotkeys();

        // ---------------------------------------------------------------- Captura
        Section(Strings.SectionCapture);
        Row(Strings.AfterCapture, Combo([Strings.AfterOpenEditor, Strings.AfterCopy, Strings.AfterSave, Strings.AfterCopyAndSave], (int)s.AfterCapture,
            i => Update(x => x.AfterCapture = (AfterCaptureAction)i), 240));
        Row(Strings.TimerSecondsOption, Num(s.TimerSeconds, 1, 30, v => Update(x => x.TimerSeconds = (int)v)));
        _page.Children.Add(Check(Strings.MagnifierOption, s.ShowMagnifier, v => Update(x => x.ShowMagnifier = v)));
        _page.Children.Add(Check(Strings.ConfirmOnMouseUpOption, s.ConfirmOnMouseUp, v => Update(x => x.ConfirmOnMouseUp = v)));
        _page.Children.Add(Check(Strings.QuickBar, s.ShowQuickBar, v => Update(x => x.ShowQuickBar = v)));
        _page.Children.Add(Check(Strings.SnapToEdges, s.SnapToEdges, v => Update(x => x.SnapToEdges = v)));
        _page.Children.Add(Check(Strings.IncludeCursor, s.IncludeCursor, v => Update(x => x.IncludeCursor = v)));
        _page.Children.Add(Check(Strings.WindowShadow, s.WindowShadow, v => Update(x => x.WindowShadow = v)));

        // ---------------------------------------------------------------- Guardado
        Section(Strings.SectionSaving);
        var folder = new TextBox { Text = string.IsNullOrWhiteSpace(s.SaveFolder) ? AppPaths.DefaultSaveFolder : s.SaveFolder, Width = 300, IsReadOnly = true };
        var browse = new Button { Content = Strings.Browse };
        browse.Click += (_, _) =>
        {
            if (ShellDialogs.PickFolder(Hwnd, Strings.SaveFolder, folder.Text) is { } picked)
            {
                folder.Text = picked;
                Update(x => x.SaveFolder = picked);
            }
        };
        Row(Strings.SaveFolder, Horizontal(folder, browse));

        var template = new TextBox { Text = s.FileNameTemplate, Width = 300 };
        template.TextChanged += (_, _) =>
        {
            Update(x => x.FileNameTemplate = template.Text);
            UpdatePreview();
        };
        Row(Strings.FileNameTemplate, template);
        _page.Children.Add(new TextBlock { Text = Strings.TemplateTokens, Opacity = 0.7, FontSize = 12, TextWrapping = TextWrapping.Wrap });
        _page.Children.Add(_templatePreview);
        UpdatePreview();

        Row(Strings.Format, Combo([Strings.FormatPng, Strings.FormatJpeg, Strings.FormatWebP, Strings.FormatBmp], (int)s.SaveFormat, i =>
        {
            Update(x => x.SaveFormat = (ExportFormat)i);
            UpdatePreview();
        }, 240));
        Row(Strings.JpegQualityOption, Num(s.JpegQuality, 1, 100, v => Update(x => x.JpegQuality = (int)v)));
        Row(Strings.WebPQualityOption, Num(s.WebPQuality, 1, 100, v => Update(x => x.WebPQuality = (int)v)));
        _page.Children.Add(Check(Strings.AutoSaveOption, s.AutoSave, v => Update(x => x.AutoSave = v)));

        // ---------------------------------------------------------------- Historial (QOL-06)
        Section(Strings.SettingsHistory);
        _page.Children.Add(Check(Strings.HistoryEnabled, s.HistoryEnabled, v => Update(x => x.HistoryEnabled = v)));
        Row(Strings.HistoryMaxItems, Num(s.HistoryMaxItems, 1, 10000, v => Update(x => x.HistoryMaxItems = (int)v)));
        Row(Strings.HistoryMaxMegabytes, Num(s.HistoryMaxMegabytes, 10, 100000, v => Update(x => x.HistoryMaxMegabytes = (int)v)));
        var openHistory = new Button { Content = Strings.History };
        openHistory.Click += (_, _) => EditorHost.StartUiProcess("--history");
        _page.Children.Add(openHistory);

        // ---------------------------------------------------------------- Editor
        Section(Strings.SectionEditor);
        _page.Children.Add(Check(Strings.ApplyToNewCaptures + " (" + Strings.Frame.ToLowerInvariant() + ")", s.Editor.Presentation.ApplyByDefault,
            v => Update(x => x.Editor.Presentation.ApplyByDefault = v)));
        var resetStyles = new Button { Content = Strings.ResetToolStyles };
        resetStyles.Click += (_, _) => Update(x => x.Editor.Tools.Clear());
        _page.Children.Add(resetStyles);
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
            for (int i = 0; i < keys.Count; i++)
            {
                int index = i;
                row.Children.Add(Recorder(action, keys[i], index));
            }
            if (keys.Count < 2) row.Children.Add(Recorder(action, null, keys.Count));
            _hotkeys.Children.Add(row);
        }
        var reset = new Button { Content = Strings.ResetDefaults };
        reset.Click += (_, _) =>
        {
            Update(x => x.Hotkeys = AppSettings.DefaultHotkeys());
            BuildHotkeys();
        };
        _hotkeys.Children.Add(reset);
    }

    /// <summary>
    /// Botón que graba una combinación: al pulsarlo escucha el teclado. Esc cancela,
    /// Retroceso borra. Si la combinación ya la usa otra acción, se avisa y no se guarda.
    /// </summary>
    private Button Recorder(HotkeyAction action, string? current, int index)
    {
        string Display() => current is not null && Hotkey.TryParse(current, out var hk) ? hk.ToString() : (current is null ? Strings.AddHotkey : current);
        var button = new Button { Content = Display(), MinWidth = 130 };
        bool recording = false;

        void Stop(string? text = null)
        {
            recording = false;
            button.Content = text ?? Display();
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

            var hotkey = new Hotkey(mods, (int)key).ToString();
            var owner = Settings.Hotkeys.Where(p => p.Key != action && p.Value.Any(v => Same(v, hotkey))).Select(p => (HotkeyAction?)p.Key).FirstOrDefault();
            if (owner is { } other)
            {
                Stop($"{hotkey} — {Strings.HotkeyInUse(Strings.HotkeyName(other))}");
                return;
            }
            Stop(hotkey);
            Commit(hotkey);
        }

        button.Click += (_, _) =>
        {
            recording = true;
            button.Content = Strings.RecordHotkey;
        };
        button.LostFocus += (_, _) => { if (recording) Stop(); };
        button.PreviewKeyDown += (_, e) => OnKey(e);
        // Impr Pant solo llega como KeyUp.
        button.PreviewKeyUp += (_, e) => { if (e.Key == VirtualKey.Snapshot) OnKey(e); };
        return button;
    }

    private static bool Same(string a, string b) =>
        Hotkey.TryParse(a, out var x) && Hotkey.TryParse(b, out var y) && x == y;

    private static bool IsDown(VirtualKey key) =>
        InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

    // ---------------------------------------------------------------- Utilidades de UI

    private nint Hwnd => Win32Interop.GetWindowFromWindowId(AppWindow.Id);

    private void Section(string title) =>
        _page.Children.Add(new TextBlock { Text = title, FontSize = 18, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Margin = new Thickness(0, 18, 0, 2) });

    private void Row(string label, UIElement control)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        row.Children.Add(new TextBlock { Text = label, Width = 200, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
        row.Children.Add(control);
        _page.Children.Add(row);
    }

    private static StackPanel Num(double value, double min, double max, Action<double> onChange)
    {
        var input = new NumberInput(value, min, max);
        input.ValueChanged += onChange;
        return input.View;
    }

    private static StackPanel Horizontal(params UIElement[] items)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var item in items) panel.Children.Add(item);
        return panel;
    }

    private static ComboBox Combo(IReadOnlyList<string> items, int selected, Action<int> onChange, double width = 180)
    {
        var combo = new ComboBox { Width = width };
        foreach (var item in items) combo.Items.Add(item);
        combo.SelectedIndex = Math.Clamp(selected, 0, items.Count - 1);
        combo.SelectionChanged += (_, _) => { if (combo.SelectedIndex >= 0) onChange(combo.SelectedIndex); };
        return combo;
    }

    private static CheckBox Check(string text, bool value, Action<bool> onChange)
    {
        var check = new CheckBox { Content = text, IsChecked = value };
        check.Click += (_, _) => onChange(check.IsChecked == true);
        return check;
    }

    private static Button LinkButton(string text, Action onClick)
    {
        var button = new Button { Content = text };
        button.Click += (_, _) => onClick();
        return button;
    }

    private void ApplyTheme(string theme)
    {
        _root.RequestedTheme = theme switch { "light" => ElementTheme.Light, "dark" => ElementTheme.Dark, _ => ElementTheme.Default };
        AppWindow.TitleBar.PreferredTheme = theme switch { "light" => TitleBarTheme.Light, "dark" => TitleBarTheme.Dark, _ => TitleBarTheme.UseDefaultAppMode };
    }
}
