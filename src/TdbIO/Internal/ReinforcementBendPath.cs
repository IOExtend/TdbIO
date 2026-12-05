namespace TdbIO.Internal;

internal static class ReinforcementBendPath
{
    private const double AngleTolerance = 1e-6;
    private const double LengthTolerance = 1e-6;

    internal static ModelReinforcementPath? Create(ModelReinforcement bar, double diameter)
    {
        if (bar is not { PlaneOperations.Count: 0, BendRadii: [var innerRadius], Hooks: [var first, var last] } ||
            !(double.IsFinite(diameter) && diameter > 0 && innerRadius > 0))
            return null;

        double halfDiameter = diameter / 2;
        double radius = innerRadius + halfDiameter;
        if (!(double.IsFinite(radius) && radius > halfDiameter))
            return null;

        if (bar is { Stirrup: { } stirrup, GroupPlacement: not null })
            return CreateStirrup(stirrup, radius, halfDiameter, first, last);
        if (bar.CoveredElbow is { } elbow)
            return bar.Subtype == 0 || bar.GroupPlacement is not null ? CreateElbow(elbow.Start, elbow.Corner, elbow.End, radius) : null;
        if (bar is { PolylineReferenceNormal: { } planeNormal, GroupPlacement: not null })
            return CreateExactPolyline(bar.ReferencePath, planeNormal, radius, diameter);
        if ((bar.HasPlainBendDefinition || bar.GroupPlacement is not null) && first == default && last == default)
        {
            return bar.ReferencePath switch
            {
                [var a, var b, var c] => CreateElbow(a, b, c, radius),
                [var a, var b, var c, var d] => CreatePlainU(a, b, c, d, radius) ??
                    (bar is { Distribution.SpacingModeCode: ReinforcementDistribution.ByBarCount, Splices.Count: 0,
                        StoredPlaneOperationCount: 0 } ? CreateFilletedPath([a, b, c, d], radius, radius, radius, hookCorners: 0) : null),
                _ => null,
            };
        }
        return CreateRoundEndedU(bar, radius, halfDiameter);
    }

    internal static ModelVector3D OffsetCorner(ModelVector3D point, ModelVector3D a, ModelVector3D b,
        double firstCover, double lastCover)
    {
        double dot = a.Dot(b);
        double divisor = 1 - dot * dot;
        double alongA = (firstCover - lastCover * dot) / divisor;
        double alongB = (lastCover - firstCover * dot) / divisor;
        return new(point.X + a.X * alongA + b.X * alongB,
            point.Y + a.Y * alongA + b.Y * alongB,
            point.Z + a.Z * alongA + b.Z * alongB);
    }

    private static ModelReinforcementPath? CreateElbow(ModelVector3D a, ModelVector3D b, ModelVector3D c, double radius)
    {
        if (UnitSegment(a, b) is not { } incoming || UnitSegment(b, c) is not { } outgoing ||
            Length(Cross(incoming.Axis, outgoing.Axis)) <= AngleTolerance)
            return null;

        var bend = Corner(b, incoming.Axis, outgoing.Axis, radius);
        if (incoming.Length - bend.Setback <= LengthTolerance || outgoing.Length - bend.Setback <= LengthTolerance)
            return null;

        return new ModelReinforcementPath([a, bend.Start, bend.End, c],
            [new(1, bend.Center, bend.Normal, radius, bend.Sweep)]);
    }

    private static ModelReinforcementPath? CreatePlainU(ModelVector3D a, ModelVector3D b, ModelVector3D c,
        ModelVector3D d, double radius)
    {
        if (ReadUBody(a, b, c, d, radius) is not { } body) return null;
        var first = body.FirstBend;
        var last = body.LastBend;
        return new ModelReinforcementPath(
            [a, first.Start, first.End, last.Start, last.End, d],
            [new(1, first.Center, first.Normal, radius, first.Sweep), new(3, last.Center, last.Normal, radius, last.Sweep)]);
    }

