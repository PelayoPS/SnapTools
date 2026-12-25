using System.Collections.Immutable;
using System.Numerics;

namespace SnapTools.Core.Document;

/// <summary>
/// Comprueba los objetos de un proyecto <c>.snapt</c>. El JSON puede ser correcto y aun así traer algo que
/// el editor nunca crea (un trazo sin puntos, un estilo que falta, un tamaño infinito): dibujarlo lo cerraría.
/// </summary>
internal static class ProjectValidation
{
    /// <summary>Muy por encima de cualquier imagen que se pueda abrir; más allá los cálculos en píxeles se desbordan.</summary>
    private const float MaxCoordinate = 10_000_000;
    private const float MaxSize = 100_000;

    public static bool AreValid(ImmutableList<Annotation> objects)
    {
        var ids = new HashSet<int>();
        return objects.All(o => o is { Id: >= 0 and < int.MaxValue } && ids.Add(o.Id) && IsValid(o));
    }

    private static bool IsValid(Annotation o) => o switch
    {
        StrokeObject s => !s.Points.IsDefaultOrEmpty && s.Points.All(IsValid) && IsValid(s.Style),
        LineObject l => IsValid(l.Start) && IsValid(l.End) && IsValid(l.Style) && Enum.IsDefined(l.StartHead) && Enum.IsDefined(l.EndHead),
        ShapeObject s => IsValid(s.Rect) && IsValid(s.Style) && Enum.IsDefined(s.Kind) && Enum.IsDefined(s.Fill),
        TextObject t => t.Text is not null && IsValid(t.Position) && IsValid(new RectF(0, 0, t.Size.X, t.Size.Y)) && IsValid(t.Style),
        RedactionObject r => IsValid(r.Rect) && IsSize(r.Strength) && Enum.IsDefined(r.Kind),
        CounterObject c => IsValid(c.Center) && IsSize(c.Radius),
        SpotlightObject s => IsValid(s.Rect) && s.Dim is >= 0 and <= 1 && Enum.IsDefined(s.Shape),
        _ => false,
    };

    private static bool IsValid(StrokeStyle? s) => s is not null && IsSize(s.Width) && s.Opacity is >= 0 and <= 1 && Enum.IsDefined(s.Dash);

    private static bool IsValid(TextStyle? s) => s is not null && !string.IsNullOrWhiteSpace(s.FontFamily) && IsSize(s.FontSize);

    private static bool IsValid(Vector2 p) => IsCoordinate(p.X) && IsCoordinate(p.Y);

    /// <summary>Un lado puede medir 0 (una elipse dibujada en horizontal), pero no ser negativo.</summary>
    private static bool IsValid(RectF r) => IsValid(r.TopLeft) && r.Width >= 0 && r.Height >= 0 && IsCoordinate(r.Width) && IsCoordinate(r.Height);

    private static bool IsCoordinate(float v) => MathF.Abs(v) <= MaxCoordinate; // falso también con NaN

    private static bool IsSize(float v) => v is > 0 and <= MaxSize;
}
