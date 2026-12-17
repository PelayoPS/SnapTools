using SnapTools.Core.Document;
using SnapTools.Core.Settings;

namespace SnapTools.Editor;

/// <summary>Traduce el estilo recordado de una herramienta a los estilos de los objetos, y al revés.</summary>
internal static class StyleFactory
{
    public static ArgbColor Color(this ToolStyleSettings s) => ArgbColor.Parse(s.Color, ArgbColor.Red);

    public static StrokeStyle Stroke(ToolStyleSettings s) => new(s.Color(), s.Width, s.Opacity, s.Dash);

    public static (ArrowHead Start, ArrowHead End) Heads(ToolStyleSettings s) => s.Arrow switch
    {
        ArrowStyle.Open => (ArrowHead.None, ArrowHead.Open),
        ArrowStyle.Double => (ArrowHead.Filled, ArrowHead.Filled),
        _ => (ArrowHead.None, ArrowHead.Filled),
    };

    public static RedactionObject Redaction(int id, RectF rect, ToolStyleSettings s) =>
        new(id, rect, s.Redaction, s.RedactionStrength, ArgbColor.Parse(s.Color, ArgbColor.Black));

    public static CounterObject Counter(int id, System.Numerics.Vector2 center, int number, ToolStyleSettings s) =>
        new(id, center, number, Math.Clamp(s.Width, CounterObject.MinRadius, CounterObject.MaxRadius), s.Color(), ContrastText(s.Color()));

    public static SpotlightObject Spotlight(int id, RectF rect, ToolStyleSettings s) => new(id, rect, s.SpotlightShape, s.Opacity);

    /// <summary>Blanco o negro, el que más contraste haga con el fondo.</summary>
    public static ArgbColor ContrastText(ArgbColor bg) =>
        0.299 * bg.R + 0.587 * bg.G + 0.114 * bg.B > 160 ? ArgbColor.Black : ArgbColor.White;

    public static TextStyle Text(ToolStyleSettings s) => new(
        s.FontFamily,
        s.FontSize,
        s.Color(),
        Bold: s.Bold,
        Background: s.TextBackground ? ArgbColor.Parse(s.TextBackgroundColor, ArgbColor.White) : null,
        Outline: s.TextOutline ? ArgbColor.Parse(s.TextOutlineColor, ArgbColor.White) : null);

    /// <summary>
    /// Aplica el estilo de la herramienta a un objeto ya dibujado (al cambiar un control con
    /// objetos seleccionados). Devuelve null si el objeto no admite ese estilo.
    /// </summary>
    public static Annotation? ApplyTo(Annotation obj, ToolStyleSettings s, ToolKind tool) => obj switch
    {
        StrokeObject st when tool is ToolKind.Pen or ToolKind.Highlighter or ToolKind.Select =>
            st with { Style = st.Style with { Color = s.Color(), Width = s.Width, Opacity = s.Opacity, Dash = st.Highlighter ? st.Style.Dash : s.Dash } },
        LineObject l when tool is ToolKind.Arrow or ToolKind.Line or ToolKind.Select =>
            ApplyLine(l, s, tool),
        ShapeObject sh when tool is ToolKind.Rectangle or ToolKind.Ellipse or ToolKind.Select =>
            sh with
            {
                Style = Stroke(s),
                Fill = s.Fill,
                FillColor = ArgbColor.Parse(s.FillColor, s.Color()),
            },
        TextObject t when tool is ToolKind.Text or ToolKind.Select => t with { Style = Text(s) },
        RedactionObject r when tool is ToolKind.Redact or ToolKind.Select =>
            r with { Kind = s.Redaction, Strength = s.RedactionStrength, Color = ArgbColor.Parse(s.Color, ArgbColor.Black) },
        CounterObject c when tool is ToolKind.Counter or ToolKind.Select =>
            c with { Radius = Math.Clamp(s.Width, CounterObject.MinRadius, CounterObject.MaxRadius), Fill = s.Color(), TextColor = ContrastText(s.Color()) },
        SpotlightObject sp when tool is ToolKind.Spotlight or ToolKind.Select => sp with { Shape = s.SpotlightShape, Dim = s.Opacity },
        _ => null,
    };

    private static LineObject ApplyLine(LineObject l, ToolStyleSettings s, ToolKind tool)
    {
        var updated = l with { Style = Stroke(s) };
        if (tool == ToolKind.Arrow || (tool == ToolKind.Select && l.IsArrow))
        {
            var (start, end) = Heads(s);
            updated = updated with { StartHead = start, EndHead = end };
        }
        return updated;
    }

    /// <summary>Herramienta que corresponde a un objeto, para mostrar sus propiedades al seleccionarlo.</summary>
    public static ToolKind ToolFor(Annotation obj) => obj switch
    {
        StrokeObject { Highlighter: true } => ToolKind.Highlighter,
        StrokeObject => ToolKind.Pen,
        LineObject { IsArrow: true } => ToolKind.Arrow,
        LineObject => ToolKind.Line,
        ShapeObject { Kind: ShapeKind.Ellipse } => ToolKind.Ellipse,
        ShapeObject => ToolKind.Rectangle,
        TextObject => ToolKind.Text,
        RedactionObject => ToolKind.Redact,
        CounterObject => ToolKind.Counter,
        SpotlightObject => ToolKind.Spotlight,
        _ => ToolKind.Select,
    };

    /// <summary>Lleva el estilo de un objeto al estilo de herramienta (para editar lo seleccionado).</summary>
    public static ToolStyleSettings FromObject(Annotation obj, ToolStyleSettings baseStyle)
    {
        var s = baseStyle.Clone();
        switch (obj)
        {
            case StrokeObject st:
                CopyStroke(st.Style, s);
                break;
            case LineObject l:
                CopyStroke(l.Style, s);
                s.Arrow = (l.StartHead, l.EndHead) switch
                {
                    (ArrowHead.Filled, ArrowHead.Filled) => ArrowStyle.Double,
                    (_, ArrowHead.Open) => ArrowStyle.Open,
                    _ => ArrowStyle.Filled,
                };
                break;
            case ShapeObject sh:
                CopyStroke(sh.Style, s);
                s.Fill = sh.Fill;
                s.FillColor = sh.FillColor.ToString();
                break;
            case TextObject t:
                s.Color = t.Style.Color.ToString();
                s.FontFamily = t.Style.FontFamily;
                s.FontSize = t.Style.FontSize;
                s.Bold = t.Style.Bold;
                s.TextBackground = t.Style.Background is not null;
                if (t.Style.Background is { } bg) s.TextBackgroundColor = bg.ToString();
                s.TextOutline = t.Style.Outline is not null;
                if (t.Style.Outline is { } o) s.TextOutlineColor = o.ToString();
                break;
            case RedactionObject r:
                s.Redaction = r.Kind;
                s.RedactionStrength = r.Strength;
                s.Color = r.Color.ToString();
                break;
            case CounterObject c:
                s.Color = c.Fill.ToString();
                s.Width = c.Radius;
                break;
            case SpotlightObject sp:
                s.SpotlightShape = sp.Shape;
                s.Opacity = sp.Dim;
                break;
        }
        return s;
    }

    private static void CopyStroke(StrokeStyle style, ToolStyleSettings s)
    {
        s.Color = style.Color.ToString();
        s.Width = style.Width;
        s.Opacity = style.Opacity;
        s.Dash = style.Dash;
    }
}
