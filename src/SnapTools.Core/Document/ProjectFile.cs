using System.Collections.Immutable;
using System.IO.Compression;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using SnapTools.Core.Geometry;
using SnapTools.Core.Imaging;
using SnapTools.Core.Localization;

namespace SnapTools.Core.Document;

/// <summary>Contenido de <c>document.json</c> dentro de un proyecto <c>.snapt</c>.</summary>
public sealed record ProjectData(
    int Version,
    int Width,
    int Height,
    double SourceDpi,
    CaptureInfo Info,
    PixelRect? Crop,
    Presentation Presentation,
    ImmutableList<Annotation> Objects);

/// <summary>
/// Proyecto editable <c>.snapt</c>: un zip con <c>document.json</c> (anotaciones, recorte,
/// presentación y metadatos) e <c>image.bgra</c> (la imagen actual, BGRA premultiplicado sin pérdida).
/// Al reabrirlo todas las anotaciones siguen siendo editables. No incluye el historial de deshacer.
/// </summary>
public static class ProjectFile
{
    public const string Extension = ".snapt";
    public const int CurrentVersion = 1;
    private const string DocumentEntry = "document.json";
    private const string ImageEntry = "image.bgra";

    /// <summary>Muy por encima de cualquier proyecto real: sin tope, un archivo pequeño podría ocupar toda la memoria al descomprimirse.</summary>
    internal const int MaxDocumentBytes = 64 << 20;

    public static void Save(Stream stream, EditorDocument document, CompressionLevel level = CompressionLevel.Optimal) =>
        Save(stream, document.BaseImage, document.Info, document.State, level);

    /// <summary>
    /// Guarda una instantánea. Imagen y estado son inmutables, así que se puede llamar desde otro
    /// hilo con lo que se tomó en el hilo de la UI (la copia de recuperación lo hace así).
    /// </summary>
    public static void Save(Stream stream, PixelBuffer image, CaptureInfo info, DocumentState state, CompressionLevel level = CompressionLevel.Optimal)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
        using (var entry = zip.CreateEntry(ImageEntry, level).Open())
        {
            entry.Write(image.Data);
        }
        WriteDocument(zip, image, info, state); // al final: UpdateDocument lo cambia sin mover la imagen
    }

    private static void WriteDocument(ZipArchive zip, PixelBuffer image, CaptureInfo info, DocumentState state)
    {
        var data = new ProjectData(CurrentVersion, image.Width, image.Height, image.SourceDpi, info,
            state.Crop, state.Presentation, state.Objects);
        using var entry = zip.CreateEntry(DocumentEntry, CompressionLevel.Optimal).Open();
        JsonSerializer.Serialize(entry, data, ProjectJsonContext.Default.ProjectData);
    }

    public static void Save(string path, EditorDocument document) => Save(path, document.BaseImage, document.Info, document.State);

    public static void Save(string path, PixelBuffer image, CaptureInfo info, DocumentState state, CompressionLevel level = CompressionLevel.Optimal) =>
        Replace(path, temp =>
        {
            using var file = File.Create(temp);
            Save(file, image, info, state, level);
        });

    /// <summary>
    /// Guarda otro estado en un proyecto que ya tiene esa misma imagen, sin volver a comprimirla: es lo que
    /// más tarda.
    /// </summary>
    public static void UpdateDocument(string path, PixelBuffer image, CaptureInfo info, DocumentState state) => Replace(path, temp =>
    {
        File.Copy(path, temp, overwrite: true);
        using var zip = ZipFile.Open(temp, ZipArchiveMode.Update);
        (zip.GetEntry(DocumentEntry) ?? throw new InvalidDataException(Strings.ProjectNoDocument)).Delete();
        WriteDocument(zip, image, info, state);
    });

    /// <summary>Escribe aparte y sustituye el archivo al final: nunca queda uno a medias.</summary>
    private static void Replace(string path, Action<string> write)
    {
        var temp = path + ".tmp";
        try
        {
            write(temp);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    public static EditorDocument Load(Stream stream)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        var docEntry = zip.GetEntry(DocumentEntry) ?? throw new InvalidDataException(Strings.ProjectNoDocument);
        var imgEntry = zip.GetEntry(ImageEntry) ?? throw new InvalidDataException(Strings.ProjectNoImage);

        ProjectData data;
        try
        {
            data = JsonSerializer.Deserialize(ReadDocument(docEntry), ProjectJsonContext.Default.ProjectData)
                ?? throw new InvalidDataException(Strings.ProjectDamaged);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException) // sin "type" no se sabe qué objeto es
        {
            throw new InvalidDataException(Strings.ProjectDamaged, ex);
        }
        if (data.Version > CurrentVersion) throw new InvalidDataException(Strings.ProjectTooNew(data.Version));
        long bytes = (long)data.Width * data.Height * PixelBuffer.BytesPerPixel;
        if (data.Width <= 0 || data.Height <= 0 || bytes > PixelBuffer.MaxBytes || imgEntry.Length != bytes)
        {
            throw new InvalidDataException(Strings.ProjectBadSize);
        }

        var pixels = new byte[bytes];
        using (var s = imgEntry.Open()) s.ReadExactly(pixels);
        var image = new PixelBuffer(data.Width, data.Height, pixels) { SourceDpi = data.SourceDpi };

        var objects = data.Objects ?? ImmutableList<Annotation>.Empty;
        if (!ProjectValidation.AreValid(objects)) throw new InvalidDataException(Strings.ProjectDamaged);
        var crop = data.Crop is { } c && !c.Intersect(image.Bounds).IsEmpty ? c.Intersect(image.Bounds) : (PixelRect?)null;
        var state = DocumentState.Empty with { Objects = objects, Crop = crop, Presentation = (data.Presentation ?? Presentation.None).Normalize() };
        return new EditorDocument(image, data.Info ?? new CaptureInfo(DateTime.Now, CaptureKind.File), state);
    }

    private static MemoryStream ReadDocument(ZipArchiveEntry entry)
    {
        // Se cuenta lo que sale de verdad: el tamaño que declara el zip lo escribe quien lo crea.
        var json = new MemoryStream();
        using var source = entry.Open();
        var buffer = new byte[81920];
        while (source.Read(buffer) is > 0 and var read)
        {
            if (json.Length + read > MaxDocumentBytes) throw new InvalidDataException(Strings.ProjectDamaged);
            json.Write(buffer, 0, read);
        }
        json.Position = 0;
        return json;
    }

    public static EditorDocument Load(string path)
    {
        using var file = File.OpenRead(path);
        return Load(file);
    }

    public static bool IsProject(string path) => path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    Converters = [typeof(Vector2JsonConverter), typeof(RectFJsonConverter), typeof(PixelRectJsonConverter), typeof(ArgbColorJsonConverter)])]
