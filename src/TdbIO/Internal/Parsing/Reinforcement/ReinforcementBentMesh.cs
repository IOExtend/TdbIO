using System.Globalization;

namespace TdbIO.Internal;

internal sealed record ReinforcementBentMesh(ModelReinforcementMeshDefinition Definition, ModelVector3D PlaneNormal,
    ModelVector3D Axis)
{
    internal const int TableKey = 81;
    internal const int RowSize = 108;
    internal const int DefinitionLinkOffset = 8;
    private const double Tolerance = 1e-6;

    internal static ReinforcementBentMesh? Read(TableRow row, IReadOnlyDictionary<int, string> strings,
        ModelReinforcementFrame frame, IReadOnlyList<ModelVector3D> placement, IReadOnlyList<ModelVector3D> path)
    {
        ReadOnlySpan<byte> body = row.Body.Span;
        int crossLocation = Bytes.I32(body, 104);
        if (Bytes.I32(body, 64) != 2 || Bytes.I32(body, 68) != 0 || crossLocation is not (0 or 1) ||
            strings.GetValueOrDefault(Bytes.I32(body, 40))?.Split('\t', StringSplitOptions.TrimEntries) is not
                [var longitudinalSize, var crossSize] || crossSize.Length == 0 || longitudinalSize.Length == 0 ||
            strings.GetValueOrDefault(Bytes.I32(body, 44))?.Split('\t', StringSplitOptions.TrimEntries) is not
                [var longitudinalPitch, var crossPitch] ||
            !ReadPitch(crossPitch, out double crossSpacing) || !ReadPitch(longitudinalPitch, out double longitudinalSpacing) ||
            placement is not [var first, var last, var third, var fourth] || third != default || fourth != default ||
            first.X != last.X || first.Y != last.Y || first.Z != 0 || path.Count < 3)
            return null;

        double width = Bytes.F64(body, 48);
        double length = Bytes.F64(body, 56);
        double firstCross = Bytes.F64(body, 72);
        double firstLongitudinal = Bytes.F64(body, 88);
        if (!(double.IsFinite(width) && width > 0 && length > 0 && Math.Abs(Math.Abs(last.Z) - length) <= Tolerance &&
            firstCross >= 0 && firstLongitudinal >= 0 && double.IsFinite(firstLongitudinal)))
            return null;
        foreach (var point in path)
            if (!(Math.Abs(Difference(point, frame.Origin).Dot(frame.AxisZ)) <= Tolerance))
                return null;

        var axis = Scale(frame.AxisZ, Math.Sign(last.Z));
        return new(new(crossSize, longitudinalSize, crossSpacing, longitudinalSpacing, width, length,
            firstCross, firstLongitudinal, crossLocation == 1), frame.AxisZ, axis);
    }

    internal ModelReinforcementMeshGeometry? Resolve(ModelReinforcement bar, ReinforcementCatalog? catalog)
    {
        if (catalog is null || bar is not { Grade: { } grade, StoredPlaneOperationCount: 0, Splices.Count: 0,
                BendRadii: [> 0 and var innerRadius] } ||
            !catalog.TryGetActualDiameter(grade, Definition.CrossSize, out double crossDiameter) ||
            !catalog.TryGetActualDiameter(grade, Definition.LongitudinalSize, out double longitudinalDiameter))
            return null;
        double radius = innerRadius + crossDiameter / 2;
        if (!double.IsFinite(radius) ||
            ReinforcementBendPath.CreatePlainPolyline(bar.ReferencePath, radius) is not { } path)
            return null;

        var segments = new (ModelReinforcementArc? Arc, ModelVector3D Start, ModelVector3D Direction,
            double Length)[path.Vertices.Count - 1];
        double developedLength = 0;
        int nextArc = 0;
        for (int i = 0; i < segments.Length; i++)
        {
            var start = path.Vertices[i];
            if (nextArc < path.Arcs.Count && path.Arcs[nextArc].StartVertexIndex == i)
            {
                var arc = path.Arcs[nextArc++];
                segments[i] = (arc, start, Difference(start, arc.Center), arc.Radius * arc.SweepRadians);
            }
            else
            {
                var delta = Difference(path.Vertices[i + 1], start);
                double segmentLength = Length(delta);
                segments[i] = (null, start, Scale(delta, 1 / segmentLength), segmentLength);
            }
            developedLength += segments[i].Length;
        }

        double firstCross = Definition.FirstCrossBarStation;
        double firstLongitudinal = Definition.FirstLongitudinalBarStation;
        if (Count(Definition.Length, firstCross, Definition.CrossSpacing) is not int crossCount ||
            Count(developedLength, firstLongitudinal, Definition.LongitudinalSpacing) is not int longitudinalCount)
            return null;
        var first = Scale(Axis, firstCross);
        var step = Scale(Axis, Definition.CrossSpacing);
        var last = Scale(Axis, firstCross + (crossCount - 1) * Definition.CrossSpacing);
        var placement = new ModelReinforcementGroupPlacement(crossCount, first, Add(first, step), step, last);
        var crossBars = new ModelReinforcementBarGeometry(grade, Definition.CrossSize, crossDiameter, path, placement);
        double separation = (0.5 * crossDiameter + 0.5 * longitudinalDiameter) * (Definition.CrossBarsBelow ? 1 : -1);
        var longitudinalSpan = Scale(Axis, Definition.Length);
        return new(crossBars, Definition.LongitudinalSize, longitudinalDiameter, longitudinalCount, GetAxis);

        ModelStraightReinforcementAxis GetAxis(int index)
        {
            double remaining = firstLongitudinal + index * Definition.LongitudinalSpacing;
            int i = 0;
            while (i + 1 < segments.Length && remaining > segments[i].Length)
                remaining -= segments[i++].Length;
            var (arc, start, direction, _) = segments[i];
            ModelVector3D tangent;
            if (arc is { } bend)
            {
                var (sin, cos) = Math.SinCos(remaining / bend.Radius);
                var radial = Add(Scale(direction, cos), Scale(bend.Normal.Cross(direction), sin));
                start = Add(bend.Center, radial);
                tangent = Scale(bend.Normal.Cross(radial), 1 / bend.Radius);
            }
            else
            {
                start = Add(start, Scale(direction, remaining));
                tangent = direction;
            }
            start = Add(start, Scale(PlaneNormal.Cross(tangent), separation));
            return new(start, Add(start, longitudinalSpan));
        }
    }

    private static int? Count(double length, double first, double spacing)
    {
        // Stations at the far boundary are omitted. The first station is measured from the near edge.
        double count = Math.Ceiling((length - first - Tolerance) / spacing);
        return count is >= 1 and <= int.MaxValue ? (int)count : null;
    }

    private static bool ReadPitch(string text, out double pitch) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out pitch) &&
        double.IsFinite(pitch) && pitch > 0;

    private static ModelVector3D Difference(ModelVector3D a, ModelVector3D b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    private static ModelVector3D Add(ModelVector3D a, ModelVector3D b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    private static ModelVector3D Scale(ModelVector3D v, double value) => new(v.X * value, v.Y * value, v.Z * value);
    private static double Length(ModelVector3D v) => double.Hypot(double.Hypot(v.X, v.Y), v.Z);
}
