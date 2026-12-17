using System.Collections.Immutable;
using System.Numerics;
using System.Text.Json.Serialization;

namespace SnapTools.Core.Document;

/// <summary>
/// Objeto dibujado sobre la captura. Inmutable: cada edición produce una instancia nueva con el
/// mismo <see cref="Id"/>, lo que hace el deshacer/rehacer trivial y seguro (§5.2 del plan).
/// Coordenadas en píxeles de la imagen base.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(StrokeObject), "stroke")]
[JsonDerivedType(typeof(LineObject), "line")]
[JsonDerivedType(typeof(ShapeObject), "shape")]
[JsonDerivedType(typeof(TextObject), "text")]
[JsonDerivedType(typeof(RedactionObject), "redaction")]
[JsonDerivedType(typeof(CounterObject), "counter")]
[JsonDerivedType(typeof(SpotlightObject), "spotlight")]
public abstract record Annotation(int Id)
{
    /// <summary>Rectángulo de la geometría, sin grosor de trazo: es el que se redimensiona.</summary>
    [JsonIgnore]
    public abstract RectF Frame { get; }

    /// <summary>Área que ocupa al pintarse (incluye grosor, puntas de flecha, contorno).</summary>
    [JsonIgnore]
    public virtual RectF Bounds => Frame.Inflate(Padding);

    protected virtual float Padding => 2;

    public abstract bool HitTest(Vector2 p, float tolerance);

    public abstract Annotation Offset(Vector2 delta);

    /// <summary>Redimensiona proyectando la geometría del marco <paramref name="from"/> al marco <paramref name="to"/>.</summary>
    public abstract Annotation Transform(RectF from, RectF to);

    /// <summary>
    /// Proyecta la geometría con <paramref name="map"/> (rotar, voltear, redimensionar la imagen, EDT-02/03)
    /// y escala grosores y tamaños por <paramref name="scale"/>. El texto no se gira: conserva su orientación.
    /// </summary>
    public abstract Annotation Remap(Func<Vector2, Vector2> map, float scale);

    /// <summary>Memoria aproximada, para limitar el historial de deshacer.</summary>
    [JsonIgnore]
    public virtual long EstimatedBytes => 128;

    protected static RectF MapRect(RectF r, Func<Vector2, Vector2> map) => RectF.FromPoints(map(r.TopLeft), map(r.BottomRight));
}

/// <summary>Lápiz o resaltador (DRW-01, DRW-02).</summary>
public sealed record StrokeObject(int Id, ImmutableArray<Vector2> Points, StrokeStyle Style, bool Highlighter) : Annotation(Id)
{
    [JsonIgnore]
    public override RectF Frame => RectF.Bounding(Points.AsSpan());

    protected override float Padding => Style.Width / 2 + 1;

    public override bool HitTest(Vector2 p, float tolerance) =>
        Bounds.Inflate(tolerance).Contains(p) &&
        GeometryMath.DistanceToPolyline(p, Points.AsSpan()) <= Style.Width / 2 + tolerance;

    public override Annotation Offset(Vector2 delta) => this with { Points = Points.Select(p => p + delta).ToImmutableArray() };

    public override Annotation Transform(RectF from, RectF to) => this with { Points = Points.Select(p => from.MapTo(p, to)).ToImmutableArray() };

    public override Annotation Remap(Func<Vector2, Vector2> map, float scale) =>
        this with { Points = Points.Select(map).ToImmutableArray(), Style = Style.Scaled(scale) };

    [JsonIgnore]
    public override long EstimatedBytes => 128 + Points.Length * 8L;
}

/// <summary>Línea o flecha (DRW-03, DRW-04): una línea con puntas opcionales en cada extremo.</summary>
public sealed record LineObject(int Id, Vector2 Start, Vector2 End, StrokeStyle Style, ArrowHead StartHead = ArrowHead.None, ArrowHead EndHead = ArrowHead.None)
    : Annotation(Id)
{
    [JsonIgnore]
    public bool IsArrow => StartHead != ArrowHead.None || EndHead != ArrowHead.None;

    [JsonIgnore]
    public override RectF Frame => RectF.FromPoints(Start, End);

    /// <summary>Longitud de la punta de flecha en función del grosor.</summary>
    [JsonIgnore]
    public float HeadLength => MathF.Max(10, Style.Width * 4);

    protected override float Padding => IsArrow ? HeadLength : Style.Width / 2 + 1;

    public override bool HitTest(Vector2 p, float tolerance) =>
        GeometryMath.DistanceToSegment(p, Start, End) <= MathF.Max(Style.Width / 2, IsArrow ? Style.Width : 0) + tolerance;

    public override Annotation Offset(Vector2 delta) => this with { Start = Start + delta, End = End + delta };

    public override Annotation Transform(RectF from, RectF to) => this with { Start = from.MapTo(Start, to), End = from.MapTo(End, to) };

    public override Annotation Remap(Func<Vector2, Vector2> map, float scale) =>
        this with { Start = map(Start), End = map(End), Style = Style.Scaled(scale) };
}

