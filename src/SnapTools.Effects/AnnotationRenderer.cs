using System.Numerics;
using System.Runtime.CompilerServices;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Text;
using SnapTools.Core.Document;
using Windows.Foundation;
using Windows.UI;

namespace SnapTools.Effects;

/// <summary>
/// Dibuja los objetos del documento con Win2D. Lo usan el lienzo y la exportación:
/// lo que se ve es lo que se exporta. Las coordenadas son píxeles de la imagen: quien llama
/// fija la transformación de la sesión.
/// </summary>
public static class AnnotationRenderer
{
    // Geometrías y layouts cacheados por objeto inmutable: si el objeto no cambia, no se recalculan.
    private static readonly ConditionalWeakTable<StrokeObject, CanvasGeometry> s_strokeCache = new();
    private static readonly ConditionalWeakTable<TextObject, CanvasTextLayout> s_textCache = new();
    private static readonly ConditionalWeakTable<CounterObject, CanvasTextLayout> s_counterCache = new();

    public static Color ToColor(ArgbColor c) => Color.FromArgb(c.A, c.R, c.G, c.B);

    public static void Draw(CanvasDrawingSession ds, Annotation annotation)
    {
        switch (annotation)
        {
            case StrokeObject s:
                DrawStroke(ds, s);
                break;
            case LineObject l:
                WithOpacity(ds, l.Style.Opacity, () => DrawLine(ds, l));
                break;
            case ShapeObject sh:
                WithOpacity(ds, sh.Style.Opacity, () => DrawShape(ds, sh));
                break;
            case TextObject t:
                DrawText(ds, t);
                break;
            case CounterObject c:
                DrawCounter(ds, c);
                break;
            // SpotlightObject: lo pinta DocumentRenderer, que conoce todas las zonas de foco.
        }
    }

    // ---------------------------------------------------------------- Contador

    private static void DrawCounter(CanvasDrawingSession ds, CounterObject c)
    {
        ds.FillCircle(c.Center, c.Radius, ToColor(c.Fill));
        ds.DrawCircle(c.Center, c.Radius, ToColor(ArgbColor.White.WithAlpha(230)), MathF.Max(1.5f, c.Radius / 8));
        var layout = s_counterCache.GetValue(c, key =>
        {
            string text = key.Number.ToString(System.Globalization.CultureInfo.InvariantCulture);
            // El número ocupa ~1,1 radios de alto; con 3+ cifras se reduce para que quepa.
            float size = key.Radius * (text.Length >= 3 ? 0.8f : 1.1f);
            using var format = new CanvasTextFormat
            {
                FontFamily = "Segoe UI",
                FontSize = MathF.Max(4, size),
                FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                HorizontalAlignment = CanvasHorizontalAlignment.Center,
                VerticalAlignment = CanvasVerticalAlignment.Center,
                WordWrapping = CanvasWordWrapping.NoWrap,
            };
            return new CanvasTextLayout(ds, text, format, key.Radius * 2, key.Radius * 2);
        });
        ds.DrawTextLayout(layout, c.Center - new Vector2(c.Radius, c.Radius), ToColor(c.TextColor));
    }

    /// <summary>Opacidad aplicada al objeto entero (capa), sin oscurecer las zonas que se solapan.</summary>
    private static void WithOpacity(CanvasDrawingSession ds, float opacity, Action draw)
    {
        if (opacity >= 0.999f)
        {
            draw();
            return;
        }
        using (ds.CreateLayer(opacity)) draw();
    }

    // No dependen del dispositivo ni cambian: se comparten, porque crear uno por objeto y fotograma se nota.
    private static readonly CanvasStrokeStyle s_solid = CreateStrokeStyle(CanvasDashStyle.Solid);
    private static readonly CanvasStrokeStyle s_dash = CreateStrokeStyle(CanvasDashStyle.Dash);
    private static readonly CanvasStrokeStyle s_dot = CreateStrokeStyle(CanvasDashStyle.Dot);
    private static readonly CanvasStrokeStyle s_roundJoin = new() { LineJoin = CanvasLineJoin.Round };

    private static CanvasStrokeStyle StrokeStyleFor(DashStyle dash) => dash switch
    {
        DashStyle.Dash => s_dash,
        DashStyle.Dot => s_dot,
        _ => s_solid,
    };

