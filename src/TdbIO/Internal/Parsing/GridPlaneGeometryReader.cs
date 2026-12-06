namespace TdbIO.Internal;

internal static class GridPlaneGeometryReader
{
    private const int GridObjectType = 7;
    private const int GridPlaneRelationType = 7;

    internal static IReadOnlyList<GridPlaneGeometry> Read(IReadOnlyList<TableSection> sections)
    {
        var labels = ReadLabels(sections);
        if (labels.Length == 0) return [];

        var (origins, directions) = ReadCoordinates(sections);
        return ReadPlanes(sections, labels, origins, directions);
    }

    internal static IReadOnlyList<RectangularGridGeometry> ReadRectangularGrids(IReadOnlyList<TableSection> sections)
    {
        var definitions = TableRowIndex.ReadActiveRows(sections, GridDefinitionRow.TableKey, GridDefinitionRow.ExpectedRowSize,
            "grid definition").Select(row => row.AsGridDefinition()).ToArray();
        if (definitions.Length == 0) return [];

        var labels = ReadLabels(sections);
        var (origins, directions) = ReadCoordinates(sections);
        var planes = labels.Length == 0 ? [] : ReadPlanes(sections, labels, origins, directions);
        var byGrid = planes.ToLookup(plane => plane.GridId);
        var grids = new List<RectangularGridGeometry>(definitions.Length);
        foreach (var definition in definitions)
        {
            CoordsysRow? coordinateSystem = null;
            CoordsysAxesRow? axes = null;
            if (TableRowIndex.FindUnique(origins, definition.Id) is { } origin)
            {
                var position = ReadOrigin(origin, "grid");
                coordinateSystem = position;
                axes = TableRowIndex.FindUnique(directions, position.AttrId)?.AsCoordsysAxes();
            }
            grids.Add(new RectangularGridGeometry(definition, coordinateSystem, axes,
                Array.AsReadOnly(byGrid[definition.Id].ToArray())));
        }
        return grids;
    }

    private static TableRow[] ReadLabels(IReadOnlyList<TableSection> sections) =>
        TableRowIndex.ReadActiveRows(sections, GridPlaneLabelRow.TableKey, GridPlaneLabelRow.ExpectedRowSize,
            "grid plane label").ToArray();

    private static (ILookup<int, TableRow> Origins, ILookup<int, TableRow> Directions)
        ReadCoordinates(IReadOnlyList<TableSection> sections) =>
        (TableRowIndex.ReadActiveRows(sections, CoordsysRow.TableKey, CoordsysRow.ExpectedRowSize, "coordinate system")
            .ToLookup(row => Bytes.I32(row.Body.Span, 0)),
         TableRowIndex.ReadActiveRows(sections, CoordsysAxesRow.TableKey, CoordsysAxesRow.ExpectedRowSize,
            "coordinate system directions").ToLookup(row => Bytes.I32(row.Body.Span, CoordsysAxesRow.IdOffset)));

    private static IReadOnlyList<GridPlaneGeometry> ReadPlanes(IReadOnlyList<TableSection> sections,
        TableRow[] labels, ILookup<int, TableRow> origins, ILookup<int, TableRow> directions)
    {
        var extents = TableRowIndex.ReadActiveRows(sections, ModelPlaneRow.TableKey, ModelPlaneRow.ExpectedRowSize,
            "grid plane extent").ToLookup(row => Bytes.I32(row.Body.Span, 0));
        var gridOwners = ReadGridOwners(sections);

        var planes = new List<GridPlaneGeometry>(labels.Length);
        foreach (var labelRow in labels)
        {
            GridPlaneLabelRow label = labelRow.AsGridPlaneLabel();
            TableRow origin = ReadSingleGridCoordinateRow(origins[label.Id], labelRow.Offset + 1, "origin");
            var coordinateSystem = ReadOrigin(origin, "grid plane");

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

    private static CoordsysRow ReadOrigin(TableRow row, string name)
    {
        var origin = row.AsCoordsys();
        if (!double.IsFinite(origin.X) || !double.IsFinite(origin.Y) || !double.IsFinite(origin.Z))
            throw FormatError.At($"{name} origin must be finite", row.Offset + 1 + 8);
        return origin;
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
