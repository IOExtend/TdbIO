using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TdbIO.Internal;

internal static class DrawingSnapshotJsonWriter
{
    public static string ToJson(DrawingSnapshotDocument snapshot, bool indented)
    {
        using var stream = new MemoryStream();
        Write(snapshot, stream, indented);
        return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
    }

    public static void Write(DrawingSnapshotDocument snapshot, Stream stream, bool indented)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = indented });
        WriteCore(snapshot, writer, flushViews: true);
    }

    public static void Write(DrawingSnapshotDocument snapshot, Utf8JsonWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        WriteCore(snapshot, writer, flushViews: false);
    }

    private static void WriteCore(DrawingSnapshotDocument snapshot, Utf8JsonWriter writer, bool flushViews)
    {
        writer.WriteStartObject();
        writer.WriteString("kind", nameof(TdbFileKind.DrawingSnapshot));
        writer.WriteNumber("layout", snapshot.Payload.Span[4]);
        writer.WriteNumber("field3", snapshot.Field3);
        writer.WriteString("title", snapshot.Title);
        writer.WriteNumber("firstViewId", snapshot.FirstViewId);
        writer.WriteNumber("contentOffset", snapshot.ContentOffset);
        writer.WriteStartObject("size");
        writer.WriteNumber("width", snapshot.Size.Width);
        writer.WriteNumber("height", snapshot.Size.Height);
        writer.WriteEndObject();

        writer.WriteStartArray("views");
        foreach (DrawingSnapshotGraphicView view in snapshot.ReadGraphicViews())
        {
            ValidatePlacement(view);
            JsonSerializer.Serialize(writer, view, DrawingSnapshotJsonContext.Default.DrawingSnapshotGraphicView);
            if (flushViews) writer.Flush();
        }
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void ValidatePlacement(DrawingSnapshotGraphicView view)
    {
        foreach (DrawingSnapshotGraphicObject item in view.Objects)
        {
            foreach (DrawingSnapshotContourGroup contour in item.ContourGroups)
            {
                if (contour.Hatch is not { } hatch) continue;
                if (hatch.Placement.UniformScale is double scale && !double.IsFinite(scale) ||
                    hatch.Placement.OriginInView is { } origin && (!double.IsFinite(origin.X) || !double.IsFinite(origin.Y)))
                    throw FormatError.At("drawing snapshot hatch placement exceeds the range of finite numbers", hatch.Offset);
            }
        }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true)]
[JsonSerializable(typeof(DrawingSnapshotGraphicView))]
internal partial class DrawingSnapshotJsonContext : JsonSerializerContext;
