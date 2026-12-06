namespace TdbIO.Internal;

internal static class GridPlaneGeometryReader
{
    private const int GridObjectType = 7;
    private const int GridPlaneRelationType = 7;

    internal static IReadOnlyList<GridPlaneGeometry> Read(IReadOnlyList<TableSection> sections)
    {
        TableRow[] labels = TableRowIndex.ReadActiveRows(sections, GridPlaneLabelRow.TableKey, GridPlaneLabelRow.ExpectedRowSize,
            "grid plane label").ToArray();
        if (labels.Length == 0) return [];

        var origins = TableRowIndex.ReadActiveRows(sections, CoordsysRow.TableKey, CoordsysRow.ExpectedRowSize, "coordinate system")
            .ToLookup(row => Bytes.I32(row.Body.Span, 0));
        var directions = TableRowIndex.ReadActiveRows(sections, CoordsysAxesRow.TableKey, CoordsysAxesRow.ExpectedRowSize,
            "coordinate system directions").ToLookup(row => Bytes.I32(row.Body.Span, CoordsysAxesRow.IdOffset));
        var extents = TableRowIndex.ReadActiveRows(sections, ModelPlaneRow.TableKey, ModelPlaneRow.ExpectedRowSize,
            "grid plane extent").ToLookup(row => Bytes.I32(row.Body.Span, 0));
        var gridOwners = ReadGridOwners(sections);

        var planes = new List<GridPlaneGeometry>(labels.Length);
        foreach (var labelRow in labels)
        {
            GridPlaneLabelRow label = labelRow.AsGridPlaneLabel();
            TableRow origin = ReadSingleGridCoordinateRow(origins[label.Id], labelRow.Offset + 1, "origin");
            CoordsysRow coordinateSystem = origin.AsCoordsys();
            if (!double.IsFinite(coordinateSystem.X) || !double.IsFinite(coordinateSystem.Y) || !double.IsFinite(coordinateSystem.Z))
                throw FormatError.At("grid plane origin must be finite", origin.Offset + 1 + 8);

            CoordsysAxesRow axes = ReadSingleGridCoordinateRow(directions[coordinateSystem.AttrId],
                origin.Offset + 1 + 4, "direction").AsCoordsysAxes();
            double? secondLength = null;
            if (extents.Contains(label.Id))
            {
                var extent = ReadSingleGridCoordinateRow(extents[label.Id], labelRow.Offset + 1, "extent");
                secondLength = ModelPlaneRow.ReadSecondLength(extent);
            }
            planes.Add(new GridPlaneGeometry(label.Id, label.Label, coordinateSystem, axes)
            {
                GridId = gridOwners.GetValueOrDefault(label.Id),
                SecondLength = secondLength,
                Extensions = GridPlaneLabelRow.ReadExtensions(labelRow),
            });
        }
        return planes;
    }

    private static Dictionary<int, int?> ReadGridOwners(IReadOnlyList<TableSection> sections)
    {
        var links = sections.Where(section => section.Key == RelationRow.TableKey &&
                section.RowSize == RelationRow.ExpectedRowSize)
            .SelectMany(section => section.Rows)
            .Where(row => row.IsActive && Bytes.I32(row.Body.Span, 4) == GridPlaneRelationType)
            .Select(row => (Grid: Bytes.I32(row.Body.Span, 8), Plane: Bytes.I32(row.Body.Span, 12)))
            .Distinct().ToArray();
        if (links.Length == 0) return [];

        var gridIds = links.Select(link => link.Grid).ToHashSet();
        var objects = TableRowIndex.Create(sections, ObjectRow.TableKey, ObjectRow.ExpectedRowSize,
            includeId: gridIds.Contains);
        return links.Where(link => TableRowIndex.FindUnique(objects, link.Grid)?.AsObject().Type == GridObjectType)
            .GroupBy(link => link.Plane).Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => (int?)group.First().Grid);
    }

    private static TableRow ReadSingleGridCoordinateRow(IEnumerable<TableRow> rows, long offset, string name)
    {
        using var enumerator = rows.GetEnumerator();
        if (!enumerator.MoveNext()) throw FormatError.At($"grid plane has no coordinate system {name} row", offset);
        TableRow row = enumerator.Current;
        if (enumerator.MoveNext()) throw FormatError.At($"grid plane has ambiguous coordinate system {name} rows", offset);
        return row;
    }
}
