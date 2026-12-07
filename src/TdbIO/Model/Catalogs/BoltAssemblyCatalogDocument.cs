using System.Text;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>A version 3 Tekla bolt assembly catalog (<c>assdb.db</c>).</summary>
public sealed class BoltAssemblyCatalogDocument : TdbDocument
{
    private readonly ILookup<string, BoltAssemblyDefinition> assembliesByStandard;

    private BoltAssemblyCatalogDocument(byte[] data, BoltAssemblyDefinition[] assemblies)
        : base(TdbFileKind.BoltAssemblyCatalog, [])
    {
        Payload = data;
        Assemblies = Array.AsReadOnly(assemblies);
        assembliesByStandard = assemblies.ToLookup(assembly => assembly.Standard, StringComparer.Ordinal);
    }

    /// <summary>The stored catalog version.</summary>
    public int Version => BoltCatalogReader.Version;

    /// <summary>The complete catalog, including unclassified record fields.</summary>
    public ReadOnlyMemory<byte> Payload { get; }

    /// <summary>The assembly definitions in file order.</summary>
    public IReadOnlyList<BoltAssemblyDefinition> Assemblies { get; }

    /// <summary>Finds an assembly by exact standard. Missing or ambiguous standards yield null.</summary>
    public BoltAssemblyDefinition? FindAssembly(string standard)
    {
        ArgumentNullException.ThrowIfNull(standard);
        if (standard.Length == 0) return null;
        using var matches = assembliesByStandard[standard].GetEnumerator();
        if (!matches.MoveNext()) return null;
        var assembly = matches.Current;
        return matches.MoveNext() ? null : assembly;
    }

    /// <summary>Returns the assembly definitions as native JSON.</summary>
    public string ToJson(bool indented = false)
    {
        using var stream = new MemoryStream();
        WriteJson(stream, indented);
        return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
    }

    /// <summary>Writes the assembly definitions as native JSON, leaving the stream open.</summary>
    public void WriteJson(Stream stream, bool indented = false) => BoltCatalogJsonWriter.Write(this, stream, indented);

    internal static BoltAssemblyCatalogDocument Create(byte[] data, Encoding? encoding) =>
        new(data, BoltCatalogReader.ReadAssemblies(data, encoding));
}

/// <summary>A stored bolt assembly and the standards of its components.</summary>
/// <param name="Offset">The byte offset of the record marker.</param>
/// <param name="Standard">The assembly standard.</param>
/// <param name="Grade">The assembly grade.</param>
/// <param name="ScrewStandard">The referenced screw standard.</param>
/// <param name="Nut1Standard">The first nut standard.</param>
/// <param name="Nut2Standard">The second nut standard.</param>
/// <param name="Washer1Standard">The first washer standard.</param>
/// <param name="Washer2Standard">The second washer standard.</param>
/// <param name="Washer3Standard">The third washer standard.</param>
/// <param name="ShortName">The stored short name.</param>
public readonly record struct BoltAssemblyDefinition(int Offset, string Standard, string Grade, string ScrewStandard,
    string Nut1Standard, string Nut2Standard, string Washer1Standard, string Washer2Standard, string Washer3Standard,
    string ShortName);