    private static CanvasStrokeStyle CreateStrokeStyle(CanvasDashStyle dash) => new()
    {
        DashStyle = dash,
        StartCap = CanvasCapStyle.Round,
        EndCap = CanvasCapStyle.Round,
        DashCap = CanvasCapStyle.Round,
        LineJoin = CanvasLineJoin.Round,
    };

    // ---------------------------------------------------------------- Lápiz y resaltador

    private static void DrawStroke(CanvasDrawingSession ds, StrokeObject s)
    {
        var color = s.Style.Color;
        if (s.Points.Length == 1)
        {
            if (s.Highlighter) DrawHighlighter(ds, () => ds.FillCircle(s.Points[0], s.Style.Width / 2, ToColor(HighlighterColor(s.Style))));
            else WithOpacity(ds, s.Style.Opacity, () => ds.FillCircle(s.Points[0], s.Style.Width / 2, ToColor(color)));
            return;
        }

        // El trazo que se está dibujando cambia con cada movimiento: guardarlo solo acumularía memoria nativa.
        using var preview = s.Id < 0 ? BuildSmoothPath(ds, s.Points.AsSpan()) : null;
        var geometry = preview ?? s_strokeCache.GetValue(s, key => BuildSmoothPath(ds, key.Points.AsSpan()));
        var style = StrokeStyleFor(s.Style.Dash);
        if (s.Highlighter)
        {
            DrawHighlighter(ds, () => ds.DrawGeometry(geometry, ToColor(HighlighterColor(s.Style)), s.Style.Width, style));
        }
        else
        {
            WithOpacity(ds, s.Style.Opacity, () => ds.DrawGeometry(geometry, ToColor(color), s.Style.Width, style));
        }
    }

    /// <summary>
    /// Resaltador: mezcla "mínimo" (oscurecer). El texto oscuro de debajo sigue igual de
    /// oscuro y el fondo claro toma el color, como un rotulador real. La opacidad aclara el color
    /// hacia el blanco en lugar de usar transparencia.
    /// </summary>
    private static void DrawHighlighter(CanvasDrawingSession ds, Action draw)
    {
        var previous = ds.Blend;
        ds.Blend = CanvasBlend.Min;
        try { draw(); }
        finally { ds.Blend = previous; }
    }

    internal static ArgbColor HighlighterColor(StrokeStyle style)
    {
        float a = Math.Clamp(style.Opacity, 0, 1);
        byte Lerp(byte c) => (byte)MathF.Round(255 - (255 - c) * a);
        return new ArgbColor(255, Lerp(style.Color.R), Lerp(style.Color.G), Lerp(style.Color.B));
    }

    /// <summary>Suavizado del trazo a mano alzada: spline Catmull-Rom convertida a Béziers cúbicas.</summary>
    public static CanvasGeometry BuildSmoothPath(ICanvasResourceCreator device, ReadOnlySpan<Vector2> pts)
    {
        using var builder = new CanvasPathBuilder(device);
        builder.BeginFigure(pts[0]);
        if (pts.Length == 2)
        {
            builder.AddLine(pts[1]);
        }
        else
        {
            for (int i = 0; i < pts.Length - 1; i++)
            {
                var p0 = pts[Math.Max(i - 1, 0)];
                var p1 = pts[i];
                var p2 = pts[i + 1];
                var p3 = pts[Math.Min(i + 2, pts.Length - 1)];
                builder.AddCubicBezier(p1 + (p2 - p0) / 6f, p2 - (p3 - p1) / 6f, p2);
            }
        }
        builder.EndFigure(CanvasFigureLoop.Open);
        return CanvasGeometry.CreatePath(builder);
    }

    // ---------------------------------------------------------------- Líneas y flechas

    private static void DrawLine(CanvasDrawingSession ds, LineObject l)
    {
        var color = ToColor(l.Style.Color);
        var dir = l.End - l.Start;
        float length = dir.Length();
        var style = StrokeStyleFor(l.Style.Dash);
        if (length < 0.01f)
        {
            ds.FillCircle(l.Start, l.Style.Width / 2, color);
            return;
        }
        dir /= length;
        float head = MathF.Min(l.HeadLength, length * 0.6f);

        // Con punta rellena, la línea termina en la base de la punta para que no asome.
        var start = l.StartHead == ArrowHead.Filled ? l.Start + dir * head * 0.8f : l.Start;
        var end = l.EndHead == ArrowHead.Filled ? l.End - dir * head * 0.8f : l.End;
        ds.DrawLine(start, end, color, l.Style.Width, style);

        DrawHead(ds, l.EndHead, l.End, dir, head, l.Style.Width, color);
        DrawHead(ds, l.StartHead, l.Start, -dir, head, l.Style.Width, color);
    }

