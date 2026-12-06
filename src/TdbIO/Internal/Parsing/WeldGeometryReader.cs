namespace TdbIO.Internal;

internal static class WeldGeometryReader
{
    private const int SeamRelationType = 40001;
    private const int ReferenceRelationType = 40003;
    private const int PolygonTableKey = 43;
    private const int PolygonRowSize = 256;
    private const int StraightReferenceFormat = 773;
    private const int CoordinateCapacity = 10;
    private const int CoordinateOffset = 16;

    internal static void Link(IReadOnlyList<TableSection> sections,
        IReadOnlyList<ModelWeld> welds, ModelCoordinateRows coordinateRows)
    {
        if (welds.Count == 0) return;

        var relations = sections.Where(section => section.Key == RelationRow.TableKey &&
                section.RowSize == RelationRow.ExpectedRowSize)
            .SelectMany(section => section.Rows)
            .Where(row => row.IsActive && Bytes.I32(row.Body.Span, 4) is SeamRelationType or ReferenceRelationType)
            .ToLookup(row => Bytes.I32(row.Body.Span, 8));

        var polygons = TableRowIndex.Create(sections, PolygonTableKey, PolygonRowSize);
        foreach (var weld in welds)
        {
            bool hasPolygons = relations.Contains(weld.Id);
            if (!hasPolygons && weld is not { Type: 13, Subtype: 0 or 1, ConnectedParts.Count: 2 })
                continue;
            if (TableRowIndex.FindUnique(coordinateRows.Origins, weld.Id) is not { } origin)
                continue;

            CoordsysRow coords = origin.AsCoordsys();
            if (TableRowIndex.FindUnique(coordinateRows.Directions, coords.AttrId) is not { } basis)
                continue;

            if (hasPolygons)
                ReadGeometry(weld, relations[weld.Id], polygons, origin, coords, basis);
            else
                weld.CoordinateSegment = ReadCoordinateSegment(coords, basis);
        }
    }

    private static ModelWeldSegment? ReadCoordinateSegment(CoordsysRow coordinateSystem, TableRow basis)
    {
        double halfLength = coordinateSystem.Length / 2;
        if (!(halfLength > 0 && double.IsFinite(halfLength)))
            return null;

        var body = basis.Body.Span;
        var direction = new ModelVector3D(Bytes.F64(body, 0), Bytes.F64(body, 8), Bytes.F64(body, 16));
        if (direction.Unit() is not { } axis)
            return null;

        var start = At(-halfLength);
        var end = At(halfLength);
        return IsFinite(start) && IsFinite(end) && start != end ? new(start, end) : null;

        ModelVector3D At(double distance) => new(coordinateSystem.X + distance * axis.X,
            coordinateSystem.Y + distance * axis.Y, coordinateSystem.Z + distance * axis.Z);

        static bool IsFinite(ModelVector3D point) =>
            double.IsFinite(point.X) && double.IsFinite(point.Y) && double.IsFinite(point.Z);
    }

