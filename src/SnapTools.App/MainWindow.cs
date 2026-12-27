using System.Globalization;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using SnapTools.Capture;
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
    public const double DefaultWidth = 560, DefaultHeight = 272;

    private static readonly (CaptureKind Kind, string Glyph)[] s_kinds =
    [
        (CaptureKind.Region, "\uF407"),
        (CaptureKind.Window, "\uE737"),
        (CaptureKind.Screen, "\uE7F4"),
        (CaptureKind.AllScreens, "\uEBC6"),
    ];

    private static readonly int[] s_delays = [0, 3, 5, 10];

    private const double MinTileHeight = 92, MaxTileHeight = 240, MaxPageWidth = 800;

    private readonly SettingsService _service;
    private readonly bool _severalMonitors = Monitors.GetAll().Count > 1;
    private readonly TextBlock _hint = new() { FontSize = 12, Opacity = 0.75, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly Dictionary<CaptureKind, ToggleButton> _kinds = [];
    private readonly Dictionary<int, ToggleButton> _delays = [];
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
        var start = new Button
        {
            Content = Horizontal(8, Icon("\uE710"), new TextBlock { Text = Strings.NewCapture, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold }),
            Height = 40,
            MinWidth = 132,
        }.Accent().Tip(Strings.NewCaptureTip);
        start.Click += (_, _) => Capture();

        // Qué capturar: una tarjeta por tipo.
        _kinds.Clear();
        var icons = new List<FontIcon>();
        var kinds = new Grid { ColumnSpacing = 8, RowSpacing = 8 }.Named(Strings.WhatToCapture);
        foreach (var (kind, glyph) in _severalMonitors ? s_kinds : s_kinds[..3])
        {
            var name = Strings.CaptureKindName(kind);
            var content = new StackPanel { Spacing = 10 };
            var icon = Icon(glyph, 24);
            content.Children.Add(icon);
            content.Children.Add(new TextBlock { Text = name, FontSize = 12, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center });
            var tile = Option(content, $"{Strings.WhatToCapture}: {name}", () => Update(s => s.MainCaptureKind = kind));
            tile.SoftChecked();
            tile.HorizontalAlignment = HorizontalAlignment.Stretch;
            tile.Height = MinTileHeight;
            tile.CornerRadius = new CornerRadius(8);
            Grid.SetColumn(tile, kinds.ColumnDefinitions.Count);
            kinds.Columns(Star);
            kinds.Children.Add(tile);
            _kinds[kind] = tile;
            icons.Add(icon);
        }

        // Segundos de espera.
        _delays.Clear();
        var delays = Horizontal(2);
        var clock = Icon("\uE916");
        clock.Opacity = 0.75;
        clock.Margin = new Thickness(8, 0, 6, 0);
        delays.Children.Add(clock);
        foreach (int delay in s_delays)
        {
            var option = Option(new TextBlock { Text = delay == 0 ? "0" : $"{delay} s" }, Strings.DelayTip(delay), () => Update(s => s.MainDelaySeconds = delay)).Subtle().SoftChecked(outlined: false);
            option.MinWidth = 40;
            option.Height = 30;
            option.Padding = new Thickness(8, 0, 8, 0);
            delays.Children.Add(option);
            _delays[delay] = option;
        }
        var delayCard = Card(delays, 4);
        delayCard.HorizontalAlignment = HorizontalAlignment.Left;

        var text = new Button { Content = Icon("\uE8D2"), Height = 40, Width = 44, Padding = new Thickness(0) };
        text.Tip(Strings.ExtractTextFromScreen);
        text.Click += (_, _) => Capture(UiProcess.Ocr);

        var actions = new Grid { ColumnSpacing = 8 }.Columns(Star, GridLength.Auto, GridLength.Auto);
        Grid.SetColumn(text, 1);
        Grid.SetColumn(start, 2);
        actions.Children.Add(delayCard);
        actions.Children.Add(text);
        actions.Children.Add(start);

        // Al cambiar de idioma se rehace todo: el texto sale antes de su panel anterior.
        (_hint.Parent as Panel)?.Children.Clear();
        var page = new StackPanel { Spacing = 16, Padding = new Thickness(20, 8, 20, 16), VerticalAlignment = VerticalAlignment.Center };
        page.Children.Add(kinds);
        page.Children.Add(actions);
        page.Children.Add(_hint);
        var scroller = VerticalScroller(page);
        Grid.SetRow(scroller, 1);

        // Acoplada o agrandada, las tarjetas crecen hasta un tope. Si la ventana es alta, van una debajo de otra para llenarla.
        bool stacked = false;
        void Fit()
        {
            if (scroller.ActualHeight <= 0 || page.ActualHeight <= 0) return;
            page.Width = Math.Min(scroller.ActualWidth, MaxPageWidth); // con MaxWidth, el ScrollViewer la descentra
            double free = scroller.ActualHeight - (page.ActualHeight - kinds.ActualHeight);
            int count = _kinds.Count;
            double each = (free - (count - 1) * kinds.RowSpacing) / count;
            bool stack = each >= MinTileHeight && scroller.ActualHeight > scroller.ActualWidth * 0.8;
            if (stack != stacked)
            {
                stacked = stack;
                kinds.ColumnDefinitions.Clear();
                kinds.RowDefinitions.Clear();
                int i = 0;
                foreach (var tile in _kinds.Values)
                {
                    if (stack) kinds.Rows(GridLength.Auto);
                    else kinds.Columns(Star);
                    Grid.SetRow(tile, stack ? i : 0);
                    Grid.SetColumn(tile, stack ? 0 : i);
                    i++;
                }
            }
            double height = Math.Clamp(Math.Floor(stack ? each : free), MinTileHeight, MaxTileHeight);
            foreach (var tile in _kinds.Values) tile.Height = height;
            foreach (var icon in icons) icon.FontSize = Math.Clamp(Math.Round(height / 5), 24, 40);
        }
        scroller.SizeChanged += (_, _) => Fit();
        page.SizeChanged += (_, _) => Fit(); // el texto de abajo puede ocupar más líneas

        var root = new Grid().Rows(GridLength.Auto, Star);
        root.Children.Add(TitleBar(this, new TextBlock { Text = Strings.MainTitle }, right: MoreButton()));
        root.Children.Add(scroller);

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

    /// <summary>Botón que se queda marcado: el elegido entre varios. Con AOT, los elementos de radio de WinUI cierran la app.</summary>
    private ToggleButton Option(UIElement content, string name, Action choose)
    {
        var button = new ToggleButton { Content = content }.Tip(name);
        button.Click += (_, _) =>
        {
            choose();
            Refresh(); // pulsar el que ya estaba elegido no lo desmarca
        };
        return button;
    }

    private Button MoreButton()
    {
        var menu = new MenuFlyout();
        menu.Items.Add(MenuItem(Strings.OpenImage, "\uE8E5", () =>
        {
            if (ImageFileDialog.Pick(Hwnd, QuickSave.Folder(_service.Current)) is { } path) UiProcess.Start(UiProcess.Open, path);
        }));
        menu.Items.Add(MenuItem(Strings.PasteFromClipboard, "\uE77F", () => UiProcess.SendToResident(UiProcess.Paste)));
        menu.Items.Add(MenuItem(Strings.History, "\uE81C", () => UiProcess.Start(UiProcess.History)));
        menu.Items.Add(MenuItem(Strings.OpenCaptureFolder, "\uE838", () => ShellDialogs.OpenFolder(QuickSave.Folder(_service.Current))));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(MenuItem(Strings.Settings, "\uE713", () => UiProcess.Start(UiProcess.Settings)));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(MenuItem(Strings.ExitApp, "\uE7E8", () =>
        {
            _exiting = true;
            SingleInstance.SendToPrimary([UiProcess.Exit]);
            Close();
        }));
        var more = new Button { Content = Icon("\uE712"), Flyout = menu };
        return more.Subtle().Tip(Strings.More);
    }

    private void Capture() => Capture(Kind switch
    {
        CaptureKind.Window => UiProcess.Window,
        CaptureKind.Screen => UiProcess.Screen,
        CaptureKind.AllScreens => UiProcess.AllScreens,
        _ => UiProcess.Region,
    });

    /// <param name="kind">Como en <c>--capture</c>.</param>
    private void Capture(string kind)
    {
        _capturing = true;
        WindowActivation.MinimizeNow(Hwnd); // si no, saldría en la captura
        UiProcess.SendToResident(UiProcess.MainCapture, Hwnd.ToString(CultureInfo.InvariantCulture), kind,
            _service.Current.MainDelaySeconds.ToString(CultureInfo.InvariantCulture));
    }

    private void Update(Action<AppSettings> change) => _service.TryUpdate(change, "Ventana principal");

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
        foreach (var (kind, button) in _kinds) button.IsChecked = kind == Kind;
        foreach (var (delay, button) in _delays) button.IsChecked = delay == settings.MainDelaySeconds;
        _hint.Text = Shortcut(settings) is { } keys ? Strings.MainHint(keys) : Strings.MainHintNoShortcut;
        ApplyTheme(this, (FrameworkElement)Content, settings.Theme);
    }

    /// <summary>Atajo para capturar una región. Impr Pant sola, la última: Windows 11 suele reservarla para Recortes.</summary>
    private static string? Shortcut(AppSettings settings) =>
        settings.HotkeysFor(HotkeyAction.CaptureRegion)
            .OrderBy(h => h.IsPlainPrintScreen)
            .Select(h => h.ToDisplayString())
            .FirstOrDefault();
}
