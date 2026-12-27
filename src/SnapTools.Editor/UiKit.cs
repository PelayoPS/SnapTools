using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI;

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
        Background = new SolidColorBrush(Tint(60)),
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

    public static StackPanel Vertical(double spacing, params UIElement[] items)
    {
        var panel = new StackPanel { Spacing = spacing };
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

    /// <summary>Lista en la que cada texto va con su valor: el orden no tiene que coincidir con nada.</summary>
    public static ComboBox Combo<T>(string name, IReadOnlyList<(T Value, string Text)> items, T selected, Action<T> onChange, double width = double.NaN)
    {
        int index = items.ToList().FindIndex(i => EqualityComparer<T>.Default.Equals(i.Value, selected));
        return Combo(name, items.Select(i => i.Text).ToList(), index, i => onChange(items[i].Value), width);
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
    /// El tono es el que usa WinUI en los botones marcados: claro en el tema oscuro y oscuro en el claro.
    /// </summary>
    public static Button Accent(this Button button)
    {
        if (HighContrast) return button; // los colores los elige el tema de contraste
        button.BorderThickness = new Thickness(0);
        // Los recursos se leen al cambiar de estado: se cambia el color de los mismos pinceles, no los pinceles.
        var fill = new SolidColorBrush();
        var hover = new SolidColorBrush { Opacity = 0.9 };
        var pressed = new SolidColorBrush { Opacity = 0.8 };
        var foreground = new SolidColorBrush();
        button.Background = fill;
        button.Foreground = foreground;
        button.Resources["ButtonBackgroundPointerOver"] = hover;
        button.Resources["ButtonBackgroundPressed"] = pressed;
        button.Resources["ButtonForegroundPointerOver"] = foreground;
        button.Resources["ButtonForegroundPressed"] = foreground;
        return button.OnTheme(dark =>
        {
            fill.Color = hover.Color = pressed.Color = AccentColor(dark);
            foreground.Color = dark ? Microsoft.UI.Colors.Black : Microsoft.UI.Colors.White;
        });
    }

    private static readonly Windows.UI.ViewManagement.UISettings s_system = new();

    /// <summary>Acento que se lee sobre el fondo de cada tema: claro en el oscuro y al revés.</summary>
    public static Color AccentColor(bool dark) => s_system
        .GetColorValue(dark ? Windows.UI.ViewManagement.UIColorType.AccentLight2 : Windows.UI.ViewManagement.UIColorType.AccentDark1);

    // ---------------------------------------------------------------- Superficies

    /// <summary>
    /// Colores propios que siguen al tema: se aplican ahora y cada vez que cambia. El tema de la ventana no
    /// se conoce hasta que el elemento está dentro de ella.
    /// </summary>
    public static T OnTheme<T>(this T element, Action<bool> apply) where T : FrameworkElement
    {
        void Apply() => apply(element.ActualTheme == ElementTheme.Dark);
        Apply();
        element.Loaded += (_, _) => Apply();
        element.ActualThemeChanged += (_, _) => Apply();
        return element;
    }

    /// <summary>Gris translúcido; el gris medio se ve en los dos temas.</summary>
    internal static Color Tint(byte alpha, byte level = 0x80) => Color.FromArgb(alpha, level, level, level);

    /// <summary>Panel redondeado y translúcido que agrupa controles sobre el fondo Mica.</summary>
    public static Border Card(UIElement child, double padding = 0)
    {
        var card = Surface(child, 8, dark => dark ? (Tint(0x0E, 0xFF), Tint(0x14, 0xFF)) : (Tint(0xB3, 0xFF), Tint(0x14, 0)));
        card.Padding = new Thickness(padding);
        return card;
    }

    /// <summary>Superficie hundida: el fondo sobre el que se ve una imagen.</summary>
    public static Border Well(UIElement child, double radius = 8) =>
        Surface(child, radius, dark => dark ? (Tint(0x48, 0), Tint(0x10, 0xFF)) : (Tint(0x0C, 0), Tint(0x12, 0)));

    /// <param name="tints">Relleno y borde, según si el tema es oscuro. Con un tema de contraste solo hay borde.</param>
    private static Border Surface(UIElement child, double radius, Func<bool, (Color Fill, Color Line)> tints)
    {
        SolidColorBrush fill = new(), line = new();
        var surface = new Border
        {
            Child = child,
            CornerRadius = new CornerRadius(radius),
            BorderThickness = new Thickness(1),
            Background = HighContrast ? null : fill,
            BorderBrush = line,
        };
        return surface.OnTheme(dark =>
        {
            (fill.Color, line.Color) = tints(dark);
            if (HighContrast) line.Color = Tint(0xFF);
        });
    }

    /// <summary>Botón sin fondo hasta que se pasa el ratón: para barras con muchos botones seguidos.</summary>
    public static T Subtle<T>(this T button) where T : ButtonBase
    {
        if (HighContrast) return button;
        var clear = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        button.Background = clear;
        button.BorderThickness = new Thickness(0);
        button.Resources[button is ToggleButton ? "ToggleButtonBackgroundDisabled" : "ButtonBackgroundDisabled"] = clear;
        return button;
    }

    /// <summary>
    /// Marcado discreto, con un tinte y el borde de acento en lugar de todo el fondo: para el elegido entre
    /// varios, que no debe competir con el botón principal.
    /// </summary>
    public static ToggleButton SoftChecked(this ToggleButton button, bool outlined = true)
    {
        if (HighContrast) return button;
        var fill = new SolidColorBrush();
        var hover = new SolidColorBrush();
        var line = new SolidColorBrush();
        var text = new SolidColorBrush();
        foreach (var state in new[] { "", "PointerOver", "Pressed" })
        {
            button.Resources["ToggleButtonBackgroundChecked" + state] = state.Length == 0 ? fill : hover;
            button.Resources["ToggleButtonForegroundChecked" + state] = text;
            button.Resources["ToggleButtonBorderBrushChecked" + state] = line;
        }
        return button.OnTheme(dark =>
        {
            var accent = AccentColor(dark);
            fill.Color = outlined ? Color.FromArgb(0x26, accent.R, accent.G, accent.B) : Tint(0x24);
            hover.Color = outlined ? Color.FromArgb(0x38, accent.R, accent.G, accent.B) : Tint(0x38);
            line.Color = accent;
            text.Color = dark ? Microsoft.UI.Colors.White : Microsoft.UI.Colors.Black;
        });
    }

    /// <summary>Raya vertical de acento que señala la entrada elegida de un índice, como en Configuración de Windows.</summary>
    public static Border IndexMark()
    {
        var mark = new Border { Width = 3, Height = 16, CornerRadius = new CornerRadius(1.5), VerticalAlignment = VerticalAlignment.Center };
        return mark.OnTheme(dark => mark.Background = new SolidColorBrush(AccentColor(dark)));
    }

    /// <summary>Interruptor para una opción que se aplica al momento.</summary>
    public static ToggleSwitch Switch(string name, bool value, Action<bool> onChange)
    {
        var toggle = new ToggleSwitch
        {
            IsOn = value,
            OnContent = "",
            OffContent = "",
            MinWidth = 0,
            Margin = new Thickness(0, -4, -12, -4), // a la derecha guarda sitio para un texto que no lleva
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
        }.Named(name);
        toggle.Toggled += (_, _) => onChange(toggle.IsOn);
        return toggle;
    }

    /// <summary>Fila de una tarjeta: el texto a la izquierda, con su explicación debajo, y el control a la derecha.</summary>
    public static Grid SettingRow(string label, FrameworkElement control, string? hint = null)
    {
        var row = new Grid { Padding = new Thickness(16, 10, 16, 10), MinHeight = 52, ColumnSpacing = 24 }.Columns(Star, GridLength.Auto);
        var texts = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap });
        if (hint is not null) texts.Children.Add(Hint(hint));
        row.Children.Add(texts);
        control.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(control, 1);
        row.Children.Add(control);
        return row;
    }

    /// <summary>Fila con un interruptor. El lector de pantalla lee el mismo texto que se ve.</summary>
    public static Grid SwitchRow(string label, bool value, Action<bool> onChange, string? hint = null) =>
        SettingRow(label, Switch(label, value, onChange), hint);

    /// <summary>Explicación en letra pequeña.</summary>
    public static TextBlock Hint(string text) => new() { Text = text, FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap };

    /// <summary>Línea fina entre las filas de una tarjeta.</summary>
    public static Border Divider() => new() { Height = 1, Background = new SolidColorBrush(Tint(0x28)) };

    /// <summary>"Ctrl+Mayús+S" como tres teclas dibujadas.</summary>
    public static StackPanel KeyCaps(string combination)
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
                BorderBrush = new SolidColorBrush(Tint(0x60)),
                Background = HighContrast ? null : new SolidColorBrush(Tint(0x18)),
            });
        }
        return panel;
    }

    // ---------------------------------------------------------------- Barra de título

    /// <summary>Lo que ocupan minimizar, maximizar y cerrar a la derecha.</summary>
    private const double CaptionButtonsWidth = 152;

    /// <summary>Marca de SnapTools, dibujada: cuatro esquinas de encuadre y un punto.</summary>
    public static Grid Logo(double size)
    {
        var logo = new Grid { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        logo.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(size * 0.24),
            Background = new LinearGradientBrush
            {
                StartPoint = new Windows.Foundation.Point(0, 0),
                EndPoint = new Windows.Foundation.Point(1, 1),
                GradientStops =
                {
                    new GradientStop { Color = Color.FromArgb(0xFF, 0x2E, 0x9B, 0xF0), Offset = 0 },
                    new GradientStop { Color = Color.FromArgb(0xFF, 0x00, 0x5F, 0xB8), Offset = 1 },
                },
            },
        });
        double arm = size * 0.17, edge = size * 0.22, line = Math.Max(1, size * 0.07);
        foreach (var (x, y) in new[] { (0, 0), (1, 0), (0, 1), (1, 1) })
        {
            logo.Children.Add(new Border
            {
                Width = arm,
                Height = arm,
                Margin = new Thickness(edge),
                HorizontalAlignment = x == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right,
                VerticalAlignment = y == 0 ? VerticalAlignment.Top : VerticalAlignment.Bottom,
                BorderBrush = new SolidColorBrush(Microsoft.UI.Colors.White),
                BorderThickness = new Thickness(x == 0 ? line : 0, y == 0 ? line : 0, x == 1 ? line : 0, y == 1 ? line : 0),
            });
        }
        logo.Children.Add(new Microsoft.UI.Xaml.Shapes.Ellipse { Width = size * 0.24, Height = size * 0.24, Fill = new SolidColorBrush(Microsoft.UI.Colors.White) });
        return logo;
    }

    /// <summary>
    /// Barra de título propia, de 48 px. Se arrastra por el título; <paramref name="left"/> y
    /// <paramref name="right"/> son controles normales que quedan a sus lados.
    /// </summary>
    public static Grid TitleBar(Window window, TextBlock title, FrameworkElement? left = null, FrameworkElement? right = null)
    {
        var bar = new Grid { Height = 48, Padding = new Thickness(14, 0, CaptionButtonsWidth, 0), ColumnSpacing = 10 }
            .Columns(GridLength.Auto, GridLength.Auto, Star, GridLength.Auto);
        title.FontSize = 12;
        title.Opacity = 0.75;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.VerticalAlignment = VerticalAlignment.Center;
        var drag = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
        drag.Children.Add(title);
        Grid.SetColumn(drag, 2);
        bar.Children.Add(Logo(20));
        bar.Children.Add(drag);
        if (left is { } l)
        {
            Grid.SetColumn(l, 1);
            bar.Children.Add(l);
        }
        else
        {
            Grid.SetColumn(drag, 1); // sin el hueco de la columna vacía
            Grid.SetColumnSpan(drag, 2);
        }
        if (right is { } r)
        {
            Grid.SetColumn(r, 3);
            bar.Children.Add(r);
        }
        window.ExtendsContentIntoTitleBar = true;
        window.SetTitleBar(drag);
        window.AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        return bar;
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
