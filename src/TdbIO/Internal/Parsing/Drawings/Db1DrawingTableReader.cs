using System.Globalization;

namespace TdbIO.Internal;

internal static class Db1DrawingTableReader
{
    internal static IReadOnlyList<DrawingRow> Read(IReadOnlyList<TableSection> sections)
    {
        var tables = sections.Where(s => s.Key == DrawingRow.TableKey).ToList();
        var section = tables.Find(s => s.RowSize == DrawingRow.ExpectedRowSize);
        if (section is null && tables.Find(s => s.Rows.Count > 0) is { } other)
        {
            string problem = string.Create(CultureInfo.InvariantCulture,
                $"the drawing table has rows of {other.RowSize} bytes, not {DrawingRow.ExpectedRowSize}");
            throw FormatError.At(problem, other.Offset);
        }
        return section?.Rows.Where(r => !r.IsDeleted).Select(r => r.AsDrawing()).ToArray() ?? [];
    }
}
