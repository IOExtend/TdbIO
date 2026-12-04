using TdbIO.Internal;

namespace TdbIO;

public sealed partial class TrimBimDocument
{
    /// <summary>Enumerates the saved world origins and map conversion metadata in cache order.</summary>
    /// <exception cref="InvalidDataException">A coordinate reference or its stored values are malformed.</exception>
    public IEnumerable<TrimBimCoordinateReference> ReadCoordinateReferences()
    {
        long root = FollowOffset(Payload.Span, 0);
        if (ReadTableField(Payload.Span, root, index: 3) is not long field) yield break;
        long vector = FollowOffset(Payload.Span, field);
        uint count = ReadVectorCount(Payload.Span, vector, sizeof(uint));
        for (int index = 0; index < count; index++)
        {
            long table = FollowOffset(Payload.Span, vector + (index + 1L) * sizeof(uint));
            yield return ReadCoordinateReference(table);
        }
    }

    private TrimBimCoordinateReference ReadCoordinateReference(long table)
    {
        var bytes = Payload.Span;
        var worldOrigin = ReadTableField(bytes, table, index: 14, width: 3 * sizeof(double)) is long origin
            ? ReadDoubleVector(bytes, origin) : default;
        var mapOrigin = new ModelVector3D(ReadCoordinateNumber(table, 0), ReadCoordinateNumber(table, 1),
            ReadCoordinateNumber(table, 2));
        double x = ReadCoordinateNumber(table, 3);
        double y = ReadCoordinateNumber(table, 4);
        if (x == 0 && y == 0) x = 1;
        return new TrimBimCoordinateReference(worldOrigin, mapOrigin, x, y, ReadCoordinateNumber(table, 5, 1),
            ReadCoordinateString(table, 6), ReadCoordinateString(table, 7), ReadCoordinateString(table, 8),
            ReadCoordinateString(table, 9), ReadCoordinateString(table, 10), ReadCoordinateString(table, 11),
            ReadCoordinateString(table, 12), ReadCoordinateNumber(table, 13, 1));
    }

    private double ReadCoordinateNumber(long table, int index, double defaultValue = 0)
    {
        var bytes = Payload.Span;
        if (ReadTableField(bytes, table, index, sizeof(double)) is not long field) return defaultValue;
        double value = Bytes.F64(bytes, field);
        if (!double.IsFinite(value)) throw FormatError.At("Non-finite TrimBIM coordinate reference", field);
        return value;
    }

    private string? ReadCoordinateString(long table, int index)
    {
        var bytes = Payload.Span;
        if (ReadTableField(bytes, table, index) is not long field) return null;
        string value = ReadTrimBimString(bytes, FollowOffset(bytes, field));
        return value.Length == 0 ? null : value;
    }
}
