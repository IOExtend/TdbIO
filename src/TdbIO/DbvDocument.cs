using System.Text;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>A gzip file whose content starts with <c>DBV@</c>: a name, a GUID list, a few lists of numbers and table
/// sections. Some of the numbers have no property and stay in <see cref="Payload"/>. The reader checks only part of the
/// numbers; where one of those differs from what is always seen, it is reported in <see cref="TdbDocument.Warnings"/>
/// or the file is rejected.</summary>
public sealed class DbvDocument : TdbDocument
{
    private readonly long _transactionHeaderOffset;

    internal DbvDocument(IReadOnlyList<string> warnings, string name, IReadOnlyList<uint> prologue, IReadOnlyList<uint> listHeader,
        IReadOnlyList<DbvGuidRecord> guidRecords, uint baseOffset, uint currentOffset, uint lastEventOffset,
        IReadOnlyList<DbvC9Record> c9Records, IReadOnlyList<TableSection> sections, ReadOnlyMemory<byte> payload,
        long transactionHeaderOffset)
        : base(TdbFileKind.Dbv, warnings)
    {
        Name = name;
        Prologue = prologue;
        ListHeader = listHeader;
        GuidRecords = guidRecords;
        BaseOffset = baseOffset;
        CurrentOffset = currentOffset;
        LastEventOffset = lastEventOffset;
        C9Records = c9Records;
        Sections = sections;
        Payload = payload;
        _transactionHeaderOffset = transactionHeaderOffset;
    }

    /// <summary>The name stored after the signature, printable ASCII.</summary>
    public string Name { get; }

    /// <summary>The domain identifier of the database (from <see cref="Prologue"/> word 1: 2 for options, 3 for environment, 4 for analysis).</summary>
    public uint DomainId => Prologue[1];

    /// <summary>The generation/version number of the domain file (from <see cref="ListHeader"/> word 3), equals <c>GuidRecords.Count + 1</c>.</summary>
    public uint Generation => ListHeader[3];

    /// <summary>The starting TimeId counter, stored after the GUID records.</summary>
    public uint BaseOffset { get; }

    /// <summary>The final TimeId counter. The reader warns when it is not <c>BaseOffset + 32 · K</c>,
    /// where <c>K</c> is the length stored before the lists.</summary>
    public uint CurrentOffset { get; }

    /// <summary>The stored TimeId counter minus one nominal step. The reader warns when it is not
    /// <c>CurrentOffset - 32</c>.</summary>
    public uint LastEventOffset { get; }

    /// <summary>The six raw numbers after the name.</summary>
    public IReadOnlyList<uint> Prologue { get; }

    /// <summary>The four raw numbers after the list marker. The last one is the number of GUID records plus one.</summary>
    public IReadOnlyList<uint> ListHeader { get; }

    /// <summary>The GUID records in file order.</summary>
    public IReadOnlyList<DbvGuidRecord> GuidRecords { get; }

    /// <summary>The records that start with <c>C9 C0 CE DB</c>.</summary>
    public IReadOnlyList<DbvC9Record> C9Records { get; }

    /// <summary>The table sections, which run to the end of the data. Row bodies are raw.</summary>
    public IReadOnlyList<TableSection> Sections { get; }

    /// <summary>The unpacked bytes of the file.</summary>
    public ReadOnlyMemory<byte> Payload { get; }

    /// <summary>Reads signed TimeId counter steps and their GUID record indices in file order.</summary>
    /// <exception cref="InvalidDataException">The step layout, indices or counter values are invalid.</exception>
    public IReadOnlyList<DbvTransactionStep> ReadTransactionSteps() =>
        DbvReader.ReadTransactionSteps(Payload.Span, _transactionHeaderOffset, BaseOffset, CurrentOffset, GuidRecords.Count);

    /// <summary>Reads the recognized option entries in a model or drawing options file, in section and row order.
    /// Boolean, integer, real and text entries use <see cref="DbvOption{T}"/> with the corresponding value type.</summary>
    /// <returns>The stored entries, or an empty sequence for other domains.</returns>
    /// <exception cref="InvalidDataException">An entry in a recognized layout is malformed.</exception>
    public IEnumerable<DbvOption> ReadOptions() =>
        DomainId == 2 && Name is ("EnvModelOptions" or "EnvDrawingOptions") ? DbvOptionReader.Read(Payload, Sections) : [];

    /// <summary>Reads the user-defined attribute schema and settings stored in recognized Environment sections.</summary>
    /// <returns>The schema, or null for other domains.</returns>
    /// <exception cref="InvalidDataException">A recognized entry is malformed or a link cannot be resolved.</exception>
    public DbvAttributeSchema? ReadAttributeSchema() =>
        DomainId == 3 && Name == "Environment" ? DbvAttributeReader.Read(Payload.Span, Sections) : null;

    internal static DbvDocument Create(byte[] data, Encoding? textEncoding = null) => DbvReader.Read(data, [], textEncoding);
}
