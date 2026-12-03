namespace TdbIO.Internal;

internal static class GeometryPointListReader
{
    internal static IReadOnlyList<GeometryListPoint>? Read(IEnumerable<TableRow> rows, long linkOffset)
    {
        TableRow[] blocks = rows.OrderBy(row => Bytes.I32(row.Body.Span, GeometryPointListRow.BlockIndexOffset)).ToArray();
        if (blocks.Length == 0) return null;

        var points = new List<GeometryListPoint>();
        for (int i = 0; i < blocks.Length; i++)
        {
            TableRow row = blocks[i];
            GeometryPointListRow block = row.AsGeometryPointList();
            if (block.BlockIndex != i)
                throw FormatError.At("geometry point list block indices must be consecutive", row.Offset + 1 + GeometryPointListRow.BlockIndexOffset);

            points.AddRange(block.Points);
            if (!block.HasEndMarker) continue;
            if (i != blocks.Length - 1)
                throw FormatError.At("geometry point list ends before its last block",
                    row.Offset + 1 + GeometryPointListRow.CodeOffset + block.Points.Count * sizeof(int));
            return points.AsReadOnly();
        }
        throw FormatError.At("geometry point list has no end marker", linkOffset);
    }
}
