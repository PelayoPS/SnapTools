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

    private readonly Border _swatch;
    private readonly Func<IReadOnlyList<string>> _recent;
    private ArgbColor _color;

    /// <summary>Color elegido; el segundo valor indica si hay que añadirlo a recientes.</summary>
    public event Action<ArgbColor>? ColorChosen;

    /// <summary>"Tomar de la imagen".</summary>
    public event Action? EyedropperRequested;

    public ColorButton(string tooltip, ArgbColor color, Func<IReadOnlyList<string>> recentColors)
    {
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

        var picker = new ColorPicker
        {
            Color = AnnotationRenderer.ToColor(_color),
            IsAlphaEnabled = false,
            IsMoreButtonVisible = false,
            Visibility = Visibility.Collapsed,
        };
        var pickerOk = new Button { Content = "OK", HorizontalAlignment = HorizontalAlignment.Right, Visibility = Visibility.Collapsed };
        pickerOk.Click += (_, _) =>
        {
            var c = picker.Color;
            Choose(new ArgbColor(255, c.R, c.G, c.B));
            flyout.Hide();
        };

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var more = new HyperlinkButton { Content = Strings.MoreColors, Padding = new Thickness(4) };
        more.Click += (_, _) =>
        {
            picker.Visibility = Visibility.Visible;
            pickerOk.Visibility = Visibility.Visible;
            panel.Width = double.NaN;
        };
        var dropper = new HyperlinkButton { Content = Strings.PickFromImage, Padding = new Thickness(4) };
        dropper.Click += (_, _) =>
        {
            flyout.Hide();
            EyedropperRequested?.Invoke();
        };
        actions.Children.Add(more);
        actions.Children.Add(dropper);
        panel.Children.Add(actions);
        panel.Children.Add(picker);
        panel.Children.Add(pickerOk);

        flyout.Content = panel;
        flyout.ShowAt(this);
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
            ToolTipService.SetToolTip(swatch, color.ToString());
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
