namespace TdbIO.Internal;

internal static class WeldSegmentReader
{
    private const int SegmentRelationType = 40003;
    private const int PolygonTableKey = 43;
    private const int PolygonRowSize = 256;
    private const int StraightSegmentFormat = 773;
    private const int CoordinateCapacity = 10;
    private const int CoordinateOffset = 16;

    internal static void Link(IReadOnlyList<TableSection> sections,
        IReadOnlyList<ModelWeld> welds, ILookup<int, TableRow> directions)
    {
        if (welds.Count == 0) return;

        var relations = sections.Where(section => section.Key == RelationRow.TableKey &&
                section.RowSize == RelationRow.ExpectedRowSize)
            .SelectMany(section => section.Rows)
            .Where(row => row.IsActive && Bytes.I32(row.Body.Span, 4) == SegmentRelationType)
            .ToLookup(row => Bytes.I32(row.Body.Span, 8));
        if (relations.Count == 0) return;

        var polygons = TableRowIndex.Create(sections, PolygonTableKey, PolygonRowSize);
        var origins = TableRowIndex.Create(sections, CoordsysRow.TableKey, CoordsysRow.ExpectedRowSize);
        foreach (var weld in welds)
        {
            if (TableRowIndex.FindUnique(relations, weld.Id) is not { } relation ||
                TableRowIndex.FindUnique(polygons, Bytes.I32(relation.Body.Span, 12)) is not { } polygon ||
                TableRowIndex.FindUnique(origins, weld.Id) is not { } origin)
                continue;

            CoordsysRow coords = origin.AsCoordsys();
            if (TableRowIndex.FindUnique(directions, coords.AttrId) is { } basis)
                weld.ReferenceSegment = Read(polygon, origin, coords, basis);
        }
    }

    private static ModelWeldSegment? Read(TableRow polygon, TableRow origin, CoordsysRow coords, TableRow basis)
    {
        ReadOnlySpan<byte> body = polygon.Body.Span;
        if (Bytes.I32(body, 4) != 0 || Bytes.I32(body, 8) != 2 || Bytes.I32(body, 12) != StraightSegmentFormat)
            return null;

        CoordsysAxesRow axes = basis.AsCoordsysAxes();
        if (axes.FirstDirection.Unit() is not { } x || axes.SecondDirection.Unit() is not { } y ||
            x.Cross(y).Unit() is not { } z)
            throw FormatError.At("weld coordinate system must define a basis", basis.Offset + 1);

        long originOffset = origin.Offset + 1;
        double ox = RequireFinite(coords.X, originOffset + 8);
        double oy = RequireFinite(coords.Y, originOffset + 16);
        double oz = RequireFinite(coords.Z, originOffset + 24);

        ModelVector3D start = ToModelPoint(ReadLocalPoint(polygon, 0));
        ModelVector3D end = ToModelPoint(ReadLocalPoint(polygon, 1));
        return start != end ? new ModelWeldSegment(start, end) : null;

        ModelVector3D ToModelPoint(ModelVector3D point) => new(
            RequireFinite(ox + point.X * x.X + point.Y * y.X + point.Z * z.X, polygon.Offset + 1),
            RequireFinite(oy + point.X * x.Y + point.Y * y.Y + point.Z * z.Y, polygon.Offset + 1),
            RequireFinite(oz + point.X * x.Z + point.Y * y.Z + point.Z * z.Z, polygon.Offset + 1));
    }

    private static ModelVector3D ReadLocalPoint(TableRow row, int index)
    {
        int xOffset = CoordinateOffset + index * sizeof(double);
        const int axisSize = CoordinateCapacity * sizeof(double);
        return new(ReadCoordinate(row, xOffset), ReadCoordinate(row, xOffset + axisSize),
            ReadCoordinate(row, xOffset + 2 * axisSize));
    }

    private static double ReadCoordinate(TableRow row, int offset) =>
        RequireFinite(Bytes.F64(row.Body.Span, offset), row.Offset + 1 + offset);

    private static double RequireFinite(double value, long offset) =>
        double.IsFinite(value) ? value : throw FormatError.At("weld coordinates must be finite", offset);
}
