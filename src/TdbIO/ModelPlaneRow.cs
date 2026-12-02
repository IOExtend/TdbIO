using System.Text;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>A saved model plane record shared by grid planes and separately stored planes.</summary>
/// <param name="Id">The object identifier shared with tables 1 and 3.</param>
/// <param name="Name">The stored name, which can be empty. Grid labels are stored separately in table 139.</param>
/// <param name="SecondLength">The saved length along the second coordinate system direction.</param>
public readonly record struct ModelPlaneRow(int Id, string Name, double SecondLength)
{
    /// <summary>The expected row body size in bytes.</summary>
    public const int ExpectedRowSize = 276;

    /// <summary>The table key in model database sections.</summary>
    public const int TableKey = 138;

    private const int NameOffset = 4;
    private const int SecondLengthOffset = 264;

    /// <summary>Decodes a model plane from a row body.</summary>
    /// <param name="body">The row body of table 138.</param>
    /// <param name="textEncoding">The name encoding, or null to choose it from the name bytes.</param>
    public static ModelPlaneRow Decode(ReadOnlySpan<byte> body, Encoding? textEncoding = null) =>
        Decode(body, textEncoding, null);

    /// <summary>Decodes a model plane from the given row, using the file's text encoding.</summary>
    public static ModelPlaneRow Decode(TableRow row)
    {
        try
        {
            return Decode(row.Body.Span, row.TextEncoding, row.Text?.CodePage);
        }
        catch (InvalidDataException e) when (e.Data[FormatError.OffsetKey] is long inner)
        {
            throw FormatError.At(FormatError.WithoutOffset(e.Message), row.Offset + 1 + inner, e.InnerException ?? e);
        }
    }

    internal static double ReadSecondLength(TableRow row) => ReadSecondLength(row.Body.Span, row.Offset + 1);

    private static double ReadSecondLength(ReadOnlySpan<byte> body, long bodyOffset)
    {
        double value = Bytes.F64(body, SecondLengthOffset);
        if (!double.IsFinite(value) || value < 0)
            throw FormatError.At("model plane second length must be finite and nonnegative", bodyOffset + SecondLengthOffset);
        return value;
    }

    private static ModelPlaneRow Decode(ReadOnlySpan<byte> body, Encoding? textEncoding, int? codePage)
    {
        if (body.Length < ExpectedRowSize)
            throw new ArgumentException("The row body is too short for a model plane.", nameof(body));

        double length = ReadSecondLength(body, 0);
        return new ModelPlaneRow(Bytes.I32(body, 0),
            Bytes.Text(body, NameOffset, SecondLengthOffset - NameOffset, textEncoding, codePage), length);
    }
}
