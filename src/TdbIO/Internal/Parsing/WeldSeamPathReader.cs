namespace TdbIO.Internal;

internal static class WeldSeamPathReader
{
    private const int ValueOffset = 16;
    private const double CoordinateTolerance = 1e-6;

    // Both rows carry the same polygon identifier. Their headers distinguish the two roles.
    internal static (ModelVector3D[] Points, long Offset)? Read(IEnumerable<TableRow> records)
    {
        if (records.Take(3).ToArray() is not [var primary, var continuation])
            return null;
        if (Bytes.I32(primary.Body.Span, 4) == 1)
            (primary, continuation) = (continuation, primary);
        var first = primary.Body.Span;
        var next = continuation.Body.Span;
        if (Bytes.I32(first, 4) != 0 || Bytes.I32(first, 8) != 10 || Bytes.I32(first, 12) != 1 ||
            Bytes.I32(next, 4) != 1 || Bytes.I32(next, 8) is not (3 or 6) || Bytes.I32(next, 12) != 1)
            return null;
        var points = Bytes.I32(next, 8) == 3 ? ReadFivePoints(first, next) : ReadSixPoints(first, next);
        if (points is null || points.Any(point => !double.IsFinite(point.X) ||
            !double.IsFinite(point.Y) || !double.IsFinite(point.Z)) ||
            points.All(point => point == points[0]))
            return null;
        return (points, primary.Offset + 1);
    }

    private static ModelVector3D[]? ReadFivePoints(ReadOnlySpan<byte> first, ReadOnlySpan<byte> next)
    {
        int sharedOffset = ValueOffset + 3 * sizeof(double);
        int sharedLength = 7 * sizeof(double);
        if (!first.Slice(sharedOffset, sharedLength).SequenceEqual(next.Slice(sharedOffset, sharedLength)) ||
            !Match(Value(first, 10), Value(next, 12)) || !Match(Value(first, 20), Value(next, 22)) ||
            !Match(Value(first, 4), 0) || !Match(Value(first, 5), 0) || !Match(Value(first, 8), 0))
            return null;

        // The continuation supplies the final point. Its X coordinate can differ from the start.
        return
        [
            new(Value(first, 0), Value(first, 10), Value(first, 20)),
            new(Value(first, 3), 0, 0),
            new(Value(first, 6), 0, 0),
            new(Value(first, 9), Value(first, 19), Value(first, 29)),
            new(Value(next, 2), Value(next, 12), Value(next, 22)),
        ];
    }

    private static ModelVector3D[]? ReadSixPoints(ReadOnlySpan<byte> first, ReadOnlySpan<byte> next)
    {
        if (!Match(Value(first, 0), Value(next, 5)) || !Match(Value(first, 6), Value(next, 6)) ||
            !Match(Value(first, 9), Value(next, 9)) || !Match(Value(first, 10), Value(next, 15)) ||
            !Match(Value(first, 20), 0) || !Match(Value(first, 29), 0))
            return null;

        var start = new ModelVector3D(Value(first, 0), Value(first, 10), 0);
        return
        [
            start,
            new(Value(first, 3), Value(first, 13), 0),
            new(Value(first, 6), Value(first, 15), 0),
            new(Value(first, 9), Value(first, 18), 0),
            new(Value(next, 2), Value(next, 12), 0),
            start,
        ];
    }

    private static double Value(ReadOnlySpan<byte> body, int index) =>
        Bytes.F64(body, ValueOffset + index * sizeof(double));

    private static bool Match(double first, double second) => Math.Abs(first - second) <= CoordinateTolerance;
}
