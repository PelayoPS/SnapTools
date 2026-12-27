using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using SnapTools.Core.Document;
using SnapTools.Core.Localization;
using SnapTools.Core.Settings;
using SnapTools.Effects;
using static SnapTools.Editor.UiKit;

namespace SnapTools.Editor;

/// <summary>
/// Barra de propiedades del editor: los controles de la herramienta activa o de lo seleccionado, y el
/// panel de borde y sombra. Cambia los estilos recordados y los objetos del documento.
/// </summary>
internal sealed class PropertiesBar(EditorCanvas canvas, EditorDocument document, EditorSettings settings, Action deleteSelection, Action<string> showStatus)
{
    private static readonly string[] Fonts =
    [
        "Segoe UI", "Segoe UI Variable Display", "Arial", "Calibri", "Cambria", "Cascadia Code", "Consolas",
        "Comic Sans MS", "Georgia", "Impact", "Times New Roman", "Verdana",
    ];

    private Action<ArgbColor>? _eyedropperTarget;
    private NumberInput? _cropWidth, _cropHeight;

    public StackPanel View { get; } = new() { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>El próximo color del cuentagotas es para la herramienta, no para un control de la barra.</summary>
    public void ClearEyedropperTarget() => _eyedropperTarget = null;

    /// <summary>Color del cuentagotas: para el control que lo pidió o, si no lo pidió ninguno, para la herramienta anterior.</summary>
    public void OnColorPicked(ArgbColor color)
    {
        var target = _eyedropperTarget;
        _eyedropperTarget = null;
        settings.AddRecentColor(color);
        showStatus(Strings.ColorPicked(color.ToString()));
        if (target is not null)
        {
            // La barra se reconstruye al volver a la herramienta anterior; aplicamos después.
            View.DispatcherQueue.TryEnqueue(() => target(color));
            return;
        }
        View.DispatcherQueue.TryEnqueue(() =>
        {
            if (EditContext() is { } ctx) ChangeStyle(ctx, s => s.Color = color.ToString(), "color");
            Rebuild();
        });
    }

    // ---------------------------------------------------------------- Qué se edita

    /// <param name="Kind">Tipo de objeto al que pertenecen las propiedades.</param>
    /// <param name="Style">Lo que muestra la barra.</param>
    /// <param name="ApplyAs">Herramienta activa.</param>
    private sealed record Context(ToolKind Kind, ToolStyleSettings Style, ToolKind ApplyAs)
    {
        /// <summary>
        /// Objetos que se editan; null = los que estén seleccionados al hacer el cambio. Se fijan al
        /// montar la barra: un número escrito se confirma al perder el foco, cuando la selección puede ser ya otra.
        /// </summary>
        public int[]? Targets { get; set; }
    }

    private Context? _shown;

    /// <summary>
    /// Qué estilo edita la barra: el de la herramienta de dibujo activa (se recuerda) o, con la
    /// herramienta de selección, el del primer objeto seleccionado (solo se aplica a la selección).
    /// </summary>
    private Context? EditContext()
    {
        var tool = canvas.CurrentTool;
        if (tool is ToolKind.Pen or ToolKind.Highlighter or ToolKind.Arrow or ToolKind.Line or ToolKind.Rectangle or ToolKind.Ellipse
            or ToolKind.Redact or ToolKind.Counter or ToolKind.Spotlight)
        {
            return new Context(tool, settings.StyleFor(tool), tool);
        }
        if (tool == ToolKind.Text)
        {
            // Con un texto elegido (se está editando o se acaba de escribir), la barra muestra el suyo.
            var remembered = settings.StyleFor(tool);
            return canvas.SelectedObjects() is [TextObject text]
                ? new Context(tool, StyleFactory.FromObject(text, remembered), tool) { Targets = [text.Id] }
                : new Context(tool, remembered, tool) { Targets = [] };
        }
        if (tool == ToolKind.Select && canvas.SelectedObjects() is [var first, ..])
        {
            var kind = StyleFactory.ToolFor(first);
            return new Context(kind, StyleFactory.FromObject(first, settings.StyleFor(kind)), ToolKind.Select) { Targets = [.. canvas.Selection] };
        }
        return null;
    }

    private void ChangeStyle(Context ctx, Action<ToolStyleSettings> change, string property)
    {
        change(ctx.Style);
        if (ctx.ApplyAs != ToolKind.Select && settings.StyleFor(ctx.ApplyAs) is var remembered && !ReferenceEquals(remembered, ctx.Style))
        {
            change(remembered); // lo que se cambia con una herramienta de dibujo se recuerda para lo siguiente
        }
        var targets = ctx.Targets is { } ids ? document.State.Objects.Where(o => ids.Contains(o.Id)) : canvas.SelectedObjects();
        var updated = targets
            .Select(o => StyleFactory.Restyle(o, change, ctx.Kind, ctx.ApplyAs))
            .OfType<Annotation>()
            // Otra letra u otro tamaño ocupan otra cosa: el fondo y el marco del texto salen de su medida.
            .Select(o => o is TextObject t ? t with { Size = AnnotationRenderer.MeasureText(canvas.Device, t.Text, t.Style) } : o)
            .Where(o => o != document.State.Find(o.Id)) // sin cambios no hay nada que deshacer ni que guardar
            .ToList();
        if (updated.Count > 0) canvas.Commit(document.State.ReplaceAll(updated), "style:" + property);
        canvas.Tool.OnStyleChanged(change);
    }

    /// <summary>La barra sigue a la selección con las herramientas de selección y de texto.</summary>
    public void ShowSelection()
    {
        if (canvas.CurrentTool == ToolKind.Text)
        {
            // Pulsar un botón de la barra confirma el texto que se escribía. Rehacer la barra en ese
            // momento se llevaría el botón antes de que llegue el clic, y no hace falta: el estilo es el mismo.
            int[] ids = [.. canvas.Selection];
            bool editingAnother = canvas.GetTool<Tools.TextTool>(ToolKind.Text).IsEditingExisting;
            if (!editingAnother && ids.Length > 0 && _shown is { Kind: ToolKind.Text, Targets: { } shown } && (shown.Length == 0 || shown.SequenceEqual(ids)))
            {
                _shown.Targets = ids;
                return;
            }
        }
        else if (canvas.CurrentTool != ToolKind.Select)
        {
            return;
        }
        Rebuild();
    }

    // ---------------------------------------------------------------- Controles de cada herramienta

    public void Rebuild()
    {
        View.Children.Clear();
        _cropWidth = _cropHeight = null;
        _shown = null;
        Add(ToolName());
        if (canvas.CurrentTool == ToolKind.Crop)
        {
            BuildCropProperties();
            return;
        }
        if (EditContext() is not { } ctx) return;

        _shown = ctx;
        switch (ctx.Kind)
        {
            case ToolKind.Redact: BuildRedactProperties(ctx); break;
            case ToolKind.Counter: BuildCounterProperties(ctx); break;
            case ToolKind.Spotlight: BuildSpotlightProperties(ctx); break;
            case ToolKind.Text: BuildTextProperties(ctx); break;
            default: BuildStrokeProperties(ctx); break;
        }
        AddDeleteButton();
    }

    /// <summary>Qué herramienta, o qué objeto elegido, tiene estas propiedades. El atajo ya sale en su botón.</summary>
    private TextBlock ToolName()
    {
        var tool = canvas.CurrentTool;
        var text = tool == ToolKind.Select && canvas.SelectedObjects() is [var only] ? Strings.ObjectName(StyleFactory.ToolFor(only)) : Strings.ToolName(tool);
        return new TextBlock
        {
            Text = text,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 8, 0),
        };
    }

