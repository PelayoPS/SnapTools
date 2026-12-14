using System.Globalization;
using System.Text;
using SnapTools.Core.Imaging;

namespace SnapTools.Services.Export;

/// <summary>
/// Nombre de archivo a partir de una plantilla (SAV-05): {fecha}, {hora}, {app}, {titulo_ventana},
/// {ancho}, {alto} y {contador}. Los caracteres no válidos se sustituyen por "_" y las colisiones
/// se resuelven en <see cref="UniquePath"/>: {contador} toma el primer número libre (001, 002…);
/// sin él se añade " (2)", " (3)"…
/// </summary>
public static class FileNamer
{
    public static string Build(string template, CaptureInfo info, int width, int height)
    {
        var name = template
            .Replace("{fecha}", info.Timestamp.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
            .Replace("{hora}", info.Timestamp.ToString("HH-mm-ss", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
            .Replace("{app}", info.AppName ?? "", StringComparison.OrdinalIgnoreCase)
            .Replace("{titulo_ventana}", info.WindowTitle ?? "", StringComparison.OrdinalIgnoreCase)
            .Replace("{ancho}", width.ToString(CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
            .Replace("{alto}", height.ToString(CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);
        name = Sanitize(name);
        return string.IsNullOrWhiteSpace(name.Replace(CounterToken, "", StringComparison.OrdinalIgnoreCase))
            ? $"SnapTools_{info.Timestamp:yyyy-MM-dd_HH-mm-ss}"
            : name;
    }

    public const string CounterToken = "{contador}";

    /// <summary>Ruta libre en la carpeta.</summary>
    public static string UniquePath(string folder, string baseName, string extension)
    {
        if (baseName.Contains(CounterToken, StringComparison.OrdinalIgnoreCase))
        {
            for (int n = 1; ; n++)
            {
                var candidate = Path.Combine(folder, baseName.Replace(CounterToken, n.ToString("000", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase) + extension);
                if (!File.Exists(candidate)) return candidate;
            }
        }
        var path = Path.Combine(folder, baseName + extension);
        for (int i = 2; File.Exists(path); i++) path = Path.Combine(folder, $"{baseName} ({i}){extension}");
        return path;
    }

    private static string Sanitize(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(name.Length);
        foreach (var c in name) sb.Append(Array.IndexOf(invalid, c) >= 0 ? '_' : c);
        var result = sb.ToString().Trim().TrimEnd('.');
        return result.Length > 150 ? result[..150] : result;
    }
}