    private static ModelReinforcementPath? CreateStirrup(ReinforcementStirrup stirrup, double radius,
        double halfDiameter, ReinforcementHook first, ReinforcementHook last)
    {
        if (stirrup.HookClearance is { } clearance && (Math.Abs(clearance.First - halfDiameter) > 0.0001 ||
            Math.Abs(clearance.Last - halfDiameter) > 0.0001))
            return null;

        var corners = stirrup.Corners;
        double firstRadius = first.InnerRadius + halfDiameter;
        double lastRadius = last.InnerRadius + halfDiameter;
        if (stirrup.Overlap is { } overlap)
        {
            // shortcut: the overlapping profile's clash displacement is confirmed for a 10 mm bar.
            if (halfDiameter != 5 || UnitSegment(overlap.Start, corners[1]) is not { } startLeg ||
                UnitSegment(corners[0], overlap.End) is not { } endLeg)
                return null;

            var startSide = Cross(stirrup.PlaneNormal, startLeg.Axis);
            var endSide = Cross(stirrup.PlaneNormal, endLeg.Axis);
            var end = Add(overlap.End, Scale(stirrup.PlaneNormal, -22));
            var (startTip, startKnee) = Hook135(overlap.Start, startSide, startLeg.Axis, firstRadius, first.StraightLength);
            var (endTip, endKnee) = Hook135(end, endSide, Scale(endLeg.Axis, -1), lastRadius, last.StraightLength);
            return CreateFilletedPath(
                [startTip, startKnee, overlap.Start, corners[1], corners[2], corners[3], corners[0], end, endKnee, endTip],
                radius, firstRadius, lastRadius, hookCorners: 2, overlapPlane: stirrup.PlaneNormal);
        }

        var a = corners[0];
        if (UnitSegment(a, corners[1]) is not { } firstLeg || UnitSegment(corners[3], a) is not { } lastLeg)
            return null;

        // Closed stirrups use adjacent planes with a millimetre of edge clearance.
        var shift = Scale(stirrup.PlaneNormal, -(2 * halfDiameter + 1));
        var lastCorner = Add(a, shift);
        if (first.AngleDegrees == 135)
        {
            var inward = Scale(lastLeg.Axis, -1);
            var (startTip, startKnee) = Hook135(a, inward, firstLeg.Axis, firstRadius, first.StraightLength);
            var (endTip, endKnee) = Hook135(lastCorner, firstLeg.Axis, inward, lastRadius, last.StraightLength);
            return CreateFilletedPath(
                [startTip, startKnee, a, corners[1], corners[2], corners[3], lastCorner, endKnee, endTip],
                radius, firstRadius, lastRadius, hookCorners: 2);
        }
        return CreateFilletedPath([
            Subtract(a, Scale(lastLeg.Axis, firstRadius + first.StraightLength)),
            a, corners[1], corners[2], Add(corners[3], shift), lastCorner,
            Add(lastCorner, Scale(firstLeg.Axis, lastRadius + last.StraightLength)),
        ], radius, firstRadius, lastRadius);
    }

    private static (ModelVector3D Tip, ModelVector3D Knee) Hook135(ModelVector3D joint, ModelVector3D side,
        ModelVector3D tailAxis, double radius, double length)
    {
        // The 45- and 90-degree arcs share a tangent at the knee.
        double diagonal = Math.Sqrt(2);
        var knee = Add(joint, Scale(side, diagonal * radius));
        var tip = Add(knee, Scale(Add(side, tailAxis), (length + (diagonal - 1) * radius) / diagonal));
        return (tip, knee);
    }

    private static ModelReinforcementPath? CreateExactPolyline(IReadOnlyList<ModelVector3D> path,
        ModelVector3D planeNormal, double radius, double diameter)
    {
        var points = path.ToArray();
        if (EndSegmentsOverlap(points))
        {
            var shift = Scale(planeNormal, -(diameter + 1));
            points[^2] = Add(points[^2], shift);
            points[^1] = Add(points[^1], shift);
        }
        return CreateFilletedPath(points, radius, radius, radius, hookCorners: 0);
    }

    internal static ModelReinforcementPath? CreatePlainPolyline(IReadOnlyList<ModelVector3D> path, double radius) =>
        CreateFilletedPath(path.ToArray(), radius, radius, radius, hookCorners: 0);

    internal static ModelReinforcementPath? CreateHookedStirrup(ModelVector3D[] corners,
        ModelVector3D plane, double radius, double hookRadius, double hookLength, bool hasStartHook)
    {
        if (Subtract(corners[1], corners[0]).Unit() is not { } side)
            return null;
        var fromHook = Subtract(corners[^2], corners[^1]);
        if (Subtract(fromHook, Scale(plane, Dot(plane, fromHook))).Unit() is not { } inward)
            return null;
        var (tip, knee) = Hook135(corners[^1], side, inward, hookRadius, hookLength);
        ModelVector3D[] points;
        if (hasStartHook)
        {
            var (startTip, startKnee) = Hook135(corners[0], inward, side, hookRadius, hookLength);
            points = [startTip, startKnee, ..corners, knee, tip];
        }
        else
            points = [..corners, knee, tip];
        return CreateFilletedPath(points, radius, hasStartHook ? hookRadius : radius, hookRadius, hookCorners: 2,
            overlapPlane: plane, hasStartHook: hasStartHook, bothOverlapCorners: true);
    }

