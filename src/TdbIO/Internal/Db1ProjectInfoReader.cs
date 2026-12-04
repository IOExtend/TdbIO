namespace TdbIO.Internal;

internal static class Db1ProjectInfoReader
{
    private const int TableKey = 34;
    private const int TextWidth = 82;
    private const int ProjectAttributeOwnerId = 7;
    private const int DescriptionNameCode = 0x4238ce83;

    internal static Db1ProjectInfo? Read(ReadOnlySpan<byte> payload, IReadOnlyList<TableSection> sections)
    {
        using var rows = sections.Where(section => section.Key == TableKey && section.RowSize is 1392 or 1536)
            .SelectMany(section => section.Rows).Where(row => row.IsActive).GetEnumerator();
        if (!rows.MoveNext()) return null;
        var row = rows.Current;
        if (rows.MoveNext()) return null;

        return new Db1ProjectInfo(row, Bytes.I32(row.Body.Span, 0),
            ReadText(payload, row, 8), ReadText(payload, row, 90), ReadText(payload, row, 172),
            ReadText(payload, row, 254), ReadText(payload, row, 336), ReadText(payload, row, 418),
            ReadText(payload, row, 500), ReadText(payload, row, 582), ReadText(payload, row, 664),
            ReadText(payload, row, 746), ReadText(payload, row, 828), ReadText(payload, row, 910),
            ReadText(payload, row, 992), ReadText(payload, row, 1113), ReadText(payload, row, 1195),
            ReadText(payload, row, 1277), ReadDescription(sections));
    }

    private static string ReadText(ReadOnlySpan<byte> payload, TableRow row, int offset) =>
        Bytes.Text(payload, row.Offset + 1 + offset, TextWidth, row.TextEncoding, row.Text?.CodePage);

    private static string? ReadDescription(IReadOnlyList<TableSection> sections)
    {
        using var associations = sections
            .Where(section => section.Key == StrAttrRow.TableKey && section.RowSize == StrAttrRow.ExpectedRowSize)
            .SelectMany(section => section.Rows).Where(row => row.IsActive)
            .Select(row => row.AsStrAttr())
            .Where(attr => attr is { FatherId: ProjectAttributeOwnerId, NameId: DescriptionNameCode })
            .GetEnumerator();
        if (!associations.MoveNext()) return null;
        int id = associations.Current.AttrId;
        if (associations.MoveNext()) return null;

        var values = TableRowIndex.Create(sections, StrAttrAttrRow.TableKey, StrAttrAttrRow.ExpectedRowSize);
        return TableRowIndex.FindUnique(values, id) is { } value &&
            value.Body.Span[8..29].StartsWith("ProjectDescription\0"u8) ? value.AsStrAttrAttr().Value : null;
    }
}