/// <summary>Rectángulo o elipse (DRW-05).</summary>
public sealed record ShapeObject(int Id, ShapeKind Kind, RectF Rect, StrokeStyle Style, FillMode Fill, ArgbColor FillColor) : Annotation(Id)
{
    [JsonIgnore]
    public override RectF Frame => Rect;

    protected override float Padding => Style.Width / 2 + 1;

    [JsonIgnore]
    public bool HasOutline => Fill != FillMode.Fill;

    [JsonIgnore]
    public bool HasFill => Fill != FillMode.Outline;

    public override bool HitTest(Vector2 p, float tolerance)
    {
        if (!Bounds.Inflate(tolerance).Contains(p)) return false;
        bool inside = Kind == ShapeKind.Rectangle ? Rect.Contains(p) : GeometryMath.InsideEllipse(p, Rect);
        if (HasFill && inside) return true;
        float d = Kind == ShapeKind.Rectangle ? GeometryMath.DistanceToRectOutline(p, Rect) : GeometryMath.DistanceToEllipseOutline(p, Rect);
        return d <= Style.Width / 2 + tolerance;
    }

    public override Annotation Offset(Vector2 delta) => this with { Rect = Rect.Offset(delta) };

    public override Annotation Transform(RectF from, RectF to) =>
        this with { Rect = RectF.FromPoints(from.MapTo(Rect.TopLeft, to), from.MapTo(Rect.BottomRight, to)) };

    public override Annotation Remap(Func<Vector2, Vector2> map, float scale) =>
        this with { Rect = MapRect(Rect, map), Style = Style.Scaled(scale) };
}

/// <summary>
/// Texto (DRW-06). <see cref="Size"/> lo mide el editor con el motor de texto real al confirmar,
/// porque Core no tiene acceso a las fuentes.
/// </summary>
public sealed record TextObject(int Id, Vector2 Position, string Text, TextStyle Style, Vector2 Size) : Annotation(Id)
{
    /// <summary>Margen interior del fondo alrededor del texto.</summary>
    [JsonIgnore]
    public float BackgroundPadding => Style.Background is null ? 0 : MathF.Round(Style.FontSize * 0.25f);

    [JsonIgnore]
    public override RectF Frame => new(Position.X, Position.Y, Size.X, Size.Y);

    protected override float Padding => BackgroundPadding + (Style.Outline is null ? 1 : Style.FontSize / 8 + 1);

    public override bool HitTest(Vector2 p, float tolerance) => Bounds.Inflate(tolerance).Contains(p);

    public override Annotation Offset(Vector2 delta) => this with { Position = Position + delta };

    /// <summary>Redimensionar un texto escala la fuente según la altura.</summary>
    public override Annotation Transform(RectF from, RectF to)
    {
        float scale = from.Height <= 0 ? 1 : to.Height / from.Height;
        float fontSize = Math.Clamp(Style.FontSize * scale, 4, 1000);
        float k = fontSize / Style.FontSize;
        return this with
        {
            Position = from.MapTo(Position, to),
            Style = Style with { FontSize = fontSize },
            Size = Size * k,
        };
    }

    /// <summary>El texto no se gira ni se refleja: se mueve su centro y se escala la fuente.</summary>
    public override Annotation Remap(Func<Vector2, Vector2> map, float scale)
    {
        float fontSize = Math.Clamp(Style.FontSize * scale, 4, 1000);
        var size = Size * (fontSize / Style.FontSize);
        var center = MapRect(Frame, map).Center;
        return this with { Position = center - size / 2, Style = Style with { FontSize = fontSize }, Size = size };
    }

    [JsonIgnore]
    public override long EstimatedBytes => 128 + Text.Length * 2L;
}

/// <summary>Tipo de censura (CEN-01…03).</summary>
public enum RedactionKind { Pixelate, Blur, Solid }

