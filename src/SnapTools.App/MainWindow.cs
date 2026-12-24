using System.Globalization;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using SnapTools.Capture;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.Imaging;
using SnapTools.Core.Input;
using SnapTools.Core.Localization;
using SnapTools.Core.Settings;
using SnapTools.Interop;
using SnapTools.Services.Export;
using SnapTools.Services.Ipc;
using SnapTools.Services.Settings;
using Windows.System;
using static SnapTools.Editor.UiKit;

namespace SnapTools.App;

/// <summary>
/// Ventana principal (<c>--main</c>): lo que se ve al abrir SnapTools. Elige qué capturar y con qué
/// retardo, y deja a mano el historial y la configuración. La captura la hace el residente.
/// </summary>
public sealed class MainWindow : Window
{
    public const double DefaultWidth = 540, DefaultHeight = 240;

    private static readonly (CaptureKind Kind, string Glyph)[] s_kinds =
    [
        (CaptureKind.Region, "\uF407"),
        (CaptureKind.Window, "\uE737"),
        (CaptureKind.Screen, "\uE7F4"),
        (CaptureKind.AllScreens, "\uEBC6"),
    ];

    private static readonly int[] s_delays = [0, 3, 5, 10];

    private readonly SettingsService _service;
    private readonly bool _severalMonitors = Monitors.GetAll().Count > 1;
    private readonly TextBlock _hint = new() { FontSize = 16, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
    private readonly TextBlock _summary = new() { Opacity = 0.7, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
    private Button _kindButton = null!, _delayButton = null!;
    private string _language;
    private bool _capturing, _exiting;

    public MainWindow(SettingsService service)
    {
        _service = service;
        _language = service.Current.Language;
        Title = Strings.MainTitle;
        SystemBackdrop = new MicaBackdrop();
        if (AppWindow.Presenter is OverlappedPresenter presenter) presenter.IsMaximizable = false;
        Build();
        service.WatchForExternalChanges();
        service.Changed += OnSettingsChanged;
        Activated += (_, e) =>
        {
            if (e.WindowActivationState != WindowActivationState.Deactivated) _capturing = false; // ha vuelto: se canceló
        };
        AppWindow.Closing += (_, _) =>
        {
            // Minimizada durante una captura: la cierra el residente para dejar el sitio al editor.
            if (_exiting || (_capturing && User32.IsIconic(Hwnd))) return;
            SingleInstance.SendToPrimary([UiProcess.MainClosed]); // sin residente no hay nada que cerrar
        };
    }

    private nint Hwnd => WinRT.Interop.WindowNative.GetWindowHandle(this);

    /// <summary>El tipo elegido. "Todos los monitores" no se ofrece si solo hay uno: sería lo mismo que la pantalla.</summary>
    private CaptureKind Kind => _service.Current.MainCaptureKind is CaptureKind.AllScreens && !_severalMonitors
        ? CaptureKind.Screen
        : _service.Current.MainCaptureKind;

    private void Build()
    {
        var start = new Button { Content = Horizontal(8, Icon("\uE710"), new TextBlock { Text = Strings.NewCapture }) };
        start.Tip(Strings.NewCaptureTip);
        start.Click += (_, _) => Capture();

        _kindButton = Choice(_severalMonitors ? s_kinds : s_kinds[..3], k => k.Glyph, k => Strings.CaptureKindName(k.Kind),
            k => k.Kind == Kind, k => Update(s => s.MainCaptureKind = k.Kind));
        _delayButton = Choice(s_delays, _ => null, Strings.DelayName,
            d => d == _service.Current.MainDelaySeconds, d => Update(s => s.MainDelaySeconds = d));

        var text = new Button { Content = Icon("\uE8D2") };
        text.Tip(Strings.ExtractTextFromScreen);
        text.Click += (_, _) => Capture("ocr");

        var toolbar = new Grid { Padding = new Thickness(12, 8, 12, 8) };
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        toolbar.Children.Add(HorizontalScroller(Horizontal(8, start, _kindButton, _delayButton, text)));
        var more = MoreButton();
        foreach (var button in new[] { start, _kindButton, _delayButton, text, more }) button.Height = 34; // con texto o sin él
        Grid.SetColumn(more, 1);
        toolbar.Children.Add(more);

        // Al cambiar de idioma se rehace todo: los textos salen antes de su panel anterior.
        (_hint.Parent as Panel)?.Children.Clear();
        var message = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(24, 0, 24, 16) };
        message.Children.Add(_hint);
        message.Children.Add(_summary);
        Grid.SetRow(message, 1);

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.Children.Add(toolbar);
        root.Children.Add(message);

        var shortcut = new KeyboardAccelerator { Key = VirtualKey.N, Modifiers = VirtualKeyModifiers.Control };
        shortcut.Invoked += (_, e) =>
        {
            e.Handled = true;
            Capture();
        };
        root.KeyboardAccelerators.Add(shortcut);
        root.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;

        Content = root;
        root.Loaded += (_, _) => start.Focus(FocusState.Programmatic);
        Refresh();
    }

    /// <summary>Botón con una lista de la que se elige uno. La marca es un icono normal: con AOT, los elementos de radio de WinUI cierran la app.</summary>
    private static Button Choice<T>(IReadOnlyList<T> options, Func<T, string?> glyph, Func<T, string> name, Func<T, bool> isCurrent, Action<T> choose)
    {
        var menu = new MenuFlyout();
        foreach (var option in options)
        {
            var item = new MenuFlyoutItem { Text = name(option) };
            item.Click += (_, _) => choose(option);
            menu.Items.Add(item);
        }
        menu.Opening += (_, _) =>
        {
            for (int i = 0; i < options.Count; i++)
            {
                var icon = isCurrent(options[i]) ? "\uE73E" : glyph(options[i]);
                ((MenuFlyoutItem)menu.Items[i]).Icon = icon is null ? null : new FontIcon { Glyph = icon };
            }
        };
        return new Button { Flyout = menu };
    }

    private Button MoreButton()
    {
        var menu = new MenuFlyout();
        menu.Items.Add(MenuItem(Strings.OpenImage, "\uE8E5", () =>
        {
            if (ImageFileDialog.Pick(Hwnd, QuickSave.Folder(_service.Current)) is { } path) UiProcess.Start(UiProcess.Open, path);
        }));
        menu.Items.Add(MenuItem(Strings.PasteFromClipboard, "\uE77F", () => UiProcess.SendToResident("--paste")));
        menu.Items.Add(MenuItem(Strings.History, "\uE81C", () => UiProcess.Start(UiProcess.History)));
        menu.Items.Add(MenuItem(Strings.OpenCaptureFolder, "\uE838", OpenCaptureFolder));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(MenuItem(Strings.Settings, "\uE713", () => UiProcess.Start(UiProcess.Settings)));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(MenuItem(Strings.ExitApp, "\uE7E8", () =>
        {
            _exiting = true;
            SingleInstance.SendToPrimary(["--exit"]);
            Close();
        }));
        var more = new Button { Content = Icon("\uE712"), Flyout = menu };
        return more.Tip(Strings.More);
    }

    private void OpenCaptureFolder()
    {
        var folder = QuickSave.Folder(_service.Current);
        Directory.CreateDirectory(folder);
        Shell32.ShellExecuteW(0, "open", folder, null, null, SW.SHOWNORMAL);
    }

    private void Capture() => Capture(Kind switch
    {
        CaptureKind.Window => "window",
        CaptureKind.Screen => "screen",
        CaptureKind.AllScreens => "all",
        _ => "region",
    });

    /// <param name="kind">Como en <c>--capture</c>.</param>
    private void Capture(string kind)
    {
        _capturing = true;
        WindowActivation.MinimizeNow(Hwnd); // si no, saldría en la captura
        UiProcess.SendToResident(UiProcess.MainCapture, Hwnd.ToString(CultureInfo.InvariantCulture), kind,
            _service.Current.MainDelaySeconds.ToString(CultureInfo.InvariantCulture));
    }

    private void Update(Action<AppSettings> change)
    {
        try
        {
            _service.Update(change);
        }
        catch (Exception ex)
        {
            Log.Error("Ventana principal: no se pudo guardar", ex);
        }
    }

    private void OnSettingsChanged(AppSettings settings)
    {
        if (settings.Language != _language)
        {
            _language = settings.Language;
            Strings.SetLanguage(_language);
            Build();
        }
        else
        {
            Refresh();
        }
    }

    private void Refresh()
    {
        var settings = _service.Current;
        int delay = settings.MainDelaySeconds;
        var kindName = Strings.CaptureKindName(Kind);
        var glyph = s_kinds.First(k => k.Kind == Kind).Glyph;

        _kindButton.Content = Horizontal(8, Icon(glyph), Icon("\uE70D", 10));
        Describe(_kindButton, $"{Strings.WhatToCapture}: {kindName}");
        var clock = Horizontal(8, Icon("\uE916"));
        if (delay > 0) clock.Children.Add(new TextBlock { Text = $"{delay} s" });
        clock.Children.Add(Icon("\uE70D", 10));
        _delayButton.Content = clock;
        Describe(_delayButton, Strings.DelayTip(delay));

        _hint.Text = Shortcut(settings) is { } keys ? Strings.MainHint(keys) : Strings.MainHintNoShortcut;
        _summary.Text = delay == 0 ? kindName : $"{kindName} · {Strings.DelaySummary(delay)}";
        ApplyTheme(this, (FrameworkElement)Content, settings.Theme);
    }

    private static void Describe(Button button, string text) => button.Named(text).Tip(text);

    /// <summary>Atajo para capturar una región. Impr Pant sola, la última: Windows 11 suele reservarla para Recortes.</summary>
    private static string? Shortcut(AppSettings settings) =>
        (settings.Hotkeys.GetValueOrDefault(HotkeyAction.CaptureRegion) ?? [])
            .Select(k => Hotkey.TryParse(k, out var hotkey) ? hotkey : (Hotkey?)null)
            .OfType<Hotkey>()
            .OrderBy(h => h.Key == VK.SNAPSHOT && h.Modifiers == 0)
            .Select(h => h.ToDisplayString())
            .FirstOrDefault();
}
