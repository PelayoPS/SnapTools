using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using SnapTools.Core.Document;
using SnapTools.Core.Localization;
using static SnapTools.Editor.UiKit;

namespace SnapTools.Editor;

/// <summary>Cambiar tamaño: ancho y alto en píxeles o porcentaje, manteniendo la proporción. Es un Flyout (verificado con AOT).</summary>
internal static class ResizeFlyout
{
    /// <param name="onApply">Recibe el ancho y el alto nuevos, solo si han cambiado.</param>
    public static void Show(FrameworkElement anchor, int w0, int h0, Action<int, int> onApply)
    {
        bool updating = false;
        var keep = new CheckBox { Content = Strings.KeepAspect, IsChecked = true };
        var width = new NumberInput(Strings.ImageWidth, w0, 1, 20000, 70);
        var height = new NumberInput(Strings.ImageHeight, h0, 1, 20000, 70);
        var percent = new NumberInput(Strings.Percent, 100, 1, 1000, 60);

        // Cada campo cambia los otros, que no deben cambiarlo a él de vuelta.
        void OnChange(NumberInput input, Action<double> update) => input.ValueChanged += v =>
        {
            if (updating) return;
            updating = true;
            update(v);
            updating = false;
        };
        OnChange(width, v =>
        {
            if (keep.IsChecked == true) height.Value = DocumentOperations.KeepAspect((int)v, w0, h0);
            percent.Value = Math.Round(v * 100.0 / w0);
        });
        OnChange(height, v =>
        {
            if (keep.IsChecked == true) width.Value = DocumentOperations.KeepAspect((int)v, h0, w0);
        });
        OnChange(percent, v =>
        {
            width.Value = Math.Max(1, Math.Round(w0 * v / 100));
            height.Value = Math.Max(1, Math.Round(h0 * v / 100));
        });

        var flyout = new Flyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        var apply = new Button { Content = Strings.Apply, HorizontalAlignment = HorizontalAlignment.Right }.Accent();
        apply.Click += (_, _) =>
        {
            int w = (int)width.Value, h = (int)height.Value;
            flyout.Hide();
            if (w != w0 || h != h0) onApply(w, h);
        };

        var grid = new Grid { RowSpacing = 8, ColumnSpacing = 8 }
            .Columns(GridLength.Auto, GridLength.Auto)
            .Rows(GridLength.Auto, GridLength.Auto, GridLength.Auto);
        void Row(int r, string label, FrameworkElement control)
        {
            var l = Label(label);
            Grid.SetRow(l, r);
            Grid.SetRow(control, r);
            Grid.SetColumn(control, 1);
            grid.Children.Add(l);
            grid.Children.Add(control);
        }
        Row(0, Strings.ImageWidth, width.View);
        Row(1, Strings.ImageHeight, height.View);
        Row(2, Strings.Percent, percent.View);
        var panel = new StackPanel { Spacing = 10, MinWidth = 220 };
        panel.Children.Add(Heading(Strings.ResizeImage.TrimEnd('…'), 14, AutomationHeadingLevel.Level1));
        panel.Children.Add(grid);
        panel.Children.Add(keep);
        panel.Children.Add(apply);
        flyout.Content = panel;
        flyout.ShowAt(anchor);
    }
}
