using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using SnapTools.Core.Document;
using SnapTools.Core.Localization;
using SnapTools.Effects;

namespace SnapTools.Editor;

/// <summary>
/// Botón de color (UI-03): paleta de 16 colores, colores recientes, selector completo y
/// "tomar de la imagen" (cuentagotas).
/// </summary>
internal sealed partial class ColorButton : Button
{
    private static readonly string[] Palette =
    [
        "#E81123", "#F7630C", "#FFE600", "#16C60C", "#00B7C3", "#0078D4", "#8764B8", "#E3008C",
        "#A80000", "#8E562E", "#107C10", "#003E92", "#000000", "#767676", "#CCCCCC", "#FFFFFF",
    ];

    private readonly string _name;
    private readonly Border _swatch;
    private readonly Func<IReadOnlyList<string>> _recent;
    private ArgbColor _color;

    /// <summary>Color elegido; el segundo valor indica si hay que añadirlo a recientes.</summary>
    public event Action<ArgbColor>? ColorChosen;

    /// <summary>"Tomar de la imagen".</summary>
    public event Action? EyedropperRequested;

    public ColorButton(string tooltip, ArgbColor color, Func<IReadOnlyList<string>> recentColors)
    {
        _name = tooltip;
        _recent = recentColors;
        _swatch = new Border
        {
            Width = 22,
            Height = 22,
            CornerRadius = new CornerRadius(4),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(90, 128, 128, 128)),
        };
        Content = _swatch;
        Padding = new Thickness(6, 4, 6, 4);
        ToolTipService.SetToolTip(this, tooltip);
        Color = color;
        Click += (_, _) => ShowFlyout();
    }

    public ArgbColor Color
    {
        get => _color;
        set
        {
            _color = value;
            _swatch.Background = new SolidColorBrush(AnnotationRenderer.ToColor(value));
            this.Named($"{_name}: {Strings.ColorName(value.WithAlpha(255).ToString())}");
        }
    }

    private void ShowFlyout()
    {
        var flyout = new Flyout();
        var panel = new StackPanel { Spacing = 8, Width = 8 * 30 };

        panel.Children.Add(SwatchGrid(Palette, flyout));
        var recent = _recent();
        if (recent.Count > 0)
        {
            panel.Children.Add(new TextBlock { Text = Strings.RecentColors, Opacity = 0.7, FontSize = 12 });
            panel.Children.Add(SwatchGrid(recent, flyout));
        }

        // Selector propio (ADR-014): el ColorPicker de WinUI incluye NumberBox y cierra el proceso con AOT.
        var picker = new RgbPicker(_color) { Visibility = Visibility.Collapsed };
        picker.Accepted += c =>
        {
            Choose(c);
            flyout.Hide();
        };

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var more = LinkButton(Strings.MoreColors);
        more.Click += (_, _) => picker.Visibility = Visibility.Visible;
        var dropper = LinkButton(Strings.PickFromImage);
        dropper.Click += (_, _) =>
        {
            flyout.Hide();
            EyedropperRequested?.Invoke();
        };
        actions.Children.Add(more);
        actions.Children.Add(dropper);
        panel.Children.Add(actions);
        panel.Children.Add(picker);

        flyout.Content = panel;
        flyout.ShowAt(this);
    }

    /// <summary>Botón con aspecto de enlace (sin HyperlinkButton, no verificado con AOT).</summary>
    private static Button LinkButton(string text)
    {
        var button = new Button
        {
            Content = text,
            Padding = new Thickness(4),
            Background = new SolidColorBrush(Colors.Transparent),
            BorderThickness = new Thickness(0),
        };
        if (UiKit.HighContrast) return button;
        button.Foreground = new SolidColorBrush(EditorCanvas.Accent);
        var clear = new SolidColorBrush(Colors.Transparent);
        button.Resources["ButtonBackgroundPointerOver"] = clear;
        button.Resources["ButtonBackgroundPressed"] = clear;
        button.Resources["ButtonForegroundPointerOver"] = new SolidColorBrush(EditorCanvas.Accent);
        return button;
    }

    private Grid SwatchGrid(IReadOnlyList<string> colors, Flyout flyout)
    {
        var grid = new Grid { ColumnSpacing = 4, RowSpacing = 4 };
        for (int i = 0; i < 8; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
        int rows = (colors.Count + 7) / 8;
        for (int i = 0; i < rows; i++) grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(26) });

        for (int i = 0; i < colors.Count; i++)
        {
            if (!ArgbColor.TryParse(colors[i], out var color)) continue;
            var swatch = new Button
            {
                Width = 26,
                Height = 26,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(AnnotationRenderer.ToColor(color)),
                BorderThickness = new Thickness(color == _color ? 2 : 1),
                BorderBrush = new SolidColorBrush(color == _color ? EditorCanvas.Accent : Windows.UI.Color.FromArgb(90, 128, 128, 128)),
            };
            // El color de fondo del botón no debe cambiar al pasar el ratón.
            var bg = swatch.Background;
            swatch.Resources["ButtonBackgroundPointerOver"] = bg;
            swatch.Resources["ButtonBackgroundPressed"] = bg;
            swatch.Tip(Strings.ColorName(color.ToString()));
            swatch.Click += (_, _) =>
            {
                Choose(color);
                flyout.Hide();
            };
            Grid.SetColumn(swatch, i % 8);
            Grid.SetRow(swatch, i / 8);
            grid.Children.Add(swatch);
        }
        return grid;
    }

    private void Choose(ArgbColor color)
    {
        Color = color;
        ColorChosen?.Invoke(color);
    }
}

