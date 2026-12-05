using IOScene;

namespace TdbIO.Scene;

internal static class RectangularPolybeamMesh
{
    private const double Metres = SectionExtrusionFrame.MetresPerMillimetre;

    internal static SceneGeometry? Create(int id, ModelPart part)
    {
        if (part.ResolveRectangularPolybeamGeometry() is not { } geometry)
            return null;

        return Sweep(id, geometry) ?? (geometry.HasEndFitting &&
            part.ResolveRectangularPolybeamGeometry(applyFittings: false) is { } stock ? Sweep(id, stock) : null);
    }

    private static SceneGeometry? Sweep(int id, ModelRectangularPolybeamGeometry geometry)
    {
        const double sagitta = 0.0005;
        var inside = geometry.InnerBoundary;
        var outside = geometry.OuterBoundary;
        double outerRadius = outside.Radius * Metres;
        double maxStep = Math.Min(Math.PI / 36, 4 * Math.Asin(Math.Sqrt(Math.Min(1, sagitta / (2 * outerRadius)))));
        double steps = Math.Ceiling(Math.Max(inside.SweepRadians, outside.SweepRadians) / maxStep);
        if (!(steps is >= 1 and <= 1024))
            return null;

        var up = new Vector3d(0, 0, 1);
        var radial = Vector(geometry.ReferenceRadial);
        var tangent = Vector3d.Cross(up, radial);
        var center = Vector(geometry.BottomCenter) * Metres;
        var rise = up * (geometry.Height * Metres);
        int count = (int)steps + 1;
        var lower = new Vector3d[2 * count];
        for (int i = 0; i < count; i++)
        {
            double fraction = (double)i / (count - 1);
            lower[i] = Point(outside, fraction);
            lower[lower.Length - 1 - i] = Point(inside, fraction);
        }
        var upper = lower.Select(point => point + rise).ToArray();
        return ExtrusionMesh.Create(id, upper, lower, up);

        Vector3d Point(ModelPolybeamBoundaryArc arc, double fraction)
        {
            var (sin, cos) = Math.SinCos(arc.StartAngleRadians + arc.SweepRadians * fraction);
            return center + (radial * cos + tangent * sin) * (arc.Radius * Metres);
        }
    }

    private static Vector3d Vector(ModelVector3D point) => new(point.X, point.Y, point.Z);
}
