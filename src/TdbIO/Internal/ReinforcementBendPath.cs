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

        if (bar is { CoveredStirrup: { } stirrup, GroupPlacement: not null })
            return CreateCoveredStirrup(stirrup, radius, halfDiameter, first, last);
        if ((bar.HasPlainBendDefinition || bar.GroupPlacement is not null) && first == default && last == default)
        {
            return bar.ReferencePath switch
            {
                [var a, var b, var c] => CreateElbow(a, b, c, radius),
                [var a, var b, var c, var d] => CreatePlainU(a, b, c, d, radius),
                _ => null,
            };
        }
        return CreateRoundEndedU(bar, radius, halfDiameter);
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

    private static ModelReinforcementPath? CreateCoveredStirrup(ReinforcementCoveredStirrup stirrup, double radius,
        double halfDiameter, ReinforcementHook first, ReinforcementHook last)
    {
        if (Math.Abs(stirrup.FirstHookClearance - halfDiameter) > 0.0001 ||
            Math.Abs(stirrup.LastHookClearance - halfDiameter) > 0.0001)
            return null;

        var corners = stirrup.Corners;
        var a = corners[0];
        if (UnitSegment(a, corners[1]) is not { } firstLeg || UnitSegment(corners[3], a) is not { } lastLeg)
            return null;

        double firstRadius = first.InnerRadius + halfDiameter;
        double lastRadius = last.InnerRadius + halfDiameter;
        // The overlapping 90-degree hooks use adjacent planes with a millimetre of edge clearance.
        var shift = Scale(stirrup.PlaneNormal, -(2 * halfDiameter + 1));
        var lastCorner = Add(a, shift);
        ModelVector3D[] points =
        [
            Subtract(a, Scale(lastLeg.Axis, firstRadius + first.StraightLength)),
            a, corners[1], corners[2], Add(corners[3], shift), lastCorner,
            Add(lastCorner, Scale(firstLeg.Axis, lastRadius + last.StraightLength)),
        ];

        var vertices = new List<ModelVector3D> { points[0] };
        var arcs = new List<ModelReinforcementArc>();
        double previousSetback = 0;
        for (int i = 1; i < points.Length - 1; i++)
        {
            if (UnitSegment(points[i - 1], points[i]) is not { } incoming ||
                UnitSegment(points[i], points[i + 1]) is not { } outgoing ||
                Length(Cross(incoming.Axis, outgoing.Axis)) <= AngleTolerance)
                return null;

            double bendRadius = i == 1 ? firstRadius : i == points.Length - 2 ? lastRadius : radius;
            var bend = Corner(points[i], incoming.Axis, outgoing.Axis, bendRadius);
            if (!(incoming.Length - previousSetback - bend.Setback > LengthTolerance) ||
                !(outgoing.Length - bend.Setback > LengthTolerance))
                return null;

            arcs.Add(new(vertices.Count, bend.Center, bend.Normal, bendRadius, bend.Sweep));
            vertices.Add(bend.Start);
            vertices.Add(bend.End);
            previousSetback = bend.Setback;
        }
        vertices.Add(points[^1]);
        return new(vertices.ToArray(), arcs.ToArray());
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
