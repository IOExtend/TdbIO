using System.Text;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>The decoded fields of a saved DB1 reference model row.</summary>
/// <param name="Row">The original table 55 row with its marker and transaction TimeIds.</param>
/// <param name="Id">The saved reference model identifier.</param>
/// <param name="SourcePath">The stored source file path.</param>
/// <param name="Scale">The stored scale factor.</param>
/// <param name="RevisionListId">The first revision list block identifier, or zero for an empty list.</param>
/// <param name="CurrentRevisionHash">The stored hash of the current revision, when present.</param>
/// <param name="BasePointGuid">The stored base point GUID, when present.</param>
public readonly record struct ReferenceModelRow(TableRow Row, int Id, string SourcePath, double Scale,
    int RevisionListId, string? CurrentRevisionHash, Guid? BasePointGuid)
{
    /// <summary>The table key in a model database.</summary>
    public const int TableKey = 55;

    /// <summary>The size in bytes of the supported body layout.</summary>
    public const int ExpectedRowSize = 361;

    internal const int RevisionListOffset = 276;

    internal static ReferenceModelRow Decode(TableRow row)
    {
        var body = row.Body.Span;
        if (body.Length != ExpectedRowSize)
            throw new ArgumentException("The row body does not match the supported reference model layout.", nameof(row));

        string source = ReadText(row, 20, 256, row.TextEncoding, row.Text?.CodePage);
        var basePoint = ReadBasePointGuid(row);
        return new ReferenceModelRow(row, Bytes.I32(body, 0), source, Bytes.F64(body, 8),
            Bytes.I32(body, RevisionListOffset), ReadCurrentRevisionHash(row), basePoint);
    }

    internal static string? ReadCurrentRevisionHash(TableRow row)
    {
        string hash = ReadText(row, 280, 40, row.TextEncoding, row.Text?.CodePage);
        return hash.Length == 0 ? null : hash;
    }

    private static Guid? ReadBasePointGuid(TableRow row)
    {
        const int offset = 322;
        string text = ReadText(row, offset, 39, Encoding.ASCII);
        if (text.Length == 0) return null;
        if (!Guid.TryParseExact(text, "D", out var guid))
            throw FormatError.At("Invalid reference model base point GUID", row.Offset + 1 + offset);
        return guid == Guid.Empty ? null : guid;
    }

    private static string ReadText(TableRow row, int offset, int length, Encoding? encoding, int? codePage = null)
    {
        try
        {
            return Bytes.Text(row.Body.Span, offset, length, encoding, codePage);
        }
        catch (InvalidDataException error) when (error.Data[FormatError.OffsetKey] is long relative)
        {
            throw FormatError.At(FormatError.WithoutOffset(error.Message), row.Offset + 1 + relative, error.InnerException ?? error);
        }
    }
}
