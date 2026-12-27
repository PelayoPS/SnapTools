using System.Globalization;
using System.Text;
using SnapTools.Core.Imaging;

namespace SnapTools.Services.Export;

/// <summary>
/// Nombre de archivo a partir de una plantilla: {fecha}, {hora}, {app}, {titulo_ventana},
/// {ancho}, {alto} y {contador}, o sus nombres en inglés ({date}, {time}, {app}, {window_title},
/// {width}, {height}, {counter}). Los caracteres no válidos se sustituyen por "_" y las colisiones
/// se resuelven en <see cref="UniquePath"/>: {contador} toma el primer número libre (001, 002…);
/// sin él se añade " (2)", " (3)"…
/// </summary>
public static class FileNamer
{
    private const int MaxLength = 150;

    public const string CounterToken = "{contador}";

    public static string Build(string template, CaptureInfo info, int width, int height)
    {
        // El contador se numera al buscar un nombre libre (UniquePath); aquí solo se unifica.
        var name = Fill(template, "{counter}", CounterToken, CounterToken);
        name = Fill(name, "{fecha}", "{date}", info.Timestamp.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        name = Fill(name, "{hora}", "{time}", info.Timestamp.ToString("HH-mm-ss", CultureInfo.InvariantCulture));
        name = Fill(name, "{ancho}", "{width}", width.ToString(CultureInfo.InvariantCulture));
        name = Fill(name, "{alto}", "{height}", height.ToString(CultureInfo.InvariantCulture));
        name = Fill(name, "{app}", "{app}", info.AppName ?? "");
        // El título es lo único que puede ser largo (navegadores): se acorta él, no el resto del nombre.
        int others = Fill(name, "{titulo_ventana}", "{window_title}", "").Length;
        name = Fill(name, "{titulo_ventana}", "{window_title}", Truncate(info.WindowTitle ?? "", Math.Max(20, MaxLength - others)));
        name = Sanitize(name);
        return string.IsNullOrWhiteSpace(name.Replace(CounterToken, "", StringComparison.Ordinal))
            ? $"SnapTools_{info.Timestamp:yyyy-MM-dd_HH-mm-ss}"
            : name;
    }

    private static string Fill(string text, string token, string alias, string value) => text
        .Replace(token, value, StringComparison.OrdinalIgnoreCase)
        .Replace(alias, value, StringComparison.OrdinalIgnoreCase);

    /// <summary>Corta sin partir un par sustituto (emojis en los títulos).</summary>
    private static string Truncate(string text, int length)
    {
        if (text.Length <= length) return text;
        return text[..(char.IsHighSurrogate(text[length - 1]) ? length - 1 : length)];
    }

    /// <summary>Ruta libre en la carpeta.</summary>
    public static string UniquePath(string folder, string baseName, string extension)
    {
        if (baseName.Contains(CounterToken, StringComparison.Ordinal))
        {
            for (int n = 1; ; n++)
            {
                var candidate = Path.Combine(folder, baseName.Replace(CounterToken, n.ToString("000", CultureInfo.InvariantCulture), StringComparison.Ordinal) + extension);
                if (!File.Exists(candidate)) return candidate;
            }
        }
        var path = Path.Combine(folder, baseName + extension);
        for (int i = 2; File.Exists(path); i++) path = Path.Combine(folder, $"{baseName} ({i}){extension}");
        return path;
    }

    /// <summary>
    /// Da al archivo el primer nombre libre de la carpeta y devuelve su ruta. Nunca sustituye a otro: así dos guardados
    /// a la vez no se pisan, y da igual que alguien (un antivirus) tenga abierto el que ya estaba.
    /// </summary>
    public static string MoveToFree(string file, string folder, string baseName, string extension)
    {
        while (true)
        {
            var path = UniquePath(folder, baseName, extension);
            try
            {
                File.Move(file, path);
                return path;
            }
            catch (IOException) when (File.Exists(path))
            {
                // Otro lo ha ocupado entre medias: se busca el siguiente.
            }
        }
    }

    private static string Sanitize(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(name.Length);
        foreach (var c in name) sb.Append(Array.IndexOf(invalid, c) >= 0 ? '_' : c);
        var result = Truncate(sb.ToString().Trim().TrimEnd('.'), MaxLength).TrimEnd(' ', '.');
        return IsDevice(result.Split('.')[0].TrimEnd()) ? "_" + result : result;
    }

    /// <summary>Nombres que Windows reserva, también con extensión: lo guardado en "NUL.png" se perdería.</summary>
    private static bool IsDevice(string name) =>
        name.ToUpperInvariant() is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$"
            or ['C', 'O', 'M', (>= '0' and <= '9') or '¹' or '²' or '³']
            or ['L', 'P', 'T', (>= '0' and <= '9') or '¹' or '²' or '³'];
}
