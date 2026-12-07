using System.Text.Json;

namespace TdbIO.Internal;

internal static class MaterialCatalogJsonWriter
{
    internal static void Write(MaterialCatalogDocument catalog, Stream stream, bool indented)
    {
        using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = indented });
        writer.WriteStartObject();
        writer.WriteString("kind", catalog.Kind.ToString());
        writer.WriteNumber("version", catalog.Version);
        writer.WriteStartArray("sections");
        foreach (var section in catalog.Sections)
        {
            writer.WriteStartObject();
            writer.WriteNumber("offset", section.Offset);
            writer.WriteNumber("rowCount", section.RowCount);
            writer.WriteNumber("rowSize", section.RowSize);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteStartArray("grades");
        foreach (var grade in catalog.Grades)
        {
            writer.WriteStartObject();
            writer.WriteNumber("offset", grade.Offset);
            writer.WriteString("name", grade.Name);
            writer.WriteString("materialType", grade.MaterialType.ToString());
            writer.WriteNumber("typeCode", grade.TypeCode);
            writer.WriteStartArray("aliases");
            writer.WriteStringValue(grade.Alias1);
            writer.WriteStringValue(grade.Alias2);
            writer.WriteStringValue(grade.Alias3);
            writer.WriteEndArray();
            writer.WriteNumber("profileDensity", grade.ProfileDensity);
            writer.WriteNumber("plateDensity", grade.PlateDensity);
            writer.WriteNumber("elasticModulus", grade.ElasticModulus);
            writer.WriteNumber("poissonRatio", grade.PoissonRatio);
            writer.WriteNumber("thermalExpansion", grade.ThermalExpansion);
            writer.WriteNumber("activeDesignCode", grade.ActiveDesignCode);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteStartArray("properties");
        foreach (var property in catalog.Properties)
        {
            writer.WriteStartObject();
            writer.WriteNumber("offset", property.Offset);
            writer.WriteString("gradeName", property.GradeName);
            writer.WriteString("name", property.Name);
            writer.WriteBoolean("isInteger", property.IsInteger);
            if (property.IsInteger)
                writer.WriteNumber("value", (int)property.Value);
            else
                writer.WriteNumber("value", property.Value);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteStartArray("propertyDefinitions");
        foreach (var definition in catalog.PropertyDefinitions)
        {
            writer.WriteStartObject();
            writer.WriteNumber("offset", definition.Offset);
            writer.WriteNumber("id", definition.Id);
            writer.WriteString("name", definition.Name);
            writer.WriteString("label", definition.Label);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteStartArray("labels");
        foreach (var label in catalog.Labels)
        {
            writer.WriteStartObject();
            writer.WriteNumber("offset", label.Offset);
            writer.WriteNumber("id", label.Id);
            writer.WriteString("key", label.Key);
            writer.WriteString("text", label.Text);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteEndObject();
    }
}
