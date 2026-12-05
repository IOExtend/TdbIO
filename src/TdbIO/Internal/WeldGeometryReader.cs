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
        IReadOnlyList<ModelWeld> welds, ILookup<int, TableRow> directions)
    {
        if (welds.Count == 0) return;

        var relations = sections.Where(section => section.Key == RelationRow.TableKey &&
                section.RowSize == RelationRow.ExpectedRowSize)
            .SelectMany(section => section.Rows)
            .Where(row => row.IsActive && Bytes.I32(row.Body.Span, 4) is SeamRelationType or ReferenceRelationType)
            .ToLookup(row => Bytes.I32(row.Body.Span, 8));
        if (relations.Count == 0) return;

        var polygons = TableRowIndex.Create(sections, PolygonTableKey, PolygonRowSize);
        var origins = TableRowIndex.Create(sections, CoordsysRow.TableKey, CoordsysRow.ExpectedRowSize);
        foreach (var weld in welds)
        {
            if (!relations.Contains(weld.Id) || TableRowIndex.FindUnique(origins, weld.Id) is not { } origin)
                continue;

            CoordsysRow coords = origin.AsCoordsys();
            if (TableRowIndex.FindUnique(directions, coords.AttrId) is not { } basis)
                continue;

            ReadGeometry(weld, relations[weld.Id], polygons, origin, coords, basis);
        }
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

            if (TableRowIndex.FindUnique(polygons, recordId) is not { } polygon || !seen.Add(recordId))
                continue;

            ReadOnlySpan<byte> body = polygon.Body.Span;
            int seamCode = Bytes.I32(body, 12);
            if (Bytes.I32(body, 4) != 0 || Bytes.I32(body, 8) != 4 || seamCode is not (1 or 2))
                continue;

            if (ReadSegment(polygon, sizeof(double), 3 * sizeof(double)) is { } segment)
                seams.Add(new ModelWeldSeamSegment(recordId, seamCode, segment));
        }

        if (referenceCount == 1 && reference is { } row && IsStraightReference(row.Body.Span))
            weld.ReferenceSegment = ReadSegment(row, CoordinateCapacity * sizeof(double), sizeof(double));
        if (seams.Count > 0)
            weld.SeamSegments = seams.AsReadOnly();

        ModelWeldSegment? ReadSegment(TableRow row, int axisStride, int pointStride)
        {
            WeldFrame placement = frame ??= WeldFrame.Read(origin, coords, basis);
            ModelVector3D start = placement.ToModelPoint(ReadLocalPoint(row, CoordinateOffset, axisStride), row.Offset + 1);
            ModelVector3D end = placement.ToModelPoint(ReadLocalPoint(row, CoordinateOffset + pointStride, axisStride),
                row.Offset + 1);
            return start != end ? new ModelWeldSegment(start, end) : null;
        }
    }

    private static bool IsStraightReference(ReadOnlySpan<byte> body) =>
        Bytes.I32(body, 4) == 0 && Bytes.I32(body, 8) == 2 && Bytes.I32(body, 12) == StraightReferenceFormat;

    private static ModelVector3D ReadLocalPoint(TableRow row, int offset, int axisStride) =>
        new(ReadCoordinate(row, offset), ReadCoordinate(row, offset + axisStride),
            ReadCoordinate(row, offset + 2 * axisStride));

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