    private static void DrawHead(CanvasDrawingSession ds, ArrowHead kind, Vector2 tip, Vector2 dir, float length, float width, Color color)
    {
        if (kind == ArrowHead.None) return;
        var normal = new Vector2(-dir.Y, dir.X);
        float half = length * 0.55f;
        var baseCenter = tip - dir * length;
        var left = baseCenter + normal * half;
        var right = baseCenter - normal * half;

        if (kind == ArrowHead.Filled)
        {
            using var geometry = CanvasGeometry.CreatePolygon(ds, [tip, left, right]);
            ds.FillGeometry(geometry, color);
            ds.DrawGeometry(geometry, color, MathF.Min(width, 3), s_roundJoin); // suaviza las esquinas
        }
        else
        {
            var style = StrokeStyleFor(DashStyle.Solid);
            ds.DrawLine(tip, left, color, width, style);
            ds.DrawLine(tip, right, color, width, style);
        }
    }

    // ---------------------------------------------------------------- Formas

    private static void DrawShape(CanvasDrawingSession ds, ShapeObject s)
    {
        var r = s.Rect;
        var rect = new Rect(r.X, r.Y, r.Width, r.Height);
        var style = StrokeStyleFor(s.Style.Dash);
        var stroke = ToColor(s.Style.Color);
        var fill = ToColor(s.FillColor);
        if (s.Kind == ShapeKind.Rectangle)
        {
            if (s.HasFill) ds.FillRectangle(rect, fill);
            if (s.HasOutline) ds.DrawRectangle(rect, stroke, s.Style.Width, style);
        }
        else
        {
            var c = r.Center;
            if (s.HasFill) ds.FillEllipse(c, r.Width / 2, r.Height / 2, fill);
            if (s.HasOutline) ds.DrawEllipse(c, r.Width / 2, r.Height / 2, stroke, s.Style.Width, style);
        }
    }

    // ---------------------------------------------------------------- Texto

    public static CanvasTextFormat CreateTextFormat(TextStyle style) => new()
    {
        FontFamily = style.FontFamily,
        FontSize = style.FontSize,
        FontWeight = style.Bold ? Microsoft.UI.Text.FontWeights.Bold : Microsoft.UI.Text.FontWeights.Normal,
        FontStyle = style.Italic ? Windows.UI.Text.FontStyle.Italic : Windows.UI.Text.FontStyle.Normal,
        WordWrapping = CanvasWordWrapping.NoWrap,
    };

    public static CanvasTextLayout CreateTextLayout(ICanvasResourceCreator device, string text, TextStyle style)
    {
        using var format = CreateTextFormat(style);
        return new CanvasTextLayout(device, text.Length == 0 ? " " : text, format, 0, 0);
    }

    /// <summary>Tamaño del texto con la fuente real, para guardarlo en el <see cref="TextObject"/>.</summary>
    public static Vector2 MeasureText(ICanvasResourceCreator device, string text, TextStyle style)
    {
        using var layout = CreateTextLayout(device, text, style);
        var b = layout.LayoutBounds;
        return new Vector2((float)Math.Ceiling(b.Width), (float)Math.Ceiling(b.Height));
    }

    /// <summary>Fondo del texto, si lo tiene. También lo usa el editor mientras se escribe: así no salta al confirmar.</summary>
    public static void DrawTextBackground(CanvasDrawingSession ds, Vector2 position, Vector2 size, TextStyle style)
    {
        if (style.Background is not { } background) return;
        float pad = style.BackgroundPadding;
        ds.FillRoundedRectangle(new Rect(position.X - pad, position.Y - pad, size.X + 2 * pad, size.Y + 2 * pad), pad, pad, ToColor(background));
    }

    private static void DrawText(CanvasDrawingSession ds, TextObject t)
    {
        var layout = s_textCache.GetValue(t, key => CreateTextLayout(ds, key.Text, key.Style));
        DrawTextBackground(ds, t.Position, t.Size, t.Style);
        if (t.Style.Outline is { } outline)
        {
            using var geometry = CanvasGeometry.CreateText(layout);
            ds.DrawGeometry(geometry, t.Position, ToColor(outline), MathF.Max(2, t.Style.FontSize / 8), s_roundJoin);
        }
        ds.DrawTextLayout(layout, t.Position, ToColor(t.Style.Color));
    }
}
