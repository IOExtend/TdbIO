using System.Text;
using System.Text.Json;

namespace TdbIO.Internal;

internal static class ShapeJsonWriter
{
    internal static string ToJson(Action<Stream, bool> write, bool indented)
    {
        using var stream = new MemoryStream();
        write(stream, indented);
        return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
    }

    internal static void Write(ShapeDefinitionDocument shape, Stream stream, bool indented)
    {
        using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = indented });
        writer.WriteStartObject();
        writer.WriteString("kind", nameof(TdbFileKind.ShapeDefinition));
        if (shape.Version.Length > 0) writer.WriteString("version", shape.Version);
        writer.WriteString("name", shape.Name);
        writer.WriteString("shapeId", shape.ShapeId);
        writer.WriteString("geometryId", shape.GeometryId);
        writer.WritePropertyName("minimum");
        Point(writer, shape.Minimum);
        writer.WritePropertyName("maximum");
        Point(writer, shape.Maximum);
        if (shape.Version.Length > 0) writer.WriteNumber("geometryTypeCode", shape.GeometryTypeCode);
        if (shape.BrepType is { } type) writer.WriteString("brepType", type);
        if (shape.Version.Length > 0) writer.WriteString("fingerprint", shape.Fingerprint);
        if (shape.IsSolid is bool solid) writer.WriteBoolean("isSolid", solid);
        if (shape.CoordinateSystem is { } axes)
        {
            writer.WriteStartObject("coordinateSystem");
            writer.WritePropertyName("origin");
            Point(writer, axes.Origin);
            writer.WritePropertyName("axisX");
            Point(writer, axes.AxisX);
            writer.WritePropertyName("axisY");
            Point(writer, axes.AxisY);
            writer.WriteEndObject();
        }
        writer.WriteEndObject();
    }

    internal static void Write(ShapeGeometryDocument mesh, Stream stream, bool indented)
    {
        using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = indented });
        writer.WriteStartObject();
        writer.WriteString("kind", nameof(TdbFileKind.ShapeGeometry));
        if (mesh.GeometryId is { } id) writer.WriteString("geometryId", id);
        writer.WriteStartArray("points");
        foreach (var point in mesh.Points)
            Point(writer, point);
        writer.WriteEndArray();
        writer.WriteStartArray("faces");
        foreach (var face in mesh.Faces)
        {
            writer.WriteStartObject();
            writer.WritePropertyName("outerLoop");
            Loop(writer, face.OuterLoop);
            writer.WriteStartArray("innerLoops");
            foreach (var hole in face.InnerLoops)
                Loop(writer, hole);
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteStartArray("edges");
        foreach (var edge in mesh.Edges)
        {
            writer.WriteStartObject();
            writer.WriteNumber("firstVertexIndex", edge.FirstVertexIndex);
            writer.WriteNumber("secondVertexIndex", edge.SecondVertexIndex);
            writer.WriteString("edgeType", edge.EdgeType);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void Loop(Utf8JsonWriter writer, IReadOnlyList<int> indices)
    {
        writer.WriteStartArray();
        foreach (int i in indices)
            writer.WriteNumberValue(i);
        writer.WriteEndArray();
    }

    private static void Point(Utf8JsonWriter writer, ModelVector3D point)
    {
        writer.WriteStartObject();
        writer.WriteNumber("x", point.X);
        writer.WriteNumber("y", point.Y);
        writer.WriteNumber("z", point.Z);
        writer.WriteEndObject();
    }
}