    private static bool EndSegmentsOverlap(ModelVector3D[] points)
    {
        if (UnitSegment(points[0], points[1]) is not { } first || UnitSegment(points[^2], points[^1]) is not { } last ||
            Dot(first.Axis, last.Axis) > -1 + AngleTolerance)
            return false;

        var lastStart = Subtract(points[^2], points[0]);
        var lastEnd = Subtract(points[^1], points[0]);
        if (Length(Cross(lastStart, first.Axis)) > 0.0001 || Length(Cross(lastEnd, first.Axis)) > 0.0001)
            return false;

        double start = Math.Max(0, Dot(lastEnd, first.Axis));
        double end = Math.Min(first.Length, Dot(lastStart, first.Axis));
        return end - start > LengthTolerance;
    }

    private static ModelReinforcementPath? CreateFilletedPath(ModelVector3D[] points, double radius,
        double firstRadius, double lastRadius, int hookCorners = 1, ModelVector3D? overlapPlane = null,
        bool hasStartHook = true, bool bothOverlapCorners = false)
    {
        var vertices = new List<ModelVector3D> { points[0] };
        var arcs = new List<ModelReinforcementArc>();
        double previousSetback = 0;
        for (int i = 1; i < points.Length - 1; i++)
        {
            if (UnitSegment(points[i - 1], points[i]) is not { } incoming ||
                UnitSegment(points[i], points[i + 1]) is not { } outgoing ||
                Length(Cross(incoming.Axis, outgoing.Axis)) <= AngleTolerance)
                return null;

            double bendRadius = i <= hookCorners ? firstRadius : i >= points.Length - 1 - hookCorners ? lastRadius : radius;
            Fillet? fillet;
            if (overlapPlane is { } plane && i == points.Length - 4)
                fillet = CornerAtPlaneTransition(points[i], incoming.Axis, outgoing.Axis, plane, bendRadius);
            else if (bothOverlapCorners && overlapPlane is { } hookPlane && i == points.Length - 3)
            {
                if (CornerAtPlaneTransition(points[i], Scale(outgoing.Axis, -1), Scale(incoming.Axis, -1),
                    hookPlane, bendRadius) is not { } reversed)
                    return null;
                fillet = reversed with { Start = reversed.End, End = reversed.Start, Normal = Scale(reversed.Normal, -1) };
            }
            else
                fillet = Corner(points[i], incoming.Axis, outgoing.Axis, bendRadius);
            if (fillet is not { } bend) return null;
            double straight = incoming.Length - previousSetback - bend.Setback;
            bool contiguous = hookCorners == 2 && (hasStartHook && i == 2 || i == points.Length - 2);
            if ((contiguous ? !(Math.Abs(straight) <= LengthTolerance) : !(straight > LengthTolerance)) ||
                !(outgoing.Length - bend.Setback > LengthTolerance))
                return null;

            int startIndex = vertices.Count;
            if (contiguous) startIndex--;
            else vertices.Add(bend.Start);
            arcs.Add(new(startIndex, bend.Center, bend.Normal, bendRadius, bend.Sweep));
            vertices.Add(bend.End);
            previousSetback = bend.Setback;
        }
        vertices.Add(points[^1]);
        return new(vertices.ToArray(), arcs.ToArray());
    }

    private static Fillet? CornerAtPlaneTransition(ModelVector3D vertex, ModelVector3D incoming, ModelVector3D outgoing,
        ModelVector3D plane, double radius)
    {
        // The transition keeps its planar bend setback after the overlapping leg is moved.
        if (Subtract(outgoing, Scale(plane, Dot(plane, outgoing))).Unit() is not { } planar)
            return null;
        double setback = Corner(vertex, incoming, planar, radius).Setback;
        var start = Add(vertex, Scale(incoming, -setback));
        var end = Add(vertex, Scale(outgoing, setback));
        var chord = Subtract(end, start);
        double halfChord = Length(chord) / 2;
        if (!(halfChord > LengthTolerance && halfChord < radius))
            return null;

        var normal = Normalize(Cross(incoming, outgoing));
        var midpoint = Add(start, Scale(chord, 0.5));
        var inward = Cross(normal, Scale(chord, 0.5 / halfChord));
        double ratio = halfChord / radius;
        var center = Add(midpoint, Scale(inward, radius * Math.Sqrt(1 - ratio * ratio)));
        return new(start, end, center, normal, setback, 2 * Math.Asin(ratio));
    }

