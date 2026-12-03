namespace TdbIO.Internal;

internal static class ReinforcementModifierReader
{
    internal static void Link(IReadOnlyList<TableSection> sections, IReadOnlyList<ModelRebarModifier> modifiers,
        ILookup<int, TableRow> geometryPoints, ILookup<int, TableRow> directions)
    {
        if (modifiers.Count == 0) return;
        var endDetails = TableRowIndex.Create(sections, 120, 72);
        var splitters = TableRowIndex.Create(sections, 122, 16);
        var origins = TableRowIndex.Create(sections, CoordsysRow.TableKey, CoordsysRow.ExpectedRowSize);
        const int listOffset = 4;
        foreach (var modifier in modifiers)
        {
            var rows = modifier.Subtype == ModelRebarModifier.EndDetailSubtype ? endDetails : splitters;
            if (TableRowIndex.FindUnique(rows, modifier.Id) is not { } row) continue;

            int pointListId = Bytes.I32(row.Body.Span, listOffset);
            if (pointListId > 0)
            {
                modifier.PointListId = pointListId;
                modifier.StoredPoints = GeometryPointListReader.Read(geometryPoints[pointListId],
                    row.Offset + 1 + listOffset) ?? [];
            }
            if (TableRowIndex.FindUnique(origins, modifier.Id) is not { } origin) continue;
            var coordinates = origin.AsCoordsys();
            if (TableRowIndex.FindUnique(directions, coordinates.AttrId) is not { } basis) continue;

            var frame = ReinforcementPathReader.ReadFrame(coordinates, origin.Offset + 1, basis);
            modifier.StoredFrame = frame;
            if (modifier.StoredPoints is not [var first, var second] ||
                !ReinforcementContourSectionReader.IsStraightVertex(first) ||
                !ReinforcementContourSectionReader.IsStraightVertex(second))
                continue;
            var start = frame.ToModelPoint(first.Position);
            var end = frame.ToModelPoint(second.Position);
            if (new ModelVector3D(end.X - start.X, end.Y - start.Y, end.Z - start.Z).Unit() is not null)
                modifier.ModelLine = Array.AsReadOnly(new[] { start, end });
        }
    }
}
