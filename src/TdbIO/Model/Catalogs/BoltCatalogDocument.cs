using System.Text;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>A version 3 Tekla bolt element catalog (<c>screwdb.db</c>).</summary>
public sealed class BoltCatalogDocument : TdbDocument
{
    private readonly ILookup<(string Standard, float Diameter), BoltCatalogElement> screwsBySize;

    private BoltCatalogDocument(byte[] data, BoltCatalogElement[] elements) : base(TdbFileKind.BoltCatalog, [])
    {
        Payload = data;
        Elements = Array.AsReadOnly(elements);
        screwsBySize = elements.Where(element => element.TypeCode == 1)
            .ToLookup(element => (element.Standard, (float)element.Diameter));
    }

    /// <summary>The stored catalog version.</summary>
    public int Version => BoltCatalogReader.Version;

    /// <summary>The complete catalog, including unclassified record fields.</summary>
    public ReadOnlyMemory<byte> Payload { get; }

    /// <summary>The components in file order.</summary>
    public IReadOnlyList<BoltCatalogElement> Elements { get; }

    /// <summary>Finds screws by exact component standard and single-precision diameter, in file order.</summary>
    public IEnumerable<BoltCatalogElement> FindScrews(string standard, float diameter)
    {
        ArgumentNullException.ThrowIfNull(standard);
        return standard.Length > 0 && float.IsFinite(diameter) && diameter > 0
            ? screwsBySize[(standard, diameter)]
            : [];
    }

    /// <summary>Returns the elements as native JSON.</summary>
    public string ToJson(bool indented = false)
    {
        using var stream = new MemoryStream();
        WriteJson(stream, indented);
        return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
    }

    /// <summary>Writes the elements as native JSON, leaving the stream open.</summary>
    public void WriteJson(Stream stream, bool indented = false) => BoltCatalogJsonWriter.Write(this, stream, indented);

    internal static BoltCatalogDocument Create(byte[] data, Encoding? encoding) =>
        new(data, BoltCatalogReader.ReadElements(data, encoding));
}