    private void Add(params UIElement[] items)
    {
        foreach (var item in items) View.Children.Add(item);
    }

    private void AddColor(Context ctx) => Add(ColorControl(Strings.Color, ctx.Style.Color, c => ChangeStyle(ctx, st => st.Color = c, "color")));

    private void AddNumber(string name, double value, double min, double max, Action<double> onChange) =>
        Add(Label(name), Number(name, value, min, max, onChange).View);

    /// <summary>Porcentaje que se guarda en la opacidad del estilo.</summary>
    private void AddOpacity(Context ctx, string name, double min, double max, double width, string property)
    {
        var slider = new Slider { Minimum = min, Maximum = max, StepFrequency = 5, Value = ctx.Style.Opacity * 100, Width = width, VerticalAlignment = VerticalAlignment.Center }.Named(name);
        slider.ValueChanged += (_, e) => ChangeStyle(ctx, st => st.Opacity = (float)(e.NewValue / 100), property);
        Add(Label(name), slider);
    }

    /// <summary>Lápiz, resaltador, líneas, flechas y formas.</summary>
    private void BuildStrokeProperties(Context ctx)
    {
        var s = ctx.Style;
        AddColor(ctx);
        AddNumber(Strings.Width, s.Width, ToolStyleSettings.MinWidth, ToolStyleSettings.MaxWidth, v => ChangeStyle(ctx, st => st.Width = (float)v, "width"));
        AddOpacity(ctx, Strings.Opacity, min: 5, max: 100, width: 110, "opacity");
        if (ctx.Kind != ToolKind.Highlighter)
        {
            Add(Combo(Strings.DashStyleName, [(DashStyle.Solid, Strings.DashSolid), (DashStyle.Dash, Strings.DashDash), (DashStyle.Dot, Strings.DashDot)], s.Dash,
                v => ChangeStyle(ctx, st => st.Dash = v, "dash")));
        }
        if (ctx.Kind == ToolKind.Arrow)
        {
            Add(Combo(Strings.ArrowStyleName, [(ArrowStyle.Filled, Strings.ArrowFilled), (ArrowStyle.Open, Strings.ArrowOpen), (ArrowStyle.Double, Strings.ArrowDouble)], s.Arrow,
                v => ChangeStyle(ctx, st => st.Arrow = v, "arrow")));
        }
        if (ctx.Kind is ToolKind.Rectangle or ToolKind.Ellipse)
        {
            Add(Combo(Strings.FillModeName, [(FillMode.Outline, Strings.FillOutline), (FillMode.Fill, Strings.FillFill), (FillMode.Both, Strings.FillBoth)], s.Fill,
                    v => ChangeStyle(ctx, st => st.Fill = v, "fill")),
                ColorControl(Strings.FillColor, s.FillColor, c => ChangeStyle(ctx, st => st.FillColor = c, "fillcolor")));
        }
    }

