using IOScene;

namespace TdbIO.Scene;

internal static class RectangularPolybeamMesh
{
    private const double Metres = SectionExtrusionFrame.MetresPerMillimetre;

    internal static SceneGeometry? Create(int id, ModelPart part)
    {
        if (part is not { PolybeamPath: { Vertices.Count: 2 } path, RectangularSection: { } section,
            PolybeamRectangularPlacement: { } placement })
            return null;

        var up = new Vector3d(0, 0, 1);
        Vector3d start = ToMetres(path.Vertices[0]), end = ToMetres(path.Vertices[1]);
        Vector3d center = ToMetres(path.Arc.Center);
        var radial = new Vector3d(start.X - center.X, start.Y - center.Y, 0).Normalized();
        Vector3d tangent = Vector3d.Cross(up, radial);
        double outer = (path.Arc.Radius + placement.RadialOffset + section.Width / 2) * Metres;
        double inner = (path.Arc.Radius + placement.RadialOffset - section.Width / 2) * Metres;
        if (!(outer > inner && inner > 0) || !double.IsFinite(outer))
            return null;

        var reference = new ArcBounds(0, path.Arc.SweepRadians);
        var innerBounds = reference;
        var outerBounds = reference;
        bool fitted = TryFit(part.PlaneOperations, start, end, center, radial, tangent, inner, outer,
            ref innerBounds, ref outerBounds);
        var mesh = Sweep(innerBounds, outerBounds);
        return mesh ?? (fitted ? Sweep(reference, reference) : null);

        SceneGeometry? Sweep(ArcBounds inside, ArcBounds outside)
        {
            const double sagitta = 0.0005;
            double maxStep = Math.Min(Math.PI / 36, 4 * Math.Asin(Math.Sqrt(Math.Min(1, sagitta / (2 * outer)))));
            double steps = Math.Ceiling(Math.Max(inside.Sweep, outside.Sweep) / maxStep);
            if (!(steps is >= 1 and <= 1024))
                return null;

            int count = (int)steps + 1;
            var lower = new Vector3d[2 * count];
            double bottom = (placement.HeightOffset - section.Height / 2) * Metres;
            double rise = section.Height * Metres;
            var baseCenter = center + up * bottom;
            for (int i = 0; i < count; i++)
            {
                double fraction = (double)i / (count - 1);
                lower[i] = Point(outer, outside.Start + outside.Sweep * fraction);
                lower[lower.Length - 1 - i] = Point(inner, inside.Start + inside.Sweep * fraction);
            }
            Vector3d[] upper = lower.Select(point => point + up * rise).ToArray();
            return ExtrusionMesh.Create(id, upper, lower, up);

            Vector3d Point(double radius, double angle)
            {
                var (sin, cos) = Math.SinCos(angle);
                return baseCenter + (radial * cos + tangent * sin) * radius;
            }
        }
    }

    private static bool TryFit(IReadOnlyList<ModelPlaneOperation> operations, Vector3d start, Vector3d end,
        Vector3d center, Vector3d radial, Vector3d tangent, double inner, double outer,
        ref ArcBounds inside, ref ArcBounds outside)
    {
        const double endpointTolerance = 0.001 * Metres;
        var fitInside = inside;
        var fitOutside = outside;
        bool firstFit = false, lastFit = false;
        foreach (var operation in operations)
        {
            if (!operation.IsFitting || Math.Abs(operation.Normal.Z) > 1e-8)
                continue;

            var normal = new Vector3d(operation.Normal.X, operation.Normal.Y, 0).Normalized();
            Vector3d origin = ToMetres(operation.Origin);
            bool first = Math.Abs(Vector3d.Dot(start - origin, normal)) <= endpointTolerance;
            bool last = Math.Abs(Vector3d.Dot(end - origin, normal)) <= endpointTolerance;
            if (first == last)
                continue;
            if ((first && firstFit) || (last && lastFit))
                return false;

            double phase = Math.Atan2(Vector3d.Dot(tangent, normal), Vector3d.Dot(radial, normal));
            double distance = Vector3d.Dot(origin - center, normal);
            if (!fitInside.TryFit(first, phase, distance / inner) || !fitOutside.TryFit(first, phase, distance / outer))
                return false;
            firstFit |= first;
            lastFit |= last;
        }
        inside = fitInside;
        outside = fitOutside;
        return firstFit || lastFit;
    }

    private record struct ArcBounds(double Start, double End)
    {
        internal readonly double Sweep => End - Start;

        internal bool TryFit(bool first, double phase, double relativeDistance)
        {
            if (!(Math.Abs(relativeDistance) < 1))
                return false;
            double angle = Math.Acos(relativeDistance);
            double anchor = first ? Start : End;
            double a = Math.IEEERemainder(phase + angle - anchor, Math.Tau);
            double b = Math.IEEERemainder(phase - angle - anchor, Math.Tau);
            double fitted = anchor + (Math.Abs(a) < Math.Abs(b) ? a : b);
            double other = anchor + (Math.Abs(a) < Math.Abs(b) ? b : a);
            double min = first ? fitted : Start;
            double max = first ? End : fitted;
            double otherAfterStart = min + ((other - min) % Math.Tau + Math.Tau) % Math.Tau;
            if (!(max > min && max < otherAfterStart) || max - min >= Math.Tau)
                return false;
            this = new(min, max);
            return true;
        }
    }

    private static Vector3d ToMetres(ModelVector3D p) => new Vector3d(p.X, p.Y, p.Z) * Metres;
}