    private static ModelReinforcementPath? CreateRoundEndedU(ModelReinforcement bar, double radius, double halfDiameter)
    {
        if (bar is not { HasRoundEndedUDefinition: true, ReferencePath: [var a, var b, var c, var d], Hooks: [var first, var last] } ||
            first != last || first is not { AngleDegrees: -180, InnerRadius: > 0, StraightLength: > 0 } ||
            ReadUBody(a, b, c, d, radius) is not { } body)
            return null;

        var (legA, web, legB, cornerA, cornerB) = body;

        double hookRadius = first.InnerRadius + halfDiameter;
        if (!(double.IsFinite(hookRadius) && hookRadius > halfDiameter))
            return null;

        if (legA.Length - hookRadius - cornerA.Setback <= LengthTolerance ||
            legB.Length - hookRadius - cornerB.Setback <= LengthTolerance)
            return null;

        // The supported hooks turn outward, away from the other leg of the U.
        ModelVector3D outA = Normalize(Scale(Subtract(web.Axis, Scale(legA.Axis, Dot(web.Axis, legA.Axis))), -1));
        ModelVector3D outB = Normalize(Subtract(web.Axis, Scale(legB.Axis, Dot(web.Axis, legB.Axis))));
        var mainA = Add(a, Scale(legA.Axis, hookRadius));
        var mainB = Add(d, Scale(legB.Axis, -hookRadius));
        var centerA = Add(mainA, Scale(outA, hookRadius));
        var centerB = Add(mainB, Scale(outB, hookRadius));
        var tailA = Add(centerA, Scale(outA, hookRadius));
        var tailB = Add(centerB, Scale(outB, hookRadius));
        var tipA = Add(tailA, Scale(legA.Axis, first.StraightLength));
        var tipB = Add(tailB, Scale(legB.Axis, -last.StraightLength));
        if (UnitSegment(tipA, tailA) is null || UnitSegment(tailB, tipB) is null)
            return null;

        return new ModelReinforcementPath(
            [tipA, tailA, mainA, cornerA.Start, cornerA.End, cornerB.Start, cornerB.End, mainB, tailB, tipB],
            [
                new(1, centerA, Cross(legA.Axis, outA), hookRadius, Math.PI),
                new(3, cornerA.Center, cornerA.Normal, radius, cornerA.Sweep),
                new(5, cornerB.Center, cornerB.Normal, radius, cornerB.Sweep),
                new(7, centerB, Cross(legB.Axis, outB), hookRadius, Math.PI),
            ]);
    }

    private static UBody? ReadUBody(ModelVector3D a, ModelVector3D b, ModelVector3D c, ModelVector3D d, double radius)
    {
        if (UnitSegment(a, b) is not { } first || UnitSegment(b, c) is not { } web || UnitSegment(c, d) is not { } last ||
            Math.Abs(Dot(first.Axis, web.Axis)) > AngleTolerance ||
            Math.Abs(Dot(web.Axis, last.Axis)) > AngleTolerance ||
            Length(Add(first.Axis, last.Axis)) > AngleTolerance)
            return null;

        var firstBend = Corner(b, first.Axis, web.Axis, radius);
        var lastBend = Corner(c, web.Axis, last.Axis, radius);
        if (first.Length - firstBend.Setback <= LengthTolerance ||
            last.Length - lastBend.Setback <= LengthTolerance ||
            web.Length - firstBend.Setback - lastBend.Setback <= LengthTolerance)
            return null;
        return new UBody(first, web, last, firstBend, lastBend);
    }

    private static Fillet Corner(ModelVector3D vertex, ModelVector3D incoming, ModelVector3D outgoing, double radius)
    {
        double cos = Math.Clamp(Dot(incoming, outgoing), -1, 1);
        double setback = radius * Math.Sqrt((1 - cos) / (1 + cos));
        var normal = Normalize(Cross(incoming, outgoing));
        var start = Add(vertex, Scale(incoming, -setback));
        var end = Add(vertex, Scale(outgoing, setback));
        var center = Add(start, Scale(Cross(normal, incoming), radius));
        return new(start, end, center, normal, setback, Math.Acos(cos));
    }

    private static (ModelVector3D Axis, double Length)? UnitSegment(ModelVector3D start, ModelVector3D end)
    {
        var vector = Subtract(end, start);
        double length = Length(vector);
        return double.IsFinite(length) && length > LengthTolerance ? (Scale(vector, 1 / length), length) : null;
    }

    private static ModelVector3D Add(ModelVector3D a, ModelVector3D b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    private static ModelVector3D Subtract(ModelVector3D a, ModelVector3D b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    private static ModelVector3D Scale(ModelVector3D v, double value) => new(v.X * value, v.Y * value, v.Z * value);
    private static ModelVector3D Normalize(ModelVector3D v) => Scale(v, 1 / Length(v));
    private static double Length(ModelVector3D v) => double.Hypot(double.Hypot(v.X, v.Y), v.Z);
    private static double Dot(ModelVector3D a, ModelVector3D b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    private static ModelVector3D Cross(ModelVector3D a, ModelVector3D b) =>
        new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    private readonly record struct UBody((ModelVector3D Axis, double Length) First,
        (ModelVector3D Axis, double Length) Web, (ModelVector3D Axis, double Length) Last,
        Fillet FirstBend, Fillet LastBend);

    private readonly record struct Fillet(ModelVector3D Start, ModelVector3D End, ModelVector3D Center,
        ModelVector3D Normal, double Setback, double Sweep);
}
