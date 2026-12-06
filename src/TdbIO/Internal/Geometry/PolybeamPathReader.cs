namespace TdbIO.Internal;

internal static class PolybeamPathReader
{
    // The K13 second point anchors the middle K36 point. The saved coordinates can differ by submicron rounding.
    private const double AnchorTolerance = 0.001;
    private const double AngularTolerance = 1e-12;

    internal static ModelPolybeamPath? Read(ObjectRow part, ModelPoint? start, ModelPoint? end, ModelPartGeometry? geometry)
    {
        if (part is not { Type: 2 or 11, Subtype: 2 } || start is not { } first || end is not { } second ||
            geometry is not { Root.KindCode: 3, Points: [{ Code: 0, Parameters: (0, 0, 0, 0) } firstVertex,
                var middle, { Code: 0, Parameters: (0, 0, 0, 0) } last] })
            return null;

        var origin = new ModelVector3D(first.X, first.Y, first.Z);
        var secondAnchor = new ModelVector3D(second.X, second.Y, second.Z);
        ModelVector3D a = firstVertex.Position;
        if (Length(a) > AnchorTolerance ||
            Length(Subtract(Add(origin, middle.Position), secondAnchor)) > AnchorTolerance ||
            !IsFinite(origin) || !IsFinite(secondAnchor) || !IsFinite(Add(origin, last.Position)))
            return null;

        origin = Add(origin, a);
        ModelVector3D b = Subtract(middle.Position, a);
        ModelVector3D c = Subtract(last.Position, a);
        return middle switch
        {
            { Code: 20, Parameters: (var radius and > 0, var secondRadius, 0, 0) }
                when secondRadius == 0 || secondRadius == radius => ReadRound(origin, b, c, radius),
            { Code: 40, Parameters: (0, 0, 0, 0) } => ReadThreePointArc(origin, b, c),
            _ => null,
        };
    }

    private static ModelPolybeamPath? ReadRound(ModelVector3D origin, ModelVector3D b, ModelVector3D c, double radius)
    {
        ModelVector3D next = Subtract(c, b);
        double firstLength = Length(b), nextLength = Length(next);
        if (!(firstLength > 0 && nextLength > 0) || !double.IsFinite(firstLength) || !double.IsFinite(nextLength))
            return null;
        ModelVector3D incoming = Scale(b, 1 / firstLength), outgoing = Scale(next, 1 / nextLength);
        ModelVector3D cross = Cross(incoming, outgoing);
        double sine = Length(cross);
        if (!(sine > AngularTolerance))
            return null;

        double sweep = Math.Atan2(sine, Dot(incoming, outgoing));
        double trim = radius * Math.Tan(sweep / 2);
        if (!(trim > 0 && trim < firstLength && trim < nextLength))
            return null;

        ModelVector3D normal = Scale(cross, 1 / sine);
        ModelVector3D start = Subtract(b, Scale(incoming, trim));
        ModelVector3D end = Add(b, Scale(outgoing, trim));
        ModelVector3D center = Add(Add(origin, start), Scale(Cross(normal, incoming), radius));
        return IsFinite(center)
            ? new([origin, Add(origin, start), Add(origin, end), Add(origin, c)], new(1, center, normal, radius, sweep))
            : null;
    }

    private static ModelPolybeamPath? ReadThreePointArc(ModelVector3D origin, ModelVector3D b, ModelVector3D c)
    {
        double firstLength = Length(b), chord = Length(c);
        if (!(firstLength > 0 && chord > 0) || !double.IsFinite(firstLength) || !double.IsFinite(chord))
            return null;
        ModelVector3D x = Scale(c, 1 / chord);
        ModelVector3D cross = Cross(Scale(b, 1 / firstLength), x);
        double sine = Length(cross);
        if (!(sine > AngularTolerance))
            return null;

        ModelVector3D normal = Scale(cross, 1 / sine);
        ModelVector3D y = Cross(normal, x);
        double along = Dot(b, x), height = Dot(b, y);
        double offset = (firstLength * firstLength - chord * along) / (2 * height);
        ModelVector3D center = Add(Add(origin, Scale(x, chord / 2)), Scale(y, offset));
        double radius = double.Hypot(chord / 2, offset);
        double sweep = 2 * Math.Atan2(chord / 2, offset);
        return IsFinite(center) && double.IsFinite(radius)
            ? new([origin, Add(origin, c)], new(0, center, normal, radius, sweep))
            : null;
    }

    private static ModelVector3D Add(ModelVector3D a, ModelVector3D b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    private static ModelVector3D Subtract(ModelVector3D a, ModelVector3D b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    private static ModelVector3D Scale(ModelVector3D v, double scale) => new(v.X * scale, v.Y * scale, v.Z * scale);
    private static ModelVector3D Cross(ModelVector3D a, ModelVector3D b) =>
        new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    private static double Dot(ModelVector3D a, ModelVector3D b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    private static double Length(ModelVector3D v) => double.Hypot(double.Hypot(v.X, v.Y), v.Z);
    private static bool IsFinite(ModelVector3D v) => double.IsFinite(v.X) && double.IsFinite(v.Y) && double.IsFinite(v.Z);
}
