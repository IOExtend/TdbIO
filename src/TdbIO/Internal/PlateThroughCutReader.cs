namespace TdbIO.Internal;

internal static class PlateThroughCutReader
{
    private const double DepthTolerance = 1e-5;
    private const double ParallelTolerance = 1e-10;

    internal static ModelPlateThroughCutGeometry? Read(ModelPlateGeometry plate, ModelPlateGeometry cutter)
    {
        var origin = plate.PositiveFace[0];
        var normal = plate.Normal;
        var axis = cutter.Normal;
        double lower = Difference(plate.NegativeFace[0], origin).Dot(normal);
        var cross = normal.Cross(axis);
        double tilt = cross.Dot(cross);
        if (!(lower < 0) || !double.IsFinite(lower) || !double.IsFinite(tilt))
            return null;

        var contour = new ModelVector3D[cutter.PositiveFace.Count];
        for (int i = 0; i < contour.Length; i++)
        {
            var positive = cutter.PositiveFace[i];
            var negative = cutter.NegativeFace[i];
            double a = Difference(positive, origin).Dot(normal);
            double b = Difference(negative, origin).Dot(normal);
            double span = b - a;
            if (!double.IsFinite(span) ||
                !(Math.Min(a, b) < lower - DepthTolerance && Math.Max(a, b) > DepthTolerance))
                return null;

            var edge = Difference(negative, positive);
            double fraction = -a / span;
            contour[i] = new(positive.X + edge.X * fraction, positive.Y + edge.Y * fraction,
                positive.Z + edge.Z * fraction);
        }

        ModelVector3D? shift = null;
        if (tilt > ParallelTolerance * ParallelTolerance)
        {
            double travel = lower / axis.Dot(normal);
            if (!double.IsFinite(travel))
                return null;
            shift = new(axis.X * travel - normal.X * lower, axis.Y * travel - normal.Y * lower,
                axis.Z * travel - normal.Z * lower);
        }

        return new(Array.AsReadOnly(contour), shift);
    }

    private static ModelVector3D Difference(ModelVector3D left, ModelVector3D right) =>
        new(left.X - right.X, left.Y - right.Y, left.Z - right.Z);
}
