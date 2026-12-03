namespace TdbIO.Internal;

/// <summary>Reads the linked value blocks of reinforcement paths and distribution inputs.</summary>
internal static class ReinforcementPathReader
{
    internal const int DefinitionTableKey = 53;
    internal const int DefinitionRowSize = 56;
    internal const int AttributeIdOffset = 4;
    internal const int ReferencePathIdOffset = 16;
    internal const int BendRadiiIdOffset = 20;
    internal const int SpacingValuesIdOffset = 24;
    internal const int PlacementPointsIdOffset = 28;
    internal const int DefinitionBarCountOffset = 32;
    internal const int AttributeTableKey = 54;
    internal const int AttributeRowSize = 32;
    internal const int SettingsIdOffset = 4;
    internal const int HooksIdOffset = 24;
    internal const int AttributeTailOffset = 28;
    internal const int SettingsTableKey = 51;
    internal const int SettingsRowSize = 60;
    internal const int SpacingModeOffset = 20;
    internal const int OtherSpacingModeOffset = 24;
    internal const int PointTableKey = 52;
    internal const int PointRowSize = 120;
    internal const int NextBlockIdOffset = 4;
    internal const int ComponentCountOffset = 8;
    internal const int CoordinatesOffset = 24;

    internal static IReadOnlyList<ModelVector3D> Read(int id, long linkOffset, CoordsysRow coordinates, long originOffset,
        TableRow axesRow, ILookup<int, TableRow> blocks)
    {
        var frame = ReadFrame(coordinates, originOffset, axesRow);

        var points = new List<ModelVector3D>();
        foreach (var (point, offset) in ReadPoints(id, linkOffset, blocks))
        {
            ModelVector3D transformed = frame.ToModelPoint(point);
            points.Add(new ModelVector3D(
                Finite(transformed.X, offset), Finite(transformed.Y, offset), Finite(transformed.Z, offset)));
        }
        return points.AsReadOnly();
    }

    internal static ModelReinforcementFrame ReadFrame(CoordsysRow coordinates, long originOffset, TableRow axesRow)
    {
        var origin = new ModelVector3D(
            Finite(coordinates.X, originOffset + 8), Finite(coordinates.Y, originOffset + 16),
            Finite(coordinates.Z, originOffset + 24));
        var (x, y, z) = ReadBasis(axesRow);
        return new ModelReinforcementFrame(origin, x, y, z);
    }

    internal static ModelVector3D TransformVector(TableRow axesRow, ModelVector3D local)
    {
        var (x, y, z) = ReadBasis(axesRow);
        return new ModelVector3D(
            local.X * x.X + local.Y * y.X + local.Z * z.X,
            local.X * x.Y + local.Y * y.Y + local.Z * z.Y,
            local.X * x.Z + local.Y * y.Z + local.Z * z.Z);
    }

    private static (ModelVector3D X, ModelVector3D Y, ModelVector3D Z) ReadBasis(TableRow axesRow)
    {
        CoordsysAxesRow directions = axesRow.AsCoordsysAxes();
        ModelVector3D x = Unit(directions.FirstDirection, axesRow.Offset + 1);
        ModelVector3D y = Unit(directions.SecondDirection, axesRow.Offset + 25);
        ModelVector3D z = Unit(new ModelVector3D(
            x.Y * y.Z - x.Z * y.Y, x.Z * y.X - x.X * y.Z, x.X * y.Y - x.Y * y.X), axesRow.Offset + 1);
        return (x, y, z);
    }

    internal static IReadOnlyList<double> ReadScalarValues(int id, long linkOffset, ILookup<int, TableRow> blocks) =>
        id == 0 ? [] : ReadScalars(id, linkOffset, blocks).Select(component => component.Value).ToList().AsReadOnly();

    internal static IReadOnlyList<double> ReadBendRadii(int id, long linkOffset, ILookup<int, TableRow> blocks)
    {
        if (id == 0) return [];
        var radii = new List<double>();
        foreach (var (value, offset) in ReadScalars(id, linkOffset, blocks))
        {
            if (value < 0) throw FormatError.At("reinforcement bend radius must be nonnegative", offset);
            radii.Add(value);
        }
        return radii.AsReadOnly();
    }

