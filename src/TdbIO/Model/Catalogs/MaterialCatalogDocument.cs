using System.Text;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>A version 3 Tekla material catalog (<c>matdb.bin</c>).</summary>
public sealed class MaterialCatalogDocument : TdbDocument
{
    private readonly Dictionary<string, MaterialCatalogGrade?> gradesByName = new(StringComparer.Ordinal);

    private MaterialCatalogDocument(byte[] data, MaterialCatalogSection[] sections, MaterialCatalogGrade[] grades)
        : base(TdbFileKind.MaterialCatalog, [])
    {
        Payload = data;
        Sections = Array.AsReadOnly(sections);
        Grades = Array.AsReadOnly(grades);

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

    /// <summary>Finds a grade by exact name or alias. Returns null for missing or ambiguous names.</summary>
    public MaterialCatalogGrade? FindGrade(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return gradesByName.GetValueOrDefault(name);
    }

    /// <summary>Returns the catalog headers and material grades as native JSON.</summary>
    public string ToJson(bool indented = false)
    {
        using var stream = new MemoryStream();
        WriteJson(stream, indented);
        return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
    }

    /// <summary>Writes the catalog headers and material grades as native JSON, leaving the stream open.</summary>
    public void WriteJson(Stream stream, bool indented = false) => MaterialCatalogJsonWriter.Write(this, stream, indented);

    private void AddName(string name, MaterialCatalogGrade grade)
    {
        if (name.Length == 0) return;
        if (!gradesByName.TryAdd(name, grade) && gradesByName[name]?.Offset != grade.Offset)
            gradesByName[name] = null;
    }

    internal static MaterialCatalogDocument Create(byte[] data, Encoding? encoding)
    {
        var (sections, grades) = MaterialCatalogReader.Read(data, encoding);
        return new(data, sections, grades);
    }
}
