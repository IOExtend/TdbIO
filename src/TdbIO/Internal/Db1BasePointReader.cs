using System.Text;

namespace TdbIO.Internal;

internal static class Db1BasePointReader
{
    private const int TableKey = 130;
    private const int ExpectedRowSize = 928;

    internal static IReadOnlyList<Db1BasePoint> Read(ReadOnlyMemory<byte> payload, IReadOnlyList<TableSection> sections)
    {
        var points = sections.Where(section => section.Key == TableKey && section.RowSize == ExpectedRowSize)
            .SelectMany(section => section.Rows).Where(row => row.IsActive)
            .Select(row => ReadPoint(payload.Span, row)).ToList();

        if (points.Count > 0 && Db1ProjectInfoReader.FindActiveRow(sections) is { } project &&
            Db1ProjectInfoReader.ReadProjectBasePointGuid(payload.Span, project) is Guid guid)
        {
            int index = points.FindIndex(point => point.Guid == guid);
            if (index >= 0 && index == points.FindLastIndex(point => point.Guid == guid))
                points[index] = points[index] with { IsProjectBasePoint = true };
        }
        return points.AsReadOnly();
    }

    private static Db1BasePoint ReadPoint(ReadOnlySpan<byte> payload, TableRow row)
    {
        long at = row.Offset + 1;
        if (!Guid.TryParseExact(Bytes.Text(payload, at + 4, 39, Encoding.ASCII), "D", out var guid))
            throw FormatError.At("Invalid base point GUID", at + 4);

        var body = row.Body.Span;
        return new Db1BasePoint(row, Bytes.I32(body, 0), guid,
            ReadText(payload, row, 43, 39), ReadText(payload, row, 82, 256), ReadText(payload, row, 338, 256),
            ReadText(payload, row, 594, 256), Bytes.F64(body, 856), Bytes.F64(body, 864), Bytes.F64(body, 872),
            Bytes.F64(body, 880), Bytes.F64(body, 888),
            new ModelVector3D(Bytes.F64(body, 896), Bytes.F64(body, 904), Bytes.F64(body, 912)), Bytes.F64(body, 920));
    }

    private static string ReadText(ReadOnlySpan<byte> payload, TableRow row, int offset, int width) =>
        Bytes.Text(payload, row.Offset + 1 + offset, width, row.TextEncoding, row.Text?.CodePage);
}
