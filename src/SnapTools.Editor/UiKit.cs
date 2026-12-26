using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace SnapTools.Editor;

/// <summary>
/// Piezas comunes a las ventanas de WinUI (editor, configuración, historial y bienvenida). Solo usa
/// controles verificados con Native AOT y da a cada uno un nombre para el lector de
/// pantalla.
/// </summary>
public static class UiKit
{
    /// <summary>Tema de contraste de Windows: no se imponen colores propios. Lo fija el proceso al arrancar.</summary>
    public static bool HighContrast { get; set; }

    // ---------------------------------------------------------------- Accesibilidad

    public static T Named<T>(this T element, string name) where T : DependencyObject
    {
        AutomationProperties.SetName(element, name);
        return element;
    }

    /// <summary>Texto de ayuda al pasar el ratón; si el control no tiene nombre propio, también es su nombre.</summary>
    public static T Tip<T>(this T element, string text) where T : DependencyObject
    {
        ToolTipService.SetToolTip(element, text);
        if (string.IsNullOrEmpty(AutomationProperties.GetName(element))) AutomationProperties.SetName(element, text);
        return element;
    }

    /// <summary>El lector de pantalla lee <paramref name="text"/> sin mover el foco.</summary>
    public static void Announce(FrameworkElement source, string text)
    {
        if (text.Length == 0) return;
        var peer = FrameworkElementAutomationPeer.FromElement(source) ?? FrameworkElementAutomationPeer.CreatePeerForElement(source);
        peer?.RaiseNotificationEvent(AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.ImportantMostRecent, text, "SnapTools");
    }

