using System.Text;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>A stored bolting attribute record in table 108.</summary>
/// <param name="Id">The stored attribute identifier.</param>
/// <param name="PointCount">The stored count of points in the referenced bolt group point list.</param>
/// <param name="Text50">The stored text starting at body offset 50.</param>
/// <param name="Text94">The stored text starting at body offset 94.</param>
/// <param name="Standard">The stored bolt catalog standard.</param>
/// <param name="Diameter">The stored nominal bolt diameter in millimetres.</param>
public readonly record struct BoltAttrRow(int Id, int PointCount, string Text50, string Text94, string Standard, float Diameter)
{
    /// <summary>The table key.</summary>
    public const int TableKey = 108;

    /// <summary>The expected row body size in bytes.</summary>
    public const int ExpectedRowSize = 316;

    /// <summary>Decodes the given body with the default text decoding rules.</summary>
    public static BoltAttrRow Decode(ReadOnlySpan<byte> body) => Decode(body, null);

    /// <summary>Decodes the given body with the specified text encoding, or the default rules when it is null.</summary>
    public static BoltAttrRow Decode(ReadOnlySpan<byte> body, Encoding? textEncoding) => Decode(body, textEncoding, null);

    /// <summary>Decodes the given row using its document's text decoding rules.</summary>
    public static BoltAttrRow Decode(TableRow row)
    {
        try
        {
            return Decode(row.Body.Span, row.TextEncoding, row.Text?.CodePage);
        }
        catch (InvalidDataException error) when (error.Data[FormatError.OffsetKey] is long offset)
        {
            throw FormatError.At(FormatError.WithoutOffset(error.Message), row.Offset + 1 + offset, error.InnerException ?? error);
        }
    }

    private static BoltAttrRow Decode(ReadOnlySpan<byte> body, Encoding? encoding, int? codePage)
    {
        if (body.Length < ExpectedRowSize)
            throw new ArgumentException("The row body is too short for a bolt attribute record.", nameof(body));

        return new(Bytes.I32(body, 0), Bytes.I32(body, 20),
            Bytes.Text(body, 50, 42, encoding, codePage), Bytes.Text(body, 94, 62, encoding, codePage),
            Bytes.Text(body, 156, 96, encoding, codePage), Bytes.F32(body, 252));
    }
}
