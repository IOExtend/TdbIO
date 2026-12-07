using TdbIO.Internal;

namespace TdbIO;

/// <summary>The Task Manager report properties and units saved in a model's WorkTypeProperties.xml file.</summary>
public sealed class TaskWorkTypePropertyCatalog
{
    private readonly Dictionary<string, TaskWorkTypeProperty> _byName;

    private TaskWorkTypePropertyCatalog(List<TaskWorkTypeProperty> properties, Dictionary<string, TaskWorkTypeProperty> byName)
    {
        Properties = properties.AsReadOnly();
        _byName = byName;
    }

    /// <summary>The saved definitions in file order, including hidden and repeated entries.</summary>
    public IReadOnlyList<TaskWorkTypeProperty> Properties { get; }

    /// <summary>Finds the first exact display name or report property match in file order.</summary>
    /// <returns>The matching definition, or null when absent.</returns>
    public TaskWorkTypeProperty? FindByName(string? name) => name is null ? null : _byName.GetValueOrDefault(name);

    /// <summary>Reads a WorkTypeProperties.xml stream, leaving it open.</summary>
    /// <exception cref="InvalidDataException">The catalog is malformed or a property lacks a valid definition.</exception>
    public static TaskWorkTypePropertyCatalog Read(Stream stream)
    {
        var root = TaskManagerXml.ReadRoot(stream, "ModelOrganizeProperties", "work type property");
        var properties = new List<TaskWorkTypeProperty>();
        var byName = new Dictionary<string, TaskWorkTypeProperty>(StringComparer.Ordinal);
        foreach (var element in root.Elements("PresentedProperties"))
        {
            string? name = (string?)element.Attribute("Display_name");
            string? report = (string?)element.Attribute("REPORT_property_name");
            string? unit = (string?)element.Attribute("Display_type");
            string? type = (string?)element.Attribute("Property_type");
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(report) ||
                unit is null || string.IsNullOrWhiteSpace(type))
                throw new InvalidDataException("A work type property is missing its name, report property, unit or type.");

            bool hidden = ((string?)element.Attribute("Hidden"))?.Trim() switch
            {
                "true" or "1" => true,
                "false" or "0" => false,
                _ => throw new InvalidDataException("A work type property has an invalid Hidden value."),
            };
            var property = new TaskWorkTypeProperty(name, report, unit, type, hidden);
            properties.Add(property);
            byName.TryAdd(name, property);
            byName.TryAdd(report, property);
        }

        return new TaskWorkTypePropertyCatalog(properties, byName);
    }
}

/// <summary>A saved Task Manager report property definition.</summary>
/// <param name="DisplayName">The label used in the Task Manager unit selector.</param>
/// <param name="ReportProperty">The saved report attribute or calculation expression.</param>
/// <param name="DisplayUnit">The unit label as saved.</param>
/// <param name="PropertyType">The stored value type, including calc for a calculation.</param>
/// <param name="IsHidden">The saved flag for hiding the property.</param>
public sealed record TaskWorkTypeProperty(string DisplayName, string ReportProperty, string DisplayUnit,
    string PropertyType, bool IsHidden);