    private void BuildTextProperties(Context ctx)
    {
        var s = ctx.Style;
        AddColor(ctx);
        var fonts = Fonts.Contains(s.FontFamily) ? Fonts : [s.FontFamily, .. Fonts];
        Add(Label(Strings.Font), Combo(Strings.Font, fonts, Array.IndexOf(fonts, s.FontFamily), i => ChangeStyle(ctx, st => st.FontFamily = fonts[i], "font"), 170));
        AddNumber(Strings.Size, s.FontSize, ToolStyleSettings.MinFontSize, ToolStyleSettings.MaxFontSize, v => ChangeStyle(ctx, st => st.FontSize = (float)v, "fontsize"));
        Add(Toggle("\uE8DD", Strings.Bold, s.Bold, v => ChangeStyle(ctx, st => st.Bold = v, "bold")),
            Separator(),
            Check(Strings.TextBackground, s.TextBackground, v => ChangeStyle(ctx, st => st.TextBackground = v, "bg")),
            ColorControl(Strings.TextBackground, s.TextBackgroundColor, c => ChangeStyle(ctx, st =>
            {
                st.TextBackgroundColor = c;
                st.TextBackground = true;
            }, "bgcolor"), rebuild: true),
            Check(Strings.TextOutline, s.TextOutline, v => ChangeStyle(ctx, st => st.TextOutline = v, "outline")),
            ColorControl(Strings.TextOutline, s.TextOutlineColor, c => ChangeStyle(ctx, st =>
            {
                st.TextOutlineColor = c;
                st.TextOutline = true;
            }, "outlinecolor"), rebuild: true));
    }

