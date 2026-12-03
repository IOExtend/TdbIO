using TdbIO.Internal;

namespace TdbIO;

/// <summary>A model records file (<c>.db2</c>, also <c>xslib.db2</c> and their <c>.bak</c> copies): the header and the
/// records up to the end of the file.</summary>
public sealed class Db2Document : TdbDocument
{
    private readonly byte[] _payload;

    private Db2Document(byte[] payload, string version, Guid modelGuid, IReadOnlyList<Db2Record> records)
        : base(TdbFileKind.Db2, [])
    {
        _payload = payload;
        Version = version;
        ModelGuid = modelGuid;
        Records = records;
    }

    /// <summary>The version text of the header (bytes 8 to 11), four characters <c>d.dd</c>.</summary>
    public string Version { get; }

    /// <summary>The model GUID of the header (bytes 13 to 48).</summary>
    public Guid ModelGuid { get; }

    /// <summary>The records in file order; they end exactly at the end of the file.</summary>
    public IReadOnlyList<Db2Record> Records { get; }

    /// <summary>The whole unpacked file, header included.</summary>
    public ReadOnlyMemory<byte> Payload => _payload;

    /// <summary>Reads numbering series from active rows of key 22 and body size 80 in file order.
    /// Rows with other layouts or labels remain available in <see cref="Records"/>.</summary>
    public IReadOnlyList<Db2NumberingSeries> ReadNumberingSeries() => Db2Reader.ReadNumberingSeries(_payload, Records);

    internal static Db2Document Create(byte[] payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var (_, version, modelGuid) = XsteelHeader.Read(payload, XsteelHeader.Db2Type);
        return new Db2Document(payload, version, modelGuid, Db2Reader.Read(payload));
    }
}
