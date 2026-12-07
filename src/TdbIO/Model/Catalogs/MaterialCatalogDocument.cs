using System.Text;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>A version 3 Tekla material catalog (<c>matdb.bin</c>).</summary>
public sealed class MaterialCatalogDocument : TdbDocument
{
    private readonly Dictionary<string, MaterialCatalogGrade?> gradesByName = new(StringComparer.Ordinal);
    private readonly ILookup<string, MaterialCatalogProperty> propertiesByGrade;
    private readonly ILookup<string, MaterialCatalogPropertyDefinition> definitionsByName;
    private readonly ILookup<string, MaterialCatalogLabel> labelsByKey;

    private MaterialCatalogDocument(byte[] data, MaterialCatalogSection[] sections, MaterialCatalogGrade[] grades,
        MaterialCatalogProperty[] properties, MaterialCatalogPropertyDefinition[] definitions, MaterialCatalogLabel[] labels)
        : base(TdbFileKind.MaterialCatalog, [])
    {
        Payload = data;
        Sections = Array.AsReadOnly(sections);
        Grades = Array.AsReadOnly(grades);
        Properties = Array.AsReadOnly(properties);
        PropertyDefinitions = Array.AsReadOnly(definitions);
        Labels = Array.AsReadOnly(labels);
        propertiesByGrade = properties.ToLookup(property => property.GradeName, StringComparer.Ordinal);
        definitionsByName = definitions.ToLookup(definition => definition.Name, StringComparer.Ordinal);
        labelsByKey = labels.ToLookup(label => label.Key, StringComparer.Ordinal);

        foreach (var grade in grades)
        {
            AddName(grade.Name, grade);
            AddName(grade.Alias1, grade);
            AddName(grade.Alias2, grade);
            AddName(grade.Alias3, grade);
        }
    }

    /// <summary>The stored catalog version.</summary>
    public int Version => MaterialCatalogReader.Version;

    /// <summary>The complete unpacked catalog.</summary>
    public ReadOnlyMemory<byte> Payload { get; }

    /// <summary>The sections in file order, with their raw record bytes.</summary>
    public IReadOnlyList<MaterialCatalogSection> Sections { get; }

    /// <summary>The stored grades in file order.</summary>
    public IReadOnlyList<MaterialCatalogGrade> Grades { get; }

    /// <summary>The stored integer and floating-point property rows in file order.</summary>
    public IReadOnlyList<MaterialCatalogProperty> Properties { get; }

    /// <summary>The saved property definitions in file order.</summary>
    public IReadOnlyList<MaterialCatalogPropertyDefinition> PropertyDefinitions { get; }

    /// <summary>The saved display labels in file order.</summary>
    public IReadOnlyList<MaterialCatalogLabel> Labels { get; }

    /// <summary>Finds a grade by exact name or alias. Returns null for missing or ambiguous names.</summary>
    public MaterialCatalogGrade? FindGrade(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return gradesByName.GetValueOrDefault(name);
    }

    /// <summary>Returns the properties with the exact stored grade name, including repeated property names.</summary>
    public IEnumerable<MaterialCatalogProperty> GetProperties(string gradeName)
    {
        ArgumentNullException.ThrowIfNull(gradeName);
        return propertiesByGrade[gradeName];
    }

    /// <summary>Finds a unique property definition by exact name, or returns null.</summary>
    public MaterialCatalogPropertyDefinition? FindPropertyDefinition(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return FindUnique(definitionsByName[name]);
    }

    /// <summary>Finds a unique display label by exact key, or returns null.</summary>
    public MaterialCatalogLabel? FindLabel(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return FindUnique(labelsByKey[key]);
    }

    /// <summary>Returns the catalog headers, material grades and properties as native JSON.</summary>
    public string ToJson(bool indented = false)
    {
        using var stream = new MemoryStream();
        WriteJson(stream, indented);
        return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
    }

    /// <summary>Writes the catalog headers, grades and properties as native JSON, leaving the stream open.</summary>
    public void WriteJson(Stream stream, bool indented = false) => MaterialCatalogJsonWriter.Write(this, stream, indented);

    private void AddName(string name, MaterialCatalogGrade grade)
    {
        if (name.Length == 0) return;
        if (!gradesByName.TryAdd(name, grade) && gradesByName[name]?.Offset != grade.Offset)
            gradesByName[name] = null;
    }

    private static T? FindUnique<T>(IEnumerable<T> rows) where T : struct
    {
        using var matches = rows.GetEnumerator();
        if (!matches.MoveNext()) return null;
        var row = matches.Current;
        return matches.MoveNext() ? null : row;
    }

    internal static MaterialCatalogDocument Create(byte[] data, Encoding? encoding)
    {
        var (sections, grades, properties, definitions, labels) = MaterialCatalogReader.Read(data, encoding);
        return new(data, sections, grades, properties, definitions, labels);
    }
}
