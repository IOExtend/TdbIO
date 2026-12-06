using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace TdbIO;

/// <summary>The task manager work types in a model's Worktypes.xml file.</summary>
public sealed class TaskWorkTypeCatalog
{
    private readonly Dictionary<string, TaskWorkType> _byCode;

    private TaskWorkTypeCatalog(List<TaskWorkType> workTypes, Dictionary<string, TaskWorkType> byCode)
    {
        WorkTypes = workTypes.AsReadOnly();
        _byCode = byCode;
    }

    /// <summary>The definitions in file order.</summary>
    public IReadOnlyList<TaskWorkType> WorkTypes { get; }

    /// <summary>Looks up an exact code, such as <see cref="Db1Task.WorkTypeCode"/>.</summary>
    /// <returns>The definition for the code, or null when absent.</returns>
    public TaskWorkType? FindByCode(string? code) => code is null ? null : _byCode.GetValueOrDefault(code);

    /// <summary>Reads a Worktypes.xml stream, leaving it open.</summary>
    /// <exception cref="InvalidDataException">The catalog is malformed or repeats a work type code.</exception>
    public static TaskWorkTypeCatalog Read(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = TdbFile.TextMaxLength,
        });
        XDocument document;
        try
        {
            document = XDocument.Load(reader);
        }
        catch (XmlException error)
        {
            throw new InvalidDataException("Invalid task manager work type XML.", error);
        }

        if (document.Root is not { } root || root.Name != "WorktypesList")
            throw new InvalidDataException("Expected a WorktypesList root.");

        var workTypes = new List<TaskWorkType>();
        var byCode = new Dictionary<string, TaskWorkType>(StringComparer.Ordinal);
        foreach (var element in root.Elements("Worktype"))
        {
            string? code = (string?)element.Attribute("id");
            string? name = (string?)element.Attribute("name");
            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
                throw new InvalidDataException("A work type is missing its code or name.");

            var item = new TaskWorkType(code, name, Number(element, "Consumption"), Number(element, "Time"),
                Scalar(element, "ReportProperty"), Scalar(element, "UdaNameForActual"), Scalar(element, "UdaNameForActualEnd"),
                Scalar(element, "UdaNameForPlanned"), Scalar(element, "UdaNameForPlannedEnd"));
            if (!byCode.TryAdd(code, item))
                throw new InvalidDataException("A work type code is repeated.");
            workTypes.Add(item);
        }

        return new TaskWorkTypeCatalog(workTypes, byCode);
    }

    private static string? Scalar(XElement element, string name)
    {
        using var children = element.Elements(name).GetEnumerator();
        if (!children.MoveNext()) return null;
        var value = children.Current;
        if (value.HasElements || children.MoveNext())
            throw new InvalidDataException($"Expected one text value for {name}.");
        return value.Value.Length == 0 ? null : value.Value;
    }

    private static double? Number(XElement element, string name)
    {
        string? value = Scalar(element, name);
        if (value is null) return null;
        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) &&
            double.IsFinite(number)) return number;
        throw new InvalidDataException($"Expected a finite number for {name}.");
    }
}

/// <summary>A task manager work type definition.</summary>
/// <param name="Code">The saved work type code.</param>
/// <param name="Name">The display name.</param>
/// <param name="Quantity">The configured quantity within <paramref name="Hours"/>.</param>
/// <param name="Hours">The configured number of hours for <paramref name="Quantity"/>.</param>
/// <param name="ReportProperty">The saved report property used as the work unit.</param>
/// <param name="ActualStartAttribute">The report attribute for actual start.</param>
/// <param name="ActualEndAttribute">The report attribute for actual end.</param>
/// <param name="PlannedStartAttribute">The report attribute for planned start.</param>
/// <param name="PlannedEndAttribute">The report attribute for planned end.</param>
public sealed record TaskWorkType(string Code, string Name, double? Quantity, double? Hours, string? ReportProperty,
    string? ActualStartAttribute, string? ActualEndAttribute, string? PlannedStartAttribute, string? PlannedEndAttribute)
{
    /// <summary>The configured quantity per hour when the catalog has a finite rate.</summary>
    public double? QuantityPerHour
    {
        get
        {
            if (Quantity is not >= 0 || Hours is not > 0) return null;
            double value = Quantity.Value / Hours.Value;
            return double.IsFinite(value) ? value : null;
        }
    }
}