    /// <summary>Título de una sección: el lector de pantalla permite saltar de uno a otro.</summary>
    public static TextBlock Heading(string text, double size, AutomationHeadingLevel level)
    {
        var heading = new TextBlock { Text = text, FontSize = size, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetHeadingLevel(heading, level);
        return heading;
    }

    // ---------------------------------------------------------------- Controles

    public static FontIcon Icon(string glyph, double size = 16) => new() { Glyph = glyph, FontSize = size };

    public static readonly Thickness IconPadding = new(8, 7, 8, 7);

    public static Button IconButton(string glyph, string tooltip, Action onClick, bool small = false)
    {
        var button = new Button { Content = Icon(glyph, small ? 12 : 16), Padding = small ? new Thickness(7, 5, 7, 5) : IconPadding };
        button.Tip(tooltip);
        button.Click += (_, _) => onClick();
        return button;
    }

    public static TextBlock Label(string text) => new() { Text = text, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.8 };

    /// <summary>Línea vertical entre grupos de botones.</summary>
    public static Border Separator() => new()
    {
        Width = 1,
        Margin = new Thickness(4, 6, 4, 6),
        Background = new SolidColorBrush(Windows.UI.Color.FromArgb(60, 128, 128, 128)),
    };

    /// <summary>Tamaño de una fila o columna que ocupa el espacio libre.</summary>
    public static GridLength Star => new(1, GridUnitType.Star);

    public static Grid Rows(this Grid grid, params GridLength[] heights)
    {
        foreach (var height in heights) grid.RowDefinitions.Add(new RowDefinition { Height = height });
        return grid;
    }

    public static Grid Columns(this Grid grid, params GridLength[] widths)
    {
        foreach (var width in widths) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        return grid;
    }

    public static StackPanel Horizontal(double spacing, params UIElement[] items)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = spacing };
        foreach (var item in items) panel.Children.Add(item);
        return panel;
    }

    /// <summary>Página que se desplaza si no cabe; si cabe, sin barra (la de WinUI se ve siempre por defecto).</summary>
    public static ScrollViewer VerticalScroller(UIElement page) => new() { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

    /// <summary>Fila que se desplaza si no cabe. La barra de desplazamiento queda debajo de los controles, no encima.</summary>
    public static ScrollViewer HorizontalScroller(FrameworkElement row)
    {
        const double barHeight = 14;
        var scroller = new ScrollViewer
        {
            Content = row,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollMode = ScrollMode.Auto,
            VerticalScrollMode = ScrollMode.Disabled,
        };
        scroller.RegisterPropertyChangedCallback(ScrollViewer.ComputedHorizontalScrollBarVisibilityProperty, (_, _) =>
            row.Margin = new Thickness(0, 0, 0, scroller.ComputedHorizontalScrollBarVisibility == Visibility.Visible ? barHeight : 0));
        return scroller;
    }

    public static ComboBox Combo(string name, IReadOnlyList<string> items, int selected, Action<int> onChange, double width = double.NaN)
    {
        var combo = new ComboBox { VerticalAlignment = VerticalAlignment.Center, Width = width }.Named(name);
        foreach (var item in items) combo.Items.Add(item);
        combo.SelectedIndex = Math.Clamp(selected, 0, items.Count - 1);
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedIndex >= 0) onChange(combo.SelectedIndex);
        };
        return combo;
    }

    public static CheckBox Check(string text, bool value, Action<bool> onChange)
    {
        var check = new CheckBox { Content = text, IsChecked = value, MinWidth = 0, VerticalAlignment = VerticalAlignment.Center };
        check.Click += (_, _) => onChange(check.IsChecked == true);
        return check;
    }

    public static NumberInput Number(string name, double value, double min, double max, Action<double> onChange)
    {
        var input = new NumberInput(name, value, min, max);
        input.ValueChanged += onChange;
        return input;
    }

    public static Button TextButton(string text, Action onClick)
    {
        var button = new Button { Content = text };
        button.Click += (_, _) => onClick();
        return button;
    }

    public static MenuFlyoutItem MenuItem(string text, string glyph, Action onClick)
    {
        var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
        item.Click += (_, _) => onClick();
        return item;
    }

    /// <summary>
    /// Botón destacado con el color de acento del sistema. No se usa el recurso "AccentButtonStyle":
    /// con Native AOT el diccionario lo devuelve como DependencyObject y el cast a Style falla.
    /// </summary>
    public static Button Accent(this Button button)
    {
        if (HighContrast) return button; // los colores los elige el tema de contraste
        var settings = new Windows.UI.ViewManagement.UISettings();
        var accent = settings.GetColorValue(Windows.UI.ViewManagement.UIColorType.Accent);
        var hover = settings.GetColorValue(Windows.UI.ViewManagement.UIColorType.AccentLight1);
        var light = 0.299 * accent.R + 0.587 * accent.G + 0.114 * accent.B > 150;
        var foreground = new SolidColorBrush(light ? Microsoft.UI.Colors.Black : Microsoft.UI.Colors.White);
        button.Background = new SolidColorBrush(accent);
        button.Foreground = foreground;
        button.BorderBrush = new SolidColorBrush(accent);
        button.Resources["ButtonBackgroundPointerOver"] = new SolidColorBrush(hover);
        button.Resources["ButtonBackgroundPressed"] = new SolidColorBrush(accent) { Opacity = 0.8 };
        button.Resources["ButtonForegroundPointerOver"] = foreground;
        button.Resources["ButtonForegroundPressed"] = foreground;
        button.Resources["ButtonBorderBrushPointerOver"] = new SolidColorBrush(hover);
        return button;
    }

    // ---------------------------------------------------------------- Teclado y ventana

    public static bool IsDown(VirtualKey key) =>
        InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

    /// <summary>Tema claro, oscuro o el del sistema, también en la barra de título.</summary>
    public static void ApplyTheme(Window window, FrameworkElement root, string theme)
    {
        root.RequestedTheme = theme switch
        {
            "light" => ElementTheme.Light,
            "dark" => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
        window.AppWindow.TitleBar.PreferredTheme = theme switch
        {
            "light" => TitleBarTheme.Light,
            "dark" => TitleBarTheme.Dark,
            _ => TitleBarTheme.UseDefaultAppMode,
        };
    }
}