    private static void ReadGeometry(ModelWeld weld, IEnumerable<TableRow> relations, ILookup<int, TableRow> polygons,
        TableRow origin, CoordsysRow coords, TableRow basis)
    {
        TableRow? reference = null;
        int referenceCount = 0;
        WeldFrame? frame = null;
        var seen = new HashSet<int>();
        var seams = new List<ModelWeldSeamSegment>();
        foreach (var relation in relations)
        {
            ReadOnlySpan<byte> link = relation.Body.Span;
            int recordId = Bytes.I32(link, 12);
            if (Bytes.I32(link, 4) == ReferenceRelationType)
            {
                referenceCount++;
                reference = TableRowIndex.FindUnique(polygons, recordId);
                continue;
            }

            if (!seen.Add(recordId) || TableRowIndex.FindUnique(polygons, recordId) is not { } polygon)
                continue;

            ReadOnlySpan<byte> body = polygon.Body.Span;
            int seamCode = Bytes.I32(body, 12);
            if (Bytes.I32(body, 4) == 0 && Bytes.I32(body, 8) == 4 && seamCode is 1 or 2 &&
                ReadSegment(polygon, endSlot: 3) is { } segment)
                seams.Add(new ModelWeldSeamSegment(recordId, seamCode, segment));
        }

        if (referenceCount == 1 && reference is { } row && IsStraightReference(row.Body.Span))
            weld.ReferenceSegment = ReadSegment(row, endSlot: 1);
        if (seams.Count > 0)
            weld.SeamSegments = seams.AsReadOnly();
        if (seams.Count == 0 && seen.Count == 1 && seen.Single() is > 0 and var pathId)
        {
            var decoded = TableRowIndex.FindUnique(polygons, pathId) is { } polygon
                ? ReadThreePointSeamPath(polygon)
                : WeldSeamPathReader.Read(polygons[pathId]);
            if (decoded is { } path)
            {
                WeldFrame placement = frame ?? WeldFrame.Read(origin, coords, basis);
                for (int i = 0; i < path.Points.Length; i++)
                    path.Points[i] = placement.ToModelPoint(path.Points[i], path.Offset);
                weld.SeamPath = new(pathId, 1, Array.AsReadOnly(path.Points));
            }
        }

        ModelWeldSegment? ReadSegment(TableRow row, int endSlot)
        {
            WeldFrame placement = frame ??= WeldFrame.Read(origin, coords, basis);
            ModelVector3D start = placement.ToModelPoint(ReadLocalPoint(row, 0), row.Offset + 1);
            ModelVector3D end = placement.ToModelPoint(ReadLocalPoint(row, endSlot), row.Offset + 1);
            return start != end ? new ModelWeldSegment(start, end) : null;
        }
    }

    private static (ModelVector3D[] Points, long Offset)? ReadThreePointSeamPath(TableRow polygon)
    {
        ReadOnlySpan<byte> body = polygon.Body.Span;
        if (Bytes.I32(body, 4) != 0 || Bytes.I32(body, 8) != 7 || Bytes.I32(body, 12) != 1)
            return null;

        var first = ReadLocalPoint(polygon, 0);
        var second = ReadLocalPoint(polygon, 3);
        var last = ReadLocalPoint(polygon, 6);
        return first == second && first == last ? null : ([first, second, last], polygon.Offset + 1);
    }

    private static bool IsStraightReference(ReadOnlySpan<byte> body) =>
        Bytes.I32(body, 4) == 0 && Bytes.I32(body, 8) == 2 && Bytes.I32(body, 12) == StraightReferenceFormat;

    private static ModelVector3D ReadLocalPoint(TableRow row, int slot)
    {
        const int axisStride = CoordinateCapacity * sizeof(double);
        int offset = CoordinateOffset + slot * sizeof(double);
        return new(ReadCoordinate(row, offset), ReadCoordinate(row, offset + axisStride),
            ReadCoordinate(row, offset + 2 * axisStride));
    }

    private static double ReadCoordinate(TableRow row, int offset) =>
        RequireFinite(Bytes.F64(row.Body.Span, offset), row.Offset + 1 + offset);

    private static double RequireFinite(double value, long offset) =>
        double.IsFinite(value) ? value : throw FormatError.At("weld coordinates must be finite", offset);

    private readonly record struct WeldFrame(ModelVector3D Origin, ModelVector3D X, ModelVector3D Y, ModelVector3D Z)
    {
        internal static WeldFrame Read(TableRow origin, CoordsysRow coords, TableRow basis)
        {
            CoordsysAxesRow axes = basis.AsCoordsysAxes();
            if (axes.FirstDirection.Unit() is not { } x || axes.SecondDirection.Unit() is not { } y ||
                x.Cross(y).Unit() is not { } z)
                throw FormatError.At("weld coordinate system must define a basis", basis.Offset + 1);

            long offset = origin.Offset + 1;
            var point = new ModelVector3D(RequireFinite(coords.X, offset + 8), RequireFinite(coords.Y, offset + 16),
                RequireFinite(coords.Z, offset + 24));
            return new WeldFrame(point, x, y, z);
        }

        internal ModelVector3D ToModelPoint(ModelVector3D point, long offset) => new(
            RequireFinite(Origin.X + point.X * X.X + point.Y * Y.X + point.Z * Z.X, offset),
            RequireFinite(Origin.Y + point.X * X.Y + point.Y * Y.Y + point.Z * Z.Y, offset),
            RequireFinite(Origin.Z + point.X * X.Z + point.Y * Y.Z + point.Z * Z.Z, offset));
    }
}