    internal static IReadOnlyList<ReinforcementHook> ReadHooks(int id, long linkOffset, ILookup<int, TableRow> blocks)
    {
        if (id == 0) return [];
        var (row, count) = ReadBlocks(id, linkOffset, blocks).First();
        long offset = row.Offset + 1;
        if (count != 6)
            throw FormatError.At("invalid reinforcement hook block component count", offset + ComponentCountOffset);
        if (Bytes.I32(row.Body.Span, NextBlockIdOffset) != 0)
            throw FormatError.At("unexpected continuation of a reinforcement hook block", offset + NextBlockIdOffset);

        return Array.AsReadOnly(new[]
        {
            ReadHook(CoordinatesOffset),
            ReadHook(CoordinatesOffset + 3 * sizeof(double)),
        });

        ReinforcementHook ReadHook(int at)
        {
            double angle = ReadComponent(row, at);
            double radius = ReadComponent(row, at + sizeof(double));
            double length = ReadComponent(row, at + 2 * sizeof(double));
            if (Math.Abs(angle) > 180) throw FormatError.At("reinforcement hook angle must be between -180 and 180", offset + at);
            if (radius < 0) throw FormatError.At("reinforcement hook radius must be nonnegative", offset + at + sizeof(double));
            if (length < 0) throw FormatError.At("reinforcement hook length must be nonnegative", offset + at + 2 * sizeof(double));
            return new ReinforcementHook(angle, radius, length);
        }
    }

    private static IEnumerable<(double Value, long Offset)> ReadScalars(int id, long linkOffset, ILookup<int, TableRow> blocks)
    {
        foreach (var (row, count) in ReadBlocks(id, linkOffset, blocks))
        {
            for (int i = 0; i < count; i++)
            {
                int at = CoordinatesOffset + i * sizeof(double);
                yield return (ReadComponent(row, at), row.Offset + 1 + at);
            }
        }
    }

    internal static IReadOnlyList<ModelVector3D> ReadPlacementPoints(int id, long linkOffset, ILookup<int, TableRow> blocks) =>
        id == 0 ? [] : ReadPoints(id, linkOffset, blocks).Select(p => p.Point).ToList().AsReadOnly();

    private static IEnumerable<(ModelVector3D Point, long Offset)> ReadPoints(
        int id, long linkOffset, ILookup<int, TableRow> blocks)
    {
        foreach (var (row, count) in ReadBlocks(id, linkOffset, blocks))
        {
            long offset = row.Offset + 1;
            if (count % 3 != 0)
                throw FormatError.At("invalid reinforcement point block component count", offset + ComponentCountOffset);
            for (int axis = 0; axis < count; axis += 3)
            {
                int at = CoordinatesOffset + axis * sizeof(double);
                yield return (new ModelVector3D(ReadComponent(row, at), ReadComponent(row, at + 8),
                    ReadComponent(row, at + 16)), offset + at);
            }
        }
    }

    private static IEnumerable<(TableRow Row, int Count)> ReadBlocks(int id, long linkOffset, ILookup<int, TableRow> blocks)
    {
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
            if (count < 0 || count > (PointRowSize - CoordinatesOffset) / sizeof(double))
                throw FormatError.At("invalid reinforcement block component count", offset + ComponentCountOffset);

            id = Bytes.I32(body, NextBlockIdOffset);
            linkOffset = offset + NextBlockIdOffset;
            yield return (row, count);
        }
    }

    private static double ReadComponent(TableRow row, int offset) =>
        Finite(Bytes.F64(row.Body.Span, offset), row.Offset + 1 + offset);

    private static ModelVector3D Unit(ModelVector3D vector, long offset)
    {
        double length = double.Hypot(double.Hypot(vector.X, vector.Y), vector.Z);
        if (!double.IsFinite(length) || length <= 0)
            throw FormatError.At("reinforcement reference directions must define a basis", offset);
        return new ModelVector3D(vector.X / length, vector.Y / length, vector.Z / length);
    }

    private static double Finite(double value, long offset)
    {
        if (!double.IsFinite(value)) throw FormatError.At("reinforcement block values must be finite", offset);
        return value;
    }
}
