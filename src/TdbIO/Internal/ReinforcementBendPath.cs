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
        if ((bar.HasPlainElbowDefinition || bar.ExactSpacingOffsets.Count > 0) &&
            first == default && last == default && bar.ReferencePath is [var a, var b, var c])
            return CreateElbow(a, b, c, radius);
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

    private static ModelReinforcementPath? CreateRoundEndedU(ModelReinforcement bar, double radius, double halfDiameter)
    {
        if (bar is not { HasRoundEndedUDefinition: true, ReferencePath: [var a, var b, var c, var d], Hooks: [var first, var last] } ||
            first != last || first is not { AngleDegrees: -180, InnerRadius: > 0, StraightLength: > 0 } ||
            UnitSegment(a, b) is not { } legA || UnitSegment(b, c) is not { } web || UnitSegment(c, d) is not { } legB)
            return null;

        if (Math.Abs(Dot(legA.Axis, web.Axis)) > AngleTolerance ||
            Math.Abs(Dot(web.Axis, legB.Axis)) > AngleTolerance ||
            Length(Add(legA.Axis, legB.Axis)) > AngleTolerance)
            return null;

        double hookRadius = first.InnerRadius + halfDiameter;
        if (!(double.IsFinite(hookRadius) && hookRadius > halfDiameter))
            return null;

        var cornerA = Corner(b, legA.Axis, web.Axis, radius);
        var cornerB = Corner(c, web.Axis, legB.Axis, radius);
        if (legA.Length - hookRadius - cornerA.Setback <= LengthTolerance ||
            web.Length - cornerA.Setback - cornerB.Setback <= LengthTolerance ||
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

    private readonly record struct Fillet(ModelVector3D Start, ModelVector3D End, ModelVector3D Center,
        ModelVector3D Normal, double Setback, double Sweep);
}
