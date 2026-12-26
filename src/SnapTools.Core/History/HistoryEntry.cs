using System.Globalization;
using System.Text.Json.Serialization;
using SnapTools.Core.Imaging;
using SnapTools.Core.Localization;

namespace SnapTools.Core.History;

/// <summary>Una captura del historial: metadatos del JSON que acompaña al PNG.</summary>
public sealed record HistoryEntry(
    string Id,
    DateTime Timestamp,
    CaptureKind Kind,
    string? AppName,
    string? WindowTitle,
    int Width,
    int Height,
    long Bytes)
{
    /// <summary>Busca en app, título (también el de reserva que se ve en la tarjeta), fecha y tamaño (varias palabras: todas deben aparecer).</summary>
    public bool Matches(string? query)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;
        var haystack = string.Join(' ',
            AppName ?? "", WindowTitle ?? "", Caption,
            Timestamp.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            Timestamp.ToString("d", CultureInfo.CurrentCulture),
            $"{Width}x{Height}", $"{Width}×{Height}");
        return query.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .All(word => haystack.Contains(word, StringComparison.CurrentCultureIgnoreCase));
    }

    /// <summary>Texto corto para la tarjeta: app o título, o el tipo de captura.</summary>
    [JsonIgnore]
    public string Caption => !string.IsNullOrWhiteSpace(WindowTitle) ? WindowTitle! : AppName ?? Strings.CaptureKindName(Kind);

    public CaptureInfo ToCaptureInfo() => new(Timestamp, Kind, AppName, WindowTitle);

    /// <summary>Identificador ordenable por fecha y único: yyyyMMdd-HHmmss-fff-xxxx.</summary>
    public static string NewId(DateTime timestamp) =>
        $"{timestamp:yyyyMMdd-HHmmss-fff}-{Random.Shared.Next(0x10000):x4}";

    /// <summary>
    /// Qué entradas borrar para respetar los límites: se conservan las más recientes mientras
    /// quepan en número y en tamaño.
    /// </summary>
    public static List<HistoryEntry> SelectForRemoval(IEnumerable<HistoryEntry> entries, int maxItems, long maxBytes)
    {
        var remove = new List<HistoryEntry>();
        int count = 0;
        long bytes = 0;
        foreach (var e in entries.OrderByDescending(e => e.Timestamp).ThenByDescending(e => e.Id, StringComparer.Ordinal))
        {
            if (count + 1 > maxItems || (count > 0 && bytes + e.Bytes > maxBytes))
            {
                remove.Add(e);
                continue;
            }
            count++;
            bytes += e.Bytes;
        }
        return remove;
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true)]
[JsonSerializable(typeof(HistoryEntry))]
public sealed partial class HistoryJsonContext : JsonSerializerContext;
