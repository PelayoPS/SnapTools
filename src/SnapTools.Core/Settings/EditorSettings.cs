using SnapTools.Core.Document;

namespace SnapTools.Core.Settings;

/// <summary>Herramientas del editor. El nombre se usa como clave en settings.json.</summary>
public enum ToolKind
{
    Select,
    Pen,
    Highlighter,
    Arrow,
    Line,
    Rectangle,
    Ellipse,
    Text,
    Eraser,
    Crop,
    Eyedropper,
    Redact,
    Counter,
    Spotlight,
}

public static class ToolKindExtensions
{
    /// <summary>Las herramientas puntuales (cuentagotas, recorte, borrador) no se recuerdan como última herramienta.</summary>
    public static bool IsRememberable(this ToolKind tool) => tool is not (ToolKind.Eyedropper or ToolKind.Crop or ToolKind.Eraser);
}

/// <summary>Estilo recordado de una herramienta. Cada herramienta usa solo los campos que le afectan.</summary>
public sealed record ToolStyleSettings
{
    public const float MinWidth = 1, MaxWidth = 100, MinFontSize = 6, MaxFontSize = 400;

    public string Color { get; set; } = "#E81123";
    public float Width { get; set; } = 4;
    public float Opacity { get; set; } = 1;
    public DashStyle Dash { get; set; } = DashStyle.Solid;
    public ArrowStyle Arrow { get; set; } = ArrowStyle.Filled;
    public FillMode Fill { get; set; } = FillMode.Outline;
    public string FillColor { get; set; } = "#E81123";
    public string FontFamily { get; set; } = "Segoe UI";
    public float FontSize { get; set; } = 24;
    public bool Bold { get; set; }
    public bool TextBackground { get; set; }
    public string TextBackgroundColor { get; set; } = "#FFFFFF";
    public bool TextOutline { get; set; }
    public string TextOutlineColor { get; set; } = "#FFFFFF";
    public RedactionKind Redaction { get; set; } = RedactionKind.Pixelate;
    public float RedactionStrength { get; set; } = 12;
    public ShapeKind SpotlightShape { get; set; } = ShapeKind.Rectangle;

    public ToolStyleSettings Normalize()
    {
        Width = Math.Clamp(Width, MinWidth, MaxWidth);
        Opacity = Math.Clamp(Opacity, 0.05f, 1);
        FontSize = Math.Clamp(FontSize, MinFontSize, MaxFontSize);
        RedactionStrength = Math.Clamp(RedactionStrength, RedactionObject.MinStrength, RedactionObject.MaxStrength);
        if (!ArgbColor.TryParse(Color, out _)) Color = "#E81123";
        if (!ArgbColor.TryParse(FillColor, out _)) FillColor = Color;
        if (!ArgbColor.TryParse(TextBackgroundColor, out _)) TextBackgroundColor = "#FFFFFF";
        if (!ArgbColor.TryParse(TextOutlineColor, out _)) TextOutlineColor = "#FFFFFF";
        if (string.IsNullOrWhiteSpace(FontFamily)) FontFamily = "Segoe UI";
        return this;
    }

    public static ToolStyleSettings DefaultFor(ToolKind tool) => tool switch
    {
        ToolKind.Pen => new() { Width = 4 },
        ToolKind.Highlighter => new() { Color = "#FFE600", Width = 18, Opacity = 0.5f },
        ToolKind.Arrow => new() { Width = 5 },
        ToolKind.Line => new() { Width = 4 },
        ToolKind.Rectangle or ToolKind.Ellipse => new() { Width = 4, FillColor = "#E81123" },
        ToolKind.Text => new() { Width = 1, FontSize = 24, Bold = true },
        ToolKind.Redact => new() { Color = "#000000" },
        ToolKind.Counter => new() { Width = 16 },
        ToolKind.Spotlight => new() { Opacity = SpotlightObject.DefaultDim },
        _ => new(),
    };
}

public sealed class EditorSettings
{
    public const int MaxRecentColors = 8;

    public Dictionary<ToolKind, ToolStyleSettings> Tools { get; set; } = [];

    public List<string> RecentColors { get; set; } = [];

    public ToolKind LastTool { get; set; } = ToolKind.Arrow;

    /// <summary>Últimos valores de borde y sombra, para volver a activarlos con un clic.</summary>
    public PresentationSettings Presentation { get; set; } = new();

    public ToolStyleSettings StyleFor(ToolKind tool)
    {
        if (!Tools.TryGetValue(tool, out var style) || style is null)
        {
            style = ToolStyleSettings.DefaultFor(tool);
            Tools[tool] = style;
        }
        return style;
    }

    /// <summary>Pone el color al principio de los recientes, sin duplicados.</summary>
    public void AddRecentColor(ArgbColor color)
    {
        var text = color.ToString();
        RecentColors.RemoveAll(c => string.Equals(c, text, StringComparison.OrdinalIgnoreCase));
        RecentColors.Insert(0, text);
        TrimRecentColors();
    }

    private void TrimRecentColors()
    {
        if (RecentColors.Count > MaxRecentColors) RecentColors.RemoveRange(MaxRecentColors, RecentColors.Count - MaxRecentColors);
    }

    /// <summary>Copia independiente: cambiarla no cambia esta.</summary>
    public EditorSettings Clone() => new()
    {
        Tools = Tools.Where(t => t.Value is not null).ToDictionary(t => t.Key, t => t.Value with { }),
        RecentColors = [.. RecentColors],
        LastTool = LastTool,
        Presentation = Presentation with { },
    };