    /// <summary>Censura: tipo, color y tamaño de bloque o intensidad.</summary>
    private void BuildRedactProperties(Context ctx)
    {
        var s = ctx.Style;
        Add(Combo(Strings.RedactionKindName, [(RedactionKind.Pixelate, Strings.RedactPixelate), (RedactionKind.Blur, Strings.RedactBlur), (RedactionKind.Solid, Strings.RedactSolid)], s.Redaction, v =>
        {
            ChangeStyle(ctx, st => st.Redaction = v, "redaction");
            View.DispatcherQueue.TryEnqueue(() =>
            {
                Rebuild();
                canvas.FocusCanvas(); // la lista desaparece y el foco saltaría al primer botón, «Nueva»
            });
        }));
        AddColor(ctx);
        if (s.Redaction == RedactionKind.Solid) return;
        AddNumber(s.Redaction == RedactionKind.Pixelate ? Strings.BlockSize : Strings.Strength, s.RedactionStrength,
            RedactionObject.MinStrength, RedactionObject.MaxStrength, v => ChangeStyle(ctx, st => st.RedactionStrength = (float)v, "strength"));
    }

    /// <summary>Contador: color, tamaño y, si hay uno seleccionado, su número.</summary>
    private void BuildCounterProperties(Context ctx)
    {
        AddColor(ctx);
        AddNumber(Strings.Size, ctx.Style.Width, CounterObject.MinRadius, CounterObject.MaxRadius, v => ChangeStyle(ctx, st => st.Width = (float)v, "width"));
        if (ctx.ApplyAs != ToolKind.Select || canvas.SelectedObjects() is not [CounterObject counter]) return;
        AddNumber(Strings.Number, counter.Number, 0, 9999, v =>
        {
            if (document.State.Find(counter.Id) is CounterObject current)
            {
                canvas.Commit(document.State.Replace(current with { Number = (int)v }), "counter:number");
            }
        });
    }

    /// <summary>Foco: forma de la zona y cuánto se oscurece el resto.</summary>
    private void BuildSpotlightProperties(Context ctx)
    {
        Add(Combo(Strings.SpotlightShapeName, [(ShapeKind.Rectangle, Strings.ShapeRectangle), (ShapeKind.Ellipse, Strings.ShapeEllipse)], ctx.Style.SpotlightShape,
            v => ChangeStyle(ctx, st => st.SpotlightShape = v, "spotshape")));
        AddOpacity(ctx, Strings.Dim, min: 10, max: 95, width: 120, "dim");
    }

    private void AddDeleteButton()
    {
        if (canvas.CurrentTool != ToolKind.Select || canvas.Selection.Count == 0) return;
        Add(Separator(), IconButton("\uE74D", Strings.Delete, () =>
        {
            deleteSelection();
            canvas.FocusCanvas(); // el botón desaparece con la selección
        }));
    }

    private void BuildCropProperties()
    {
        var crop = canvas.GetTool<Tools.CropTool>(ToolKind.Crop);
        string[] aspects = [Strings.AspectFree, "1:1", "4:3", "16:9", "3:2", "9:16"];
        float?[] ratios = [null, 1, 4 / 3f, 16 / 9f, 3 / 2f, 9 / 16f];
        int current = Array.FindIndex(ratios, r => r == crop.Aspect);
        Add(Combo(Strings.AspectName, aspects, Math.Max(0, current), i => crop.SetAspect(ratios[i])));

        _cropWidth = Number(Strings.ImageWidth, crop.PendingRect.Width, 1, document.BaseImage.Width, v => crop.SetSize((int)v, crop.PendingRect.Height));
        _cropHeight = Number(Strings.ImageHeight, crop.PendingRect.Height, 1, document.BaseImage.Height, v => crop.SetSize(crop.PendingRect.Width, (int)v));
        Add(_cropWidth.View, Label("×"), _cropHeight.View, Label("px"),
            TextButton(Strings.ApplyCrop, () =>
            {
                crop.Apply();
                canvas.FocusCanvas(); // la barra cambia con la herramienta
            }).Accent(),
            TextButton(Strings.ResetCrop, crop.Reset));
    }

    public void UpdateCropFields()
    {
        if (_cropWidth is null || _cropHeight is null) return;
        var r = canvas.GetTool<Tools.CropTool>(ToolKind.Crop).PendingRect;
        _cropWidth.Value = r.Width;
        _cropHeight.Value = r.Height;
    }

