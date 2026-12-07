using TdbIO.Internal;

namespace TdbIO;

/// <summary>A bolt assembly definition from a Tekla JSON catalog export.</summary>
/// <param name="Standard">The assembly standard stored as <c>ass_din</c>.</param>
/// <param name="Din">The value stored as <c>din</c>.</param>
/// <param name="ScrewStandard">The referenced screw standard.</param>
/// <param name="Nut1Standard">The first nut standard.</param>
/// <param name="Nut2Standard">The second nut standard.</param>
/// <param name="Washer1Standard">The first washer standard.</param>
/// <param name="Washer2Standard">The second washer standard.</param>
/// <param name="Washer3Standard">The third washer standard.</param>
/// <param name="ShortName">The stored short name.</param>
/// <param name="Grade">The stored assembly grade.</param>
/// <param name="Material">The stored assembly material.</param>
/// <param name="SurfaceFinish">The stored surface finish.</param>
/// <param name="ProductionGrade">The stored production grade.</param>
/// <param name="AdditionalDistance">The value stored as <c>add_dist</c>.</param>
public readonly record struct BoltAssemblyCatalogEntry(string Standard, string Din, string ScrewStandard,
    string Nut1Standard, string Nut2Standard, string Washer1Standard, string Washer2Standard, string Washer3Standard,
    string ShortName, string Grade, string Material, string SurfaceFinish, string ProductionGrade, double AdditionalDistance);

/// <summary>The six values stored as <c>p1</c> through <c>p6</c> on a catalog element.</summary>
/// <param name="P1">The value of <c>p1</c>.</param>
/// <param name="P2">The value of <c>p2</c>.</param>
/// <param name="P3">The value of <c>p3</c>.</param>
/// <param name="P4">The value of <c>p4</c>.</param>
/// <param name="P5">The value of <c>p5</c>.</param>
/// <param name="P6">The value of <c>p6</c>.</param>
public readonly record struct BoltCatalogParameters(double P1, double P2, double P3, double P4, double P5, double P6);

/// <summary>A screw, nut or other element in a Tekla bolt catalog.</summary>
/// <param name="Name">The stored element name.</param>
/// <param name="Standard">The element standard stored as <c>din</c>.</param>
/// <param name="Diameter">The stored diameter in millimetres.</param>
/// <param name="Length">The stored length in millimetres.</param>
/// <param name="TypeCode">The stored element type code.</param>
/// <param name="Weight">The stored weight value.</param>
/// <param name="Parameters">The six stored numeric parameters.</param>
public readonly record struct BoltCatalogElement(string Name, string Standard, double Diameter, double Length, int TypeCode,
    double Weight, BoltCatalogParameters Parameters);

/// <summary>Assembly definitions and bolt elements read from an explicitly supplied JSON <c>.bass</c> export.</summary>
public sealed class BoltAssemblyCatalog
{
    private readonly ILookup<string, BoltAssemblyCatalogEntry> _assembliesByStandard;
    private readonly ILookup<(string Standard, float Diameter), BoltCatalogElement> _screwsBySize;

    private BoltAssemblyCatalog(List<BoltAssemblyCatalogEntry> assemblies, List<BoltCatalogElement> elements)
    {
        Assemblies = assemblies.AsReadOnly();
        Elements = elements.AsReadOnly();
        _assembliesByStandard = assemblies.ToLookup(row => row.Standard, StringComparer.Ordinal);
        _screwsBySize = elements.Where(row => row.TypeCode == 1).ToLookup(row => (row.Standard, (float)row.Diameter));
    }

    /// <summary>The assembly definitions in file order.</summary>
    public IReadOnlyList<BoltAssemblyCatalogEntry> Assemblies { get; }

    /// <summary>The component entries in file order.</summary>
    public IReadOnlyList<BoltCatalogElement> Elements { get; }

    /// <summary>Finds all catalog screw sizes for a model's stored assembly standard and diameter, in file order.</summary>
    /// <remarks>The standard is case-sensitive. Diameters are compared at the precision stored by the model.
    /// An absent or ambiguous assembly has no result.</remarks>
    public IEnumerable<BoltCatalogElement> FindScrews(BoltAttrRow attributes)
    {
        if (string.IsNullOrEmpty(attributes.Standard) || !float.IsFinite(attributes.Diameter) || attributes.Diameter <= 0)
            return [];

        using var assemblies = _assembliesByStandard[attributes.Standard].GetEnumerator();
        if (!assemblies.MoveNext()) return [];
        string screwStandard = assemblies.Current.ScrewStandard;
        return assemblies.MoveNext() || screwStandard.Length == 0
            ? []
            : _screwsBySize[(screwStandard, attributes.Diameter)];
    }

    /// <summary>Finds the unique catalog screw matching the saved value at offset 280.</summary>
    /// <remarks>The search uses the stored standard and diameter. Lengths are compared at model precision.</remarks>
    /// <returns>The matching catalog screw, or null when the assembly or length is missing or ambiguous.</returns>
    public BoltCatalogElement? FindScrewAtStoredLength(BoltAttrRow attributes)
    {
        float length = attributes.Field280;
        if (!float.IsFinite(length) || length <= 0)
            return null;

        BoltCatalogElement? match = null;
        foreach (var candidate in FindScrews(attributes))
        {
            if ((float)candidate.Length != length)
                continue;
            if (match.HasValue)
                return null;
            match = candidate;
        }
        return match;
    }

    /// <summary>Reads the specified JSON bolt assembly catalog file.</summary>
    public static BoltAssemblyCatalog Read(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Read(stream);
    }

    /// <summary>Reads a JSON bolt assembly catalog from the current position and leaves the stream open.</summary>
    /// <exception cref="InvalidDataException">The catalog is malformed or a required field has an invalid value.</exception>
    public static BoltAssemblyCatalog Read(Stream stream)
    {
        var (assemblies, elements) = BoltAssemblyExportReader.Read(stream);
        return new(assemblies, elements);
    }
}