/// <summary>
/// Censura de un área (CEN-01…04). Actúa sobre <b>todo lo pintado debajo</b> de ella en orden Z
/// (§5.3 del plan) y al exportar los píxeles originales de la zona se sustituyen: el resultado no
/// conserva la información de partida. <see cref="Strength"/> es el tamaño de bloque del pixelado
/// o el radio del desenfoque, en píxeles de la imagen.
/// </summary>
public sealed record RedactionObject(int Id, RectF Rect, RedactionKind Kind, float Strength, ArgbColor Color) : Annotation(Id)
{
    public const float MinStrength = 2, MaxStrength = 100;

    [JsonIgnore]
    public override RectF Frame => Rect;

    protected override float Padding => 0;

    /// <summary>Zona afectada en píxeles enteros (se redondea hacia fuera para no dejar bordes sin censurar).</summary>
    [JsonIgnore]
    public Geometry.PixelRect PixelArea
    {
        get
        {
            int l = (int)MathF.Floor(Rect.Left), t = (int)MathF.Floor(Rect.Top);
            int r = (int)MathF.Ceiling(Rect.Right), b = (int)MathF.Ceiling(Rect.Bottom);
            return Geometry.PixelRect.FromEdges(l, t, r, b);
        }
    }

    public override bool HitTest(Vector2 p, float tolerance) => Rect.Inflate(tolerance).Contains(p);

    public override Annotation Offset(Vector2 delta) => this with { Rect = Rect.Offset(delta) };

    public override Annotation Transform(RectF from, RectF to) =>
        this with { Rect = RectF.FromPoints(from.MapTo(Rect.TopLeft, to), from.MapTo(Rect.BottomRight, to)) };

    public override Annotation Remap(Func<Vector2, Vector2> map, float scale) =>
        this with { Rect = MapRect(Rect, map), Strength = Math.Clamp(Strength * scale, MinStrength, MaxStrength) };
}

/// <summary>
/// Contador numerado (DRW-07): círculo con un número, para tutoriales paso a paso. El número lo
/// asigna la herramienta (siguiente libre) y se puede cambiar.
/// </summary>
public sealed record CounterObject(int Id, Vector2 Center, int Number, float Radius, ArgbColor Fill, ArgbColor TextColor) : Annotation(Id)
{
    public const float MinRadius = 6, MaxRadius = 200;

    [JsonIgnore]
    public override RectF Frame => new(Center.X - Radius, Center.Y - Radius, 2 * Radius, 2 * Radius);

    protected override float Padding => 2;

    public override bool HitTest(Vector2 p, float tolerance) => Vector2.Distance(p, Center) <= Radius + tolerance;

    public override Annotation Offset(Vector2 delta) => this with { Center = Center + delta };

    /// <summary>Redimensionar mantiene el círculo: el radio sigue al lado menor del marco.</summary>
    public override Annotation Transform(RectF from, RectF to)
    {
        float k = from.Width <= 0 || from.Height <= 0 ? 1 : MathF.Min(to.Width / from.Width, to.Height / from.Height);
        return this with { Center = from.MapTo(Center, to), Radius = Math.Clamp(Radius * k, MinRadius, MaxRadius) };
    }

    public override Annotation Remap(Func<Vector2, Vector2> map, float scale) =>
        this with { Center = map(Center), Radius = Math.Clamp(Radius * scale, MinRadius, MaxRadius) };

    /// <summary>Siguiente número libre: uno más que el mayor del documento.</summary>
    public static int NextNumber(IEnumerable<Annotation> objects) =>
        objects.OfType<CounterObject>().Select(c => c.Number).DefaultIfEmpty(0).Max() + 1;
}

/// <summary>
/// Foco (DRW-08): oscurece toda la imagen salvo las zonas de foco. Todos los focos del documento
/// forman una única capa oscura, pintada en la posición del foco más alto en orden Z; lo que se
/// dibuja encima queda iluminado.
/// </summary>
public sealed record SpotlightObject(int Id, RectF Rect, ShapeKind Shape, float Dim) : Annotation(Id)
{
    public const float DefaultDim = 0.6f;

    [JsonIgnore]
    public override RectF Frame => Rect;

    protected override float Padding => 1;

    public override bool HitTest(Vector2 p, float tolerance) =>
        Shape == ShapeKind.Rectangle
            ? Rect.Inflate(tolerance).Contains(p)
            : GeometryMath.InsideEllipse(p, Rect.Inflate(tolerance));

    public override Annotation Offset(Vector2 delta) => this with { Rect = Rect.Offset(delta) };

    public override Annotation Transform(RectF from, RectF to) =>
        this with { Rect = RectF.FromPoints(from.MapTo(Rect.TopLeft, to), from.MapTo(Rect.BottomRight, to)) };

    public override Annotation Remap(Func<Vector2, Vector2> map, float scale) => this with { Rect = MapRect(Rect, map) };
}
