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

/// <summary>Estilo recordado de una herramienta (UI-04). Cada herramienta usa solo los campos que le afectan.</summary>
public sealed class ToolStyleSettings
{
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

    public ToolStyleSettings Clone() => (ToolStyleSettings)MemberwiseClone();

    public ToolStyleSettings Normalize()
    {
        Width = Math.Clamp(Width, 1, 100);
        Opacity = Math.Clamp(Opacity, 0.05f, 1);
        FontSize = Math.Clamp(FontSize, 6, 400);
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

    /// <summary>Últimos valores de borde y sombra (BRD-01…03), para volver a activarlos con un clic.</summary>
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

    /// <summary>Pone el color al principio de los recientes, sin duplicados (UI-03).</summary>
    public void AddRecentColor(ArgbColor color)
    {
        var text = color.ToString();
        RecentColors.RemoveAll(c => string.Equals(c, text, StringComparison.OrdinalIgnoreCase));
        RecentColors.Insert(0, text);
        if (RecentColors.Count > MaxRecentColors) RecentColors.RemoveRange(MaxRecentColors, RecentColors.Count - MaxRecentColors);
    }

    public EditorSettings Normalize()
    {
        Tools ??= [];
        RecentColors ??= [];
        Presentation = (Presentation ?? new PresentationSettings()).Normalize();
        foreach (var style in Tools.Values) style?.Normalize();
        RecentColors.RemoveAll(c => !ArgbColor.TryParse(c, out _));
        if (RecentColors.Count > MaxRecentColors) RecentColors.RemoveRange(MaxRecentColors, RecentColors.Count - MaxRecentColors);
        if (!LastTool.IsRememberable()) LastTool = ToolKind.Arrow;
        return this;
    }
}

/// <summary>Borde, esquinas y sombra recordados entre capturas.</summary>
public sealed class PresentationSettings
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

    public PresentationSettings Normalize()
    {
        BorderWidth = Math.Clamp(BorderWidth, 1, 200);
        CornerRadius = Math.Clamp(CornerRadius, 1, 500);
        ShadowBlur = Math.Clamp(ShadowBlur, 0, 200);
        ShadowOffsetX = Math.Clamp(ShadowOffsetX, -200, 200);
        ShadowOffsetY = Math.Clamp(ShadowOffsetY, -200, 200);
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
