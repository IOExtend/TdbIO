using System.Text.Json;

namespace TdbIO.Internal;

internal static class BoltCatalogJsonWriter
{
    internal static void Write(BoltCatalogDocument catalog, Stream stream, bool indented)
    {
        using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = indented });
        writer.WriteStartObject();
        writer.WriteString("kind", catalog.Kind.ToString());
        writer.WriteNumber("version", catalog.Version);
        writer.WriteStartArray("elements");
        foreach (var element in catalog.Elements)
        {
            writer.WriteStartObject();
            writer.WriteString("name", element.Name);
            writer.WriteString("standard", element.Standard);
            writer.WriteNumber("diameter", element.Diameter);
            writer.WriteNumber("length", element.Length);
            writer.WriteNumber("typeCode", element.TypeCode);
            writer.WriteNumber("weight", element.Weight);
            writer.WriteStartObject("parameters");
            writer.WriteNumber("p1", element.Parameters.P1);
            writer.WriteNumber("p2", element.Parameters.P2);
            writer.WriteNumber("p3", element.Parameters.P3);
            writer.WriteNumber("p4", element.Parameters.P4);
            writer.WriteNumber("p5", element.Parameters.P5);
            writer.WriteNumber("p6", element.Parameters.P6);
            writer.WriteEndObject();
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    internal static void Write(BoltAssemblyCatalogDocument catalog, Stream stream, bool indented)
    {
        using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = indented });
        writer.WriteStartObject();
        writer.WriteString("kind", catalog.Kind.ToString());
        writer.WriteNumber("version", catalog.Version);
        writer.WriteStartArray("assemblies");
        foreach (var assembly in catalog.Assemblies)
        {
            writer.WriteStartObject();
            writer.WriteNumber("offset", assembly.Offset);
            writer.WriteString("standard", assembly.Standard);
            writer.WriteString("grade", assembly.Grade);
            writer.WriteString("screwStandard", assembly.ScrewStandard);
            writer.WriteString("nut1Standard", assembly.Nut1Standard);
            writer.WriteString("nut2Standard", assembly.Nut2Standard);
            writer.WriteString("washer1Standard", assembly.Washer1Standard);
            writer.WriteString("washer2Standard", assembly.Washer2Standard);
            writer.WriteString("washer3Standard", assembly.Washer3Standard);
            writer.WriteString("shortName", assembly.ShortName);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteEndObject();
    }
}