    // ---------------------------------------------------------------- Borde y sombra

    /// <summary>Panel de borde, esquinas y sombra. Los valores se recuerdan en los ajustes.</summary>
    public StackPanel BuildFramePanel()
    {
        // Una copia con lo que tiene el documento: abrir el panel no cambia lo recordado, que es también
        // lo que reciben las capturas nuevas.
        var ps = settings.Presentation.With(document.State.Presentation);
        var panel = new StackPanel { Spacing = 10, MinWidth = 300 };

        void Apply()
        {
            bool any = ps.Border || ps.Corners || ps.Shadow;
            if (any) settings.Presentation = ps with { };
            var next = document.State.WithPresentation(any ? ps.ToPresentation() : Presentation.None);
            canvas.Commit(next, "presentation");
            canvas.ZoomFit();
        }

        panel.Children.Add(Heading(Strings.Frame, 14, AutomationHeadingLevel.Level1));

        panel.Children.Add(Horizontal(8,
            Check(Strings.Border, ps.Border, v => { ps.Border = v; Apply(); }),
            Number(Strings.BorderWidthName, ps.BorderWidth, 1, Presentation.MaxBorderWidth, v => { ps.BorderWidth = (float)v; ps.Border = true; Apply(); }).View,
            ColorControl(Strings.Border, ps.BorderColor, c => { ps.BorderColor = c; ps.Border = true; Apply(); })));
        panel.Children.Add(Horizontal(8,
            Check(Strings.Corners, ps.Corners, v => { ps.Corners = v; Apply(); }),
            Number(Strings.CornerRadiusName, ps.CornerRadius, 1, Presentation.MaxCornerRadius, v => { ps.CornerRadius = (float)v; ps.Corners = true; Apply(); }).View));
        panel.Children.Add(Horizontal(8,
            Check(Strings.Shadow, ps.Shadow, v => { ps.Shadow = v; Apply(); }),
            ColorControl(Strings.Shadow, ps.ShadowColor, c => { ps.ShadowColor = c; ps.Shadow = true; Apply(); })));
        panel.Children.Add(Horizontal(8,
            Label(Strings.ShadowBlur),
            Number(Strings.ShadowBlur, ps.ShadowBlur, 0, Presentation.MaxShadowBlur, v => { ps.ShadowBlur = (float)v; ps.Shadow = true; Apply(); }).View,
            Label(Strings.ShadowOffset),
            Number(Strings.ShadowOffset, ps.ShadowOffsetY, -Presentation.MaxShadowOffset, Presentation.MaxShadowOffset, v => { ps.ShadowOffsetY = (float)v; ps.Shadow = true; Apply(); }).View));
        panel.Children.Add(Check(Strings.ApplyToNewCaptures, ps.ApplyByDefault, v => settings.Presentation.ApplyByDefault = ps.ApplyByDefault = v));
        return panel;
    }

    // ---------------------------------------------------------------- Controles

    private ColorButton ColorControl(string tooltip, string value, Action<string> onChange, bool rebuild = false)
    {
        var button = new ColorButton(tooltip, ArgbColor.Parse(value, ArgbColor.Red), () => settings.RecentColors);
        button.ColorChosen += c =>
        {
            settings.AddRecentColor(c);
            onChange(c.ToString());
            if (rebuild) Rebuild();
            canvas.FocusCanvas();
        };
        button.EyedropperRequested += () =>
        {
            _eyedropperTarget = c =>
            {
                onChange(c.ToString());
                Rebuild();
            };
            canvas.SetTool(ToolKind.Eyedropper);
        };
        return button;
    }

    private static ToggleButton Toggle(string glyph, string tooltip, bool value, Action<bool> onChange)
    {
        var toggle = new ToggleButton { Content = Icon(glyph), IsChecked = value, Padding = new Thickness(8, 6, 8, 6) };
        toggle.Subtle().Tip(tooltip);
        toggle.Click += (_, _) => onChange(toggle.IsChecked == true);
        return toggle;
    }
}
