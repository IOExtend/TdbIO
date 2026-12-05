using System.Text;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>The label of a grid plane in a model database.</summary>
/// <param name="Id">The model object identifier of the grid plane in table 1.</param>
/// <param name="Label">The stored text of the grid plane label.</param>
public readonly record struct GridPlaneLabelRow(int Id, string Label)
{
    /// <summary>The expected row body size in bytes.</summary>
    public const int ExpectedRowSize = 100;

    /// <summary>The table key in model database sections.</summary>
    public const int TableKey = 139;

    private const int LabelOffset = 4;
    private const int LabelWidth = 36;

    /// <summary>Decodes a grid plane label from a row body.</summary>
    /// <param name="body">The row body of table 139.</param>
    /// <param name="textEncoding">The label encoding, or null to choose it from the label bytes.</param>
    public static GridPlaneLabelRow Decode(ReadOnlySpan<byte> body, Encoding? textEncoding = null) =>
        Decode(body, textEncoding, null);

    /// <summary>Decodes the grid plane label from the body of the given row, using the file's text encoding.</summary>
    public static GridPlaneLabelRow Decode(TableRow row)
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

    internal static GridPlaneExtensions ReadExtensions(TableRow row) =>
        new(ReadExtension(row, 40), ReadExtension(row, 48), ReadExtension(row, 56), ReadExtension(row, 64));

    private static double ReadExtension(TableRow row, int offset)
    {
        double value = Bytes.F64(row.Body.Span, offset);
        if (!double.IsFinite(value))
            throw FormatError.At("grid plane extension must be finite", row.Offset + 1 + offset);
        return value;
    }

    private static GridPlaneLabelRow Decode(ReadOnlySpan<byte> body, Encoding? textEncoding, int? codePage)
    {
        if (body.Length < ExpectedRowSize)
            throw new ArgumentException("The row body is too short for a grid plane label.", nameof(body));

        return new GridPlaneLabelRow(Bytes.I32(body, 0), Bytes.Text(body, LabelOffset, LabelWidth, textEncoding, codePage));
    }
}
