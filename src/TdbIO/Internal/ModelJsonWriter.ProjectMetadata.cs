using System.Text.Json;

namespace TdbIO.Internal;

internal static partial class ModelJsonWriter
{
    private static void WriteProjectMetadata(Utf8JsonWriter writer, TeklaModel model)
    {
        if (model.ProjectInfo is { } project)
        {
            writer.WriteStartObject("projectInfo");
            writer.WriteNumber("id", project.Id);
            writer.WriteString("projectNumber", project.ProjectNumber);
            writer.WriteString("name", project.Name);
            writer.WriteString("builder", project.Builder);
            writer.WriteString("location", project.Location);
            writer.WriteString("address", project.Address);
            writer.WriteString("postalBox", project.PostalBox);
            writer.WriteString("town", project.Town);
            writer.WriteString("region", project.Region);
            writer.WriteString("postalCode", project.PostalCode);
            writer.WriteString("country", project.Country);
            writer.WriteString("designer", project.Designer);
            writer.WriteString("startDate", project.StartDate);
            writer.WriteString("endDate", project.EndDate);
            writer.WriteString("object", project.Object);
            writer.WriteString("info1", project.Info1);
            writer.WriteString("info2", project.Info2);
            if (project.Description is { } description) writer.WriteString("description", description);
            if (project.ProjectBasePointGuid is Guid guid) writer.WriteString("projectBasePointGuid", guid);
            writer.WriteEndObject();
        }

        if (model.PhaseDefinitions.Count > 0)
        {
            writer.WriteStartArray("phaseDefinitions");
            foreach (var phase in model.PhaseDefinitions)
            {
                writer.WriteStartObject();
                writer.WriteNumber("id", phase.Id);
                writer.WriteNumber("phaseNumber", phase.PhaseNumber);
                writer.WriteString("name", phase.Name);
                if (phase.Comment is { } comment) writer.WriteString("comment", comment);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
        }

        if (model.BasePoints.Count == 0) return;
        writer.WriteStartArray("basePoints");
        foreach (var point in model.BasePoints)
        {
            long at = point.Row.Offset + 1;
            writer.WriteStartObject();
            writer.WriteNumber("id", point.Id);
            writer.WriteString("guid", point.Guid);
            writer.WriteString("initialGuid", point.InitialGuid);
            writer.WriteString("name", point.Name);
            writer.WriteString("description", point.Description);
            writer.WriteString("coordinateSystem", point.CoordinateSystem);
            writer.WriteBoolean("isProjectBasePoint", point.IsProjectBasePoint);
            WriteFiniteNumber(writer, "northSouth", point.NorthSouth, at + 856);
            WriteFiniteNumber(writer, "eastWest", point.EastWest, at + 864);
            WriteFiniteNumber(writer, "elevation", point.Elevation, at + 872);
            WriteFiniteNumber(writer, "latitude", point.Latitude, at + 880);
            WriteFiniteNumber(writer, "longitude", point.Longitude, at + 888);
            writer.WriteStartObject("modelLocation");
            WriteFiniteNumber(writer, "x", point.ModelLocation.X, at + 896);
            WriteFiniteNumber(writer, "y", point.ModelLocation.Y, at + 904);
            WriteFiniteNumber(writer, "z", point.ModelLocation.Z, at + 912);
            writer.WriteEndObject();
            WriteFiniteNumber(writer, "angleToNorthRadians", point.AngleToNorthRadians, at + 920);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
    }
}
