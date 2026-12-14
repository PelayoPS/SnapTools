using System.Text.Json.Serialization;

namespace SnapTools.Core.Imaging;

public enum CaptureKind { Region, Window, Screen, AllScreens, File, Clipboard }

/// <summary>
/// Metadatos de una captura. Se usan para las plantillas de nombre ({app}, {titulo_ventana})
/// y el historial; nunca se escriben en el archivo exportado (SAV-10) ni en los logs.
/// </summary>
public sealed record CaptureInfo(
    DateTime Timestamp,
    CaptureKind Kind,
    string? AppName = null,
    string? WindowTitle = null,
    double SourceDpi = 96);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true)]
[JsonSerializable(typeof(CaptureInfo))]
public sealed partial class CaptureInfoJsonContext : JsonSerializerContext;
