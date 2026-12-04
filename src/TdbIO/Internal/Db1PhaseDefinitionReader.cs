namespace TdbIO.Internal;

internal static class Db1PhaseDefinitionReader
{
    private const int ExpectedRowSize = 992;
    private const int NameOffset = 8;
    private static readonly uint[] Descriptors = [1, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

    internal static IEnumerable<TableRow> ReadRows(IReadOnlyList<TableSection> sections) =>
        sections.Where(section => section.Key is null && section.RowSize == ExpectedRowSize &&
            section.Descriptors.SequenceEqual(Descriptors)).SelectMany(section => section.Rows);

    internal static Db1PhaseDefinition Read(ReadOnlySpan<byte> payload, TableRow row)
    {
        var body = row.Body.Span;
        long nameOffset = row.Offset + 1 + NameOffset;
        int length = body[NameOffset..].IndexOf((byte)0);
        if (length < 0) throw FormatError.At("Phase name has no terminator", nameOffset);
        return new Db1PhaseDefinition(row, Bytes.I32(body, 0), Bytes.I32(body, 4),
            Bytes.Text(payload, nameOffset, length, row.TextEncoding, row.Text?.CodePage));
    }
}
