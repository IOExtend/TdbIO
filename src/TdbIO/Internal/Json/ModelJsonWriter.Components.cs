using System.Text.Json;

namespace TdbIO.Internal;

internal static partial class ModelJsonWriter
{
    private static void WriteComponents(Utf8JsonWriter writer, TeklaModel model)
    {
        if (model.Connections.Count > 0)
        {
            writer.WriteStartArray("connections");
            foreach (var connection in model.Connections)
            {
                writer.WriteStartObject();
                writer.WriteNumber("id", connection.Id);
                writer.WriteString("guid", connection.Guid);
                writer.WriteNumber("number", connection.Number);
                if (connection.ParentId is int parentId) writer.WriteNumber("parentId", parentId);
                if (connection.PrimaryObjectId is int primaryId) writer.WriteNumber("primaryObjectId", primaryId);
                if (connection.FirstSecondaryObjectId is int secondaryId)
                    writer.WriteNumber("firstSecondaryObjectId", secondaryId);
                if (connection.FirstSecondaryPoint is { } point) WritePoint(writer, "firstSecondaryPoint", point);
                writer.WriteNumber("storedSecondaryObjectCount", connection.StoredSecondaryObjectCount);
                if (connection.SecondaryObjectIds.Count > 0)
                {
                    writer.WriteStartArray("secondaryObjectIds");
                    foreach (int id in connection.SecondaryObjectIds) writer.WriteNumberValue(id);
                    writer.WriteEndArray();
                }
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
        }

        if (model.MacroComponents.Count > 0)
        {
            writer.WriteStartArray("macroComponents");
            foreach (var macro in model.MacroComponents)
            {
                writer.WriteStartObject();
                writer.WriteNumber("id", macro.Id);
                writer.WriteString("guid", macro.Guid);
                writer.WriteNumber("storedComponentCode", macro.StoredComponentCode);
                writer.WriteNumber("field20", macro.Field20);
                if (macro.ParentId is int parentId) writer.WriteNumber("parentId", parentId);
                writer.WriteStartArray("inputObjectIds");
                foreach (int id in macro.InputObjectIds) writer.WriteNumberValue(id);
                writer.WriteEndArray();
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
        }
    }
}
