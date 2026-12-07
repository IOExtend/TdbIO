using System.Text.Json;

namespace TdbIO.Internal;

internal static class ProfileCatalogJsonWriter
{
    internal static void Write(ProfileCatalogDocument catalog, Stream stream, bool indented)
    {
        using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = indented });
        writer.WriteStartObject();
        writer.WriteString("kind", catalog.Kind.ToString());
        writer.WriteNumber("version", catalog.Version);
        writer.WriteStartArray("sections");
        foreach (ProfileCatalogSection section in catalog.Sections)
        {
            writer.WriteStartObject();
            writer.WriteNumber("offset", section.Offset);
            writer.WriteNumber("rowCount", section.RowCount);
            writer.WriteNumber("rowSize", section.RowSize);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteStartArray("profiles");
        foreach (ProfileCatalogEntry profile in catalog.Profiles)
        {
            writer.WriteStartObject();
            writer.WriteNumber("offset", profile.Offset);
            writer.WriteNumber("id", profile.Id);
            if (profile.RelatedProfileId is int id)
                writer.WriteNumber("relatedProfileId", id);
            writer.WriteNumber("field8", profile.Field8);
            writer.WriteNumber("field12", profile.Field12);
            writer.WriteString("name", profile.Name);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteStartArray("properties");
        foreach (ProfileCatalogProperty property in catalog.Properties)
        {
            writer.WriteStartObject();
            writer.WriteNumber("offset", property.Offset);
            writer.WriteNumber("profileId", property.ProfileId);
            writer.WriteNumber("field4", property.Field4);
            writer.WriteNumber("code", property.Code);
            writer.WriteNumber("field12", property.Field12);
            writer.WriteNumber("value", property.Value);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteStartArray("definitions");
        foreach (ProfileCatalogDefinition definition in catalog.Definitions)
        {
            writer.WriteStartObject();
            writer.WriteNumber("offset", definition.Offset);
            writer.WriteString("name", definition.Name);
            writer.WriteNumber("familyCode", definition.FamilyCode);
            writer.WriteNumber("shapeCode", definition.ShapeCode);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteBase64String("trailer", catalog.Trailer.Span);
        writer.WriteStartArray("textProperties");
        foreach (var property in catalog.TextProperties)
        {
            writer.WriteStartObject();
            writer.WriteNumber("offset", property.Offset);
            writer.WriteNumber("profileId", property.ProfileId);
            writer.WriteNumber("field4", property.Field4);
            writer.WriteNumber("code", property.Code);
            writer.WriteNumber("valueId", property.ValueId);
            if (property.Value is { } value) writer.WriteString("value", value);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteStartArray("propertyDefinitions");
        foreach (var definition in catalog.PropertyDefinitions)
        {
            writer.WriteStartObject();
            writer.WriteNumber("offset", definition.Offset);
            writer.WriteNumber("id", definition.Id);
            writer.WriteNumber("profileType", definition.ProfileType);
            writer.WriteString("name", definition.Name);
            writer.WriteString("symbol", definition.Symbol);
            writer.WriteString("label", definition.Label);
            writer.WriteNumber("quantityType", definition.QuantityType);
            writer.WriteNumber("orderNumber", definition.OrderNumber);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteEndObject();
    }
}
