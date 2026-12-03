namespace TdbIO.Internal;

/// <summary>Reads the linked point blocks of a reinforcement reference path.</summary>
internal static class ReinforcementPathReader
{
    internal const int DefinitionTableKey = 53;
    internal const int DefinitionRowSize = 56;
    internal const int ReferencePathIdOffset = 16;
    internal const int PointTableKey = 52;
    internal const int PointRowSize = 120;
    internal const int NextBlockIdOffset = 4;
    internal const int ComponentCountOffset = 8;
    internal const int CoordinatesOffset = 24;

    internal static IReadOnlyList<ModelVector3D> Read(int id, long linkOffset, CoordsysRow coordinates, long originOffset,
        TableRow axesRow, ILookup<int, TableRow> blocks)
    {
        var origin = new ModelVector3D(
            Finite(coordinates.X, originOffset + 8), Finite(coordinates.Y, originOffset + 16),
            Finite(coordinates.Z, originOffset + 24));
        CoordsysAxesRow directions = axesRow.AsCoordsysAxes();
        ModelVector3D x = Unit(directions.FirstDirection, axesRow.Offset + 1);
        ModelVector3D y = Unit(directions.SecondDirection, axesRow.Offset + 25);
        ModelVector3D z = Unit(new ModelVector3D(
            x.Y * y.Z - x.Z * y.Y, x.Z * y.X - x.X * y.Z, x.X * y.Y - x.Y * y.X), axesRow.Offset + 1);

        var points = new List<ModelVector3D>();
        var seen = new HashSet<int>();
        while (id != 0)
        {
            if (!seen.Add(id)) throw FormatError.At("cycle in reinforcement point blocks", linkOffset);
            using var matches = blocks[id].GetEnumerator();
            if (!matches.MoveNext()) throw FormatError.At("missing reinforcement point block", linkOffset);
            TableRow row = matches.Current;
            if (matches.MoveNext()) throw FormatError.At("ambiguous reinforcement point block", linkOffset);
            ReadOnlySpan<byte> body = row.Body.Span;
            long offset = row.Offset + 1;
            int count = Bytes.I32(body, ComponentCountOffset);
            if (count < 0 || count > (PointRowSize - CoordinatesOffset) / sizeof(double) || count % 3 != 0)
                throw FormatError.At("invalid reinforcement point block component count", offset + ComponentCountOffset);

            for (int axis = 0; axis < count; axis += 3)
            {
                int at = CoordinatesOffset + axis * sizeof(double);
                double px = Finite(Bytes.F64(body, at), offset + at);
                double py = Finite(Bytes.F64(body, at + 8), offset + at + 8);
                double pz = Finite(Bytes.F64(body, at + 16), offset + at + 16);
                points.Add(new ModelVector3D(
                    Finite(origin.X + px * x.X + py * y.X + pz * z.X, offset + at),
                    Finite(origin.Y + px * x.Y + py * y.Y + pz * z.Y, offset + at),
                    Finite(origin.Z + px * x.Z + py * y.Z + pz * z.Z, offset + at)));
            }
            id = Bytes.I32(body, NextBlockIdOffset);
            linkOffset = offset + NextBlockIdOffset;
        }

        return points.AsReadOnly();
    }

    private static ModelVector3D Unit(ModelVector3D vector, long offset)
    {
        double length = double.Hypot(double.Hypot(vector.X, vector.Y), vector.Z);
        if (!double.IsFinite(length) || length <= 0)
            throw FormatError.At("reinforcement reference directions must define a basis", offset);
        return new ModelVector3D(vector.X / length, vector.Y / length, vector.Z / length);
    }

    private static double Finite(double value, long offset)
    {
        if (!double.IsFinite(value)) throw FormatError.At("reinforcement reference coordinates must be finite", offset);
        return value;
    }
}