[JsonSerializable(typeof(ProjectData))]
internal sealed partial class ProjectJsonContext : JsonSerializerContext;

/// <summary>Vector2 como [x, y].</summary>
internal sealed class Vector2JsonConverter : JsonConverter<Vector2>
{
    public override Vector2 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var v = JsonNumbers.ReadArray(ref reader, 2);
        return new Vector2(v[0], v[1]);
    }

    public override void Write(Utf8JsonWriter writer, Vector2 value, JsonSerializerOptions options) =>
        JsonNumbers.WriteArray(writer, value.X, value.Y);
}

/// <summary>RectF como [x, y, ancho, alto].</summary>
internal sealed class RectFJsonConverter : JsonConverter<RectF>
{
    public override RectF Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var v = JsonNumbers.ReadArray(ref reader, 4);
        return new RectF(v[0], v[1], v[2], v[3]);
    }

    public override void Write(Utf8JsonWriter writer, RectF value, JsonSerializerOptions options) =>
        JsonNumbers.WriteArray(writer, value.X, value.Y, value.Width, value.Height);
}

/// <summary>PixelRect como [x, y, ancho, alto].</summary>
internal sealed class PixelRectJsonConverter : JsonConverter<PixelRect>
{
    public override PixelRect Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var v = JsonNumbers.ReadArray(ref reader, 4);
        return new PixelRect((int)v[0], (int)v[1], (int)v[2], (int)v[3]);
    }

    public override void Write(Utf8JsonWriter writer, PixelRect value, JsonSerializerOptions options) =>
        JsonNumbers.WriteArray(writer, value.X, value.Y, value.Width, value.Height);
}

/// <summary>Color como "#RRGGBB" o "#AARRGGBB".</summary>
internal sealed class ArgbColorJsonConverter : JsonConverter<ArgbColor>
{
    public override ArgbColor Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        ArgbColor.TryParse(reader.GetString(), out var c) ? c : throw new JsonException("Color no válido.");

    public override void Write(Utf8JsonWriter writer, ArgbColor value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}

internal static class JsonNumbers
{
    public static float[] ReadArray(ref Utf8JsonReader reader, int count)
    {
        if (reader.TokenType != JsonTokenType.StartArray) throw new JsonException("Se esperaba un array.");
        var values = new float[count];
        for (int i = 0; i < count; i++)
        {
            if (!reader.Read() || reader.TokenType != JsonTokenType.Number) throw new JsonException("Array numérico incompleto.");
            values[i] = reader.GetSingle();
        }
        if (!reader.Read() || reader.TokenType != JsonTokenType.EndArray) throw new JsonException("Array demasiado largo.");
        return values;
    }

    public static void WriteArray(Utf8JsonWriter writer, params ReadOnlySpan<float> values)
    {
        writer.WriteStartArray();
        foreach (var v in values) writer.WriteNumberValue(v);
        writer.WriteEndArray();
    }
}