/// <summary>
/// Selector de color completo con controles verificados en AOT: deslizadores R, G y B, campo
/// hexadecimal y muestra. Sustituye al <c>ColorPicker</c> de WinUI.
/// </summary>
internal sealed partial class RgbPicker : StackPanel
{
    private readonly Slider[] _sliders = new Slider[3];
    private readonly TextBox _hex;
    private readonly Border _preview;
    private bool _updating;

    public event Action<ArgbColor>? Accepted;

    public RgbPicker(ArgbColor initial)
    {
        Spacing = 6;
        _preview = new Border { Height = 28, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(90, 128, 128, 128)) };
        Children.Add(_preview);

        string[] letters = ["R", "G", "B"];
        string[] names = [Strings.ColorRed, Strings.ColorGreen, Strings.ColorBlue];
        byte[] values = [initial.R, initial.G, initial.B];
        for (int i = 0; i < 3; i++)
        {
            var row = new Grid { ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(new TextBlock { Text = letters[i], VerticalAlignment = VerticalAlignment.Center, Opacity = 0.8 });
            var slider = new Slider { Minimum = 0, Maximum = 255, StepFrequency = 1, Value = values[i], VerticalAlignment = VerticalAlignment.Center }.Named(names[i]);
            slider.ValueChanged += (_, _) => FromSliders();
            Grid.SetColumn(slider, 1);
            row.Children.Add(slider);
            _sliders[i] = slider;
            Children.Add(row);
        }

        var bottom = new Grid { ColumnSpacing = 8 };
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _hex = new TextBox { MaxLength = 7 }.Named(Strings.ColorHex);
        _hex.TextChanged += (_, _) => FromHex();
        _hex.KeyDown += (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Enter) { Accepted?.Invoke(Current); e.Handled = true; }
        };
        bottom.Children.Add(_hex);
        var ok = new Button { Content = "OK", MinWidth = 60 };
        ok.Click += (_, _) => Accepted?.Invoke(Current);
        Grid.SetColumn(ok, 1);
        bottom.Children.Add(ok);
        Children.Add(bottom);

        Show(new ArgbColor(255, initial.R, initial.G, initial.B), updateHex: true);
    }

    public ArgbColor Current { get; private set; }

    private void FromSliders()
    {
        if (_updating) return;
        Show(new ArgbColor(255, (byte)_sliders[0].Value, (byte)_sliders[1].Value, (byte)_sliders[2].Value), updateHex: true);
    }

    private void FromHex()
    {
        if (_updating) return;
        var text = _hex.Text.Trim();
        if (!text.StartsWith('#')) text = "#" + text;
        if (text.Length == 7 && ArgbColor.TryParse(text, out var c)) Show(new ArgbColor(255, c.R, c.G, c.B), updateHex: false);
    }

    private void Show(ArgbColor color, bool updateHex)
    {
        Current = color;
        _updating = true;
        try
        {
            _sliders[0].Value = color.R;
            _sliders[1].Value = color.G;
            _sliders[2].Value = color.B;
            if (updateHex) _hex.Text = color.WithAlpha(255).ToString();
            _preview.Background = new SolidColorBrush(AnnotationRenderer.ToColor(color));
        }
        finally
        {
            _updating = false;
        }
    }
}