    /// <summary>
    /// Trae lo que ha cambiado un editor desde que se abrió y deja lo demás: mientras tanto, otro editor o la
    /// ventana de configuración pueden haber guardado lo suyo.
    /// </summary>
    /// <param name="opened">Cómo estaban sus ajustes al abrirse.</param>
    /// <param name="current">Cómo están ahora.</param>
    public void MergeChanges(EditorSettings opened, EditorSettings current)
    {
        foreach (var (tool, style) in current.Tools)
        {
            if (style != opened.Tools.GetValueOrDefault(tool, ToolStyleSettings.DefaultFor(tool))) Tools[tool] = style with { };
        }

        // Cada color usado pasa al principio: los usados son los que hay que saltarse para que el resto siga en el orden de antes.
        int used = 0;
        while (!IsSubsequence(current.RecentColors.Skip(used), opened.RecentColors)) used++;
        foreach (var text in current.RecentColors.Take(used).Reverse())
        {
            if (ArgbColor.TryParse(text, out var color)) AddRecentColor(color);
        }

        if (current.LastTool != opened.LastTool) LastTool = current.LastTool;

        // "Aplicar a cada captura nueva" también se cambia en la configuración: va aparte de los valores.
        bool applyByDefault = current.Presentation.ApplyByDefault != opened.Presentation.ApplyByDefault
            ? current.Presentation.ApplyByDefault
            : Presentation.ApplyByDefault;
        if (current.Presentation with { ApplyByDefault = false } != opened.Presentation with { ApplyByDefault = false }) Presentation = current.Presentation with { };
        Presentation.ApplyByDefault = applyByDefault;
    }

    private static bool IsSubsequence(IEnumerable<string> items, List<string> list)
    {
        int next = 0;
        foreach (var item in items)
        {
            int found = list.FindIndex(next, c => string.Equals(c, item, StringComparison.OrdinalIgnoreCase));
            if (found < 0) return false;
            next = found + 1;
        }
        return true;
    }

    public EditorSettings Normalize()
    {
        Tools ??= [];
        RecentColors ??= [];
        Presentation = (Presentation ?? new PresentationSettings()).Normalize();
        foreach (var style in Tools.Values) style?.Normalize();
        RecentColors.RemoveAll(c => !ArgbColor.TryParse(c, out _));
        TrimRecentColors();
        if (!LastTool.IsRememberable()) LastTool = ToolKind.Arrow;
        return this;
    }
}

/// <summary>Borde, esquinas y sombra recordados entre capturas.</summary>
public sealed record PresentationSettings
{
    public float BorderWidth { get; set; } = 4;
    public string BorderColor { get; set; } = "#202020";
    public float CornerRadius { get; set; } = 8;
    public string ShadowColor { get; set; } = "#6E000000";
    public float ShadowBlur { get; set; } = 16;
    public float ShadowOffsetX { get; set; }
    public float ShadowOffsetY { get; set; } = 6;

    /// <summary>Aplicar borde/sombra automáticamente a cada captura nueva.</summary>
    public bool ApplyByDefault { get; set; }
    public bool Border { get; set; } = true;
    public bool Corners { get; set; } = true;
    public bool Shadow { get; set; } = true;

    /// <summary>Copia con las partes de una presentación; de las que no tiene se conservan los valores recordados.</summary>
    public PresentationSettings With(Presentation p)
    {
        var s = this with { };
        s.Border = p.BorderWidth > 0;
        s.Corners = p.CornerRadius > 0;
        s.Shadow = p.Shadow;
        if (s.Border) (s.BorderWidth, s.BorderColor) = (p.BorderWidth, p.BorderColor.ToString());
        if (s.Corners) s.CornerRadius = p.CornerRadius;
        if (s.Shadow)
        {
            (s.ShadowColor, s.ShadowBlur) = (p.ShadowColor.ToString(), p.ShadowBlur);
            (s.ShadowOffsetX, s.ShadowOffsetY) = (p.ShadowOffset.X, p.ShadowOffset.Y);
        }
        return s;
    }

    public PresentationSettings Normalize()
    {
        BorderWidth = Math.Clamp(BorderWidth, 1, Document.Presentation.MaxBorderWidth);
        CornerRadius = Math.Clamp(CornerRadius, 1, Document.Presentation.MaxCornerRadius);
        ShadowBlur = Math.Clamp(ShadowBlur, 0, Document.Presentation.MaxShadowBlur);
        ShadowOffsetX = Math.Clamp(ShadowOffsetX, -Document.Presentation.MaxShadowOffset, Document.Presentation.MaxShadowOffset);
        ShadowOffsetY = Math.Clamp(ShadowOffsetY, -Document.Presentation.MaxShadowOffset, Document.Presentation.MaxShadowOffset);
        if (!ArgbColor.TryParse(BorderColor, out _)) BorderColor = "#202020";
        if (!ArgbColor.TryParse(ShadowColor, out _)) ShadowColor = "#6E000000";
        return this;
    }

    /// <summary>Presentación del documento con las partes activadas.</summary>
    public Presentation ToPresentation() => new(
        Border ? BorderWidth : 0,
        ArgbColor.Parse(BorderColor, ArgbColor.Black),
        Corners ? CornerRadius : 0,
        Shadow,
        ArgbColor.Parse(ShadowColor, ArgbColor.Black.WithAlpha(110)),
        ShadowBlur,
        new System.Numerics.Vector2(ShadowOffsetX, ShadowOffsetY));
}
