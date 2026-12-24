using System.Text.Json;
using System.Text.Json.Serialization;

namespace SnapTools.Core.Updates;

/// <summary>Lista de versiones de GitHub (<c>/repos/…/releases</c>). Su "latest" no sirve: se salta las preliminares.</summary>
public static class ReleaseFeed
{
    /// <summary>La versión más nueva que la actual, o null. Las preliminares solo se ofrecen a quien ya usa una.</summary>
    /// <exception cref="JsonException">La respuesta no es una lista de versiones.</exception>
    public static ReleaseVersion? FindNewer(string json, ReleaseVersion current) =>
        (JsonSerializer.Deserialize(json, ReleaseJsonContext.Default.ListRelease) ?? [])
            .Where(r => !r.Draft)
            .Select(r => ReleaseVersion.Parse(r.TagName))
            .OfType<ReleaseVersion>()
            .Where(v => v.CompareTo(current) > 0 && (current.IsPrerelease || !v.IsPrerelease))
            .Max();

    internal sealed record Release(string? TagName, bool Draft);
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower)]
[JsonSerializable(typeof(List<ReleaseFeed.Release>))]
internal sealed partial class ReleaseJsonContext : JsonSerializerContext;
