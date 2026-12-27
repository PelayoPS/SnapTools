using System.Globalization;
using System.Text.Json.Serialization;

namespace SnapTools.Core.Document;

/// <summary>Color ARGB de 8 bits por canal (sin premultiplicar).</summary>
public readonly record struct ArgbColor(byte A, byte R, byte G, byte B)
{
    public static readonly ArgbColor White = new(255, 255, 255, 255);
    public static readonly ArgbColor Black = new(255, 0, 0, 0);
    public static readonly ArgbColor Red = new(255, 0xE8, 0x11, 0x23);
    public static readonly ArgbColor Yellow = new(255, 0xFF, 0xE6, 0x00);

    public static ArgbColor FromRgb(byte r, byte g, byte b) => new(255, r, g, b);

    /// <summary>Desde BGRA empaquetado en un uint (formato de <c>PixelBuffer</c>).</summary>
    public static ArgbColor FromBgra(uint bgra) =>
        new((byte)(bgra >> 24), (byte)(bgra >> 16), (byte)(bgra >> 8), (byte)bgra);

    /// <summary>Inverso de <see cref="FromBgra"/>. No premultiplica.</summary>
    public uint ToBgra() => (uint)A << 24 | (uint)R << 16 | (uint)G << 8 | B;

    public ArgbColor WithAlpha(byte a) => this with { A = a };

    /// <summary>"#RRGGBB" si es opaco, "#AARRGGBB" si no.</summary>
    public override string ToString() =>
        A == 255 ? $"#{R:X2}{G:X2}{B:X2}" : $"#{A:X2}{R:X2}{G:X2}{B:X2}";

    public static bool TryParse(string? text, out ArgbColor color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var s = text.Trim().TrimStart('#');
        if (!uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v)) return false;
        switch (s.Length)
        {
            case 6:
                color = new ArgbColor(255, (byte)(v >> 16), (byte)(v >> 8), (byte)v);
                return true;
            case 8:
                color = new ArgbColor((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);
                return true;
            case 3:
                byte r = (byte)((v >> 8 & 0xF) * 17), g = (byte)((v >> 4 & 0xF) * 17), b = (byte)((v & 0xF) * 17);
                color = new ArgbColor(255, r, g, b);
                return true;
            default:
                return false;
        }
    }

    public static ArgbColor Parse(string text, ArgbColor fallback) => TryParse(text, out var c) ? c : fallback;
}

public enum DashStyle { Solid, Dash, Dot }

/// <summary>Estilo de flecha que ofrece la herramienta.</summary>
public enum ArrowStyle { Filled, Open, Double }

public enum ArrowHead { None, Filled, Open }

public enum ShapeKind { Rectangle, Ellipse }

/// <summary>Contorno, relleno o ambos.</summary>
public enum FillMode { Outline, Fill, Both }

/// <summary>Trazo de líneas, flechas, formas y lápiz.</summary>
public sealed record StrokeStyle(ArgbColor Color, float Width, float Opacity = 1f, DashStyle Dash = DashStyle.Solid)
{
    /// <summary>Mismo estilo con el grosor multiplicado (redimensionar la imagen).</summary>
    public StrokeStyle Scaled(float scale) => scale == 1 ? this : this with { Width = Math.Clamp(Width * scale, 0.5f, 500) };
}

/// <summary>Estilo de un texto: fuente, tamaño, color, fondo y contorno.</summary>
public sealed record TextStyle(
    string FontFamily,
    float FontSize,
    ArgbColor Color,
    bool Bold = false,
    bool Italic = false,
    ArgbColor? Background = null,
    ArgbColor? Outline = null)
{
    public const string DefaultFontFamily = "Segoe UI";

    /// <summary>Siempre el nombre de una fuente, nunca una ruta: ver <see cref="SafeFontFamily"/>.</summary>
    public string FontFamily { get; init => field = SafeFontFamily(value); } = SafeFontFamily(FontFamily);

    /// <summary>
    /// Win2D y XAML también admiten rutas y direcciones como fuente ("\\equipo\carpeta\a.ttf#Nombre"): con una de red,
    /// abrir un proyecto ajeno conectaría con otro equipo. Lo que no sea un simple nombre se cambia por la fuente normal.
    /// </summary>
    public static string SafeFontFamily(string? name) =>
        string.IsNullOrWhiteSpace(name) || name.Length > 100 || name.IndexOfAny(['\\', '/', ':', '#']) >= 0 ? DefaultFontFamily : name;

    /// <summary>Margen interior del fondo alrededor del texto.</summary>
    [JsonIgnore]
    public float BackgroundPadding => Background is null ? 0 : MathF.Round(FontSize * 0.25f);

    /// <summary>Mismo estilo con la letra multiplicada.</summary>
    public TextStyle Scaled(float scale) => this with { FontSize = Math.Clamp(FontSize * scale, 4, 1000) };
}
