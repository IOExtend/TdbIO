using TdbIO.Internal;

namespace TdbIO;

/// <summary>A <c>guid.mapper</c> file: a header line and pairs of GUIDs.</summary>
public sealed class GuidMapperDocument : TdbDocument
{
    private readonly Dictionary<Guid, Guid> _mappings;

    private GuidMapperDocument(ReadOnlyMemory<byte> headerLine, IReadOnlyList<GuidPair> pairs, Dictionary<Guid, Guid> mappings)
        : base(TdbFileKind.GuidMapper, [])
    {
        HeaderLine = headerLine;
        Pairs = pairs;
        _mappings = mappings;
    }

    /// <summary>The first line without its LF, as raw bytes: it names a model file, and the encoding of names is not
    /// known.</summary>
    public ReadOnlyMemory<byte> HeaderLine { get; }

    /// <summary>The pairs in file order.</summary>
    public IReadOnlyList<GuidPair> Pairs { get; }

    /// <summary>Returns the GUID in the second column on the line whose first column equals
    /// <paramref name="first"/>, or null when there is no matching line.</summary>
    public Guid? FindMappedGuid(Guid first) => _mappings.TryGetValue(first, out Guid second) ? second : null;

    internal static GuidMapperDocument Create(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var (header, pairs, mappings) = GuidMapperReader.Read(data);
        return new GuidMapperDocument(header, pairs, mappings);
    }
}
