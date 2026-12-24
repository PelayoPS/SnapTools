using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using SnapTools.Core.Localization;
using Windows.System;

namespace SnapTools.Editor;

/// <summary>
/// Campo numérico compacto: [−] [valor] [+], rueda del ratón, flechas y Enter. Sustituye a NumberBox,
/// que termina el proceso con Native AOT (excepción 0xC000027B al aplicar su plantilla).
/// </summary>
public sealed class NumberInput
{
    private readonly TextBox _text;
    private readonly double _min, _max;
    private double _value;

    /// <param name="name">Qué es el número, para el lector de pantalla.</param>
    public NumberInput(string name, double value, double min, double max, double width = 56)
    {
        _min = min;
        _max = max;
        _value = Math.Clamp(Math.Round(value), min, max);

        _text = new TextBox
        {
            Text = Format(_value),
            Width = width,
            MinWidth = 0,
            TextAlignment = TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            InputScope = new InputScope { Names = { new InputScopeName(InputScopeNameValue.Number) } },
        }.Named(name);
        _text.KeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case VirtualKey.Enter:
                    Commit();
                    e.Handled = true;
                    break;
                case VirtualKey.Up:
                    Step(+1);
                    e.Handled = true;
                    break;
                case VirtualKey.Down:
                    Step(-1);
                    e.Handled = true;
                    break;
            }
        };
        _text.LostFocus += (_, _) => Commit();
        _text.PointerWheelChanged += (_, e) =>
        {
            Step(Math.Sign(e.GetCurrentPoint(_text).Properties.MouseWheelDelta));
            e.Handled = true;
        };

        var minus = StepButton("\uE738", Strings.DecreaseValue(name), -1);
        var plus = StepButton("\uE710", Strings.IncreaseValue(name), +1);
        View = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { minus, _text, plus } };
    }

    public StackPanel View { get; }

    public double Value
    {
        get => _value;
        set
        {
            _value = Math.Clamp(Math.Round(value), _min, _max);
            _text.Text = Format(_value);
        }
    }

    public event Action<double>? ValueChanged;

    private Button StepButton(string glyph, string name, int direction)
    {
        var button = new Button
        {
            Content = new FontIcon { Glyph = glyph, FontSize = 10 },
            Padding = new Thickness(6, 8, 6, 8),
            VerticalAlignment = VerticalAlignment.Stretch,
            IsTabStop = false, // con el teclado se usan las flechas en el campo
        }.Named(name);
        button.Click += (_, _) => Step(direction);
        return button;
    }

    private void Step(int direction)
    {
        if (direction == 0) return;
        Commit(); // lo que se haya escrito sin confirmar es el punto de partida
        Set(_value + direction);
    }

    private void Commit()
    {
        if (double.TryParse(_text.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var v) ||
            double.TryParse(_text.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
        {
            Set(v);
        }
        else
        {
            _text.Text = Format(_value);
        }
    }

    private void Set(double value)
    {
        var clamped = Math.Clamp(Math.Round(value), _min, _max);
        _text.Text = Format(clamped);
        if (clamped == _value) return;
        _value = clamped;
        ValueChanged?.Invoke(clamped);
    }

    private static string Format(double v) => v.ToString("0", CultureInfo.CurrentCulture);
}
