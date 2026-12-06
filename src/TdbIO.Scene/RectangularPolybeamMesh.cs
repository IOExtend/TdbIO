using IOScene;

namespace TdbIO.Scene;

internal static class RectangularPolybeamMesh
{
    private const double Metres = SectionExtrusionFrame.MetresPerMillimetre;

    internal static SceneGeometry? Create(int id, ModelPart part)
    {
        if (part.ResolveRectangularPolybeamGeometry() is { } geometry)
            return Sweep(id, geometry) ?? (geometry.HasEndFitting &&
                part.ResolveRectangularPolybeamGeometry(applyFittings: false) is { } stock ? Sweep(id, stock) : null);

        return part is { RectangularSection: { } section, PolybeamPath: { Vertices.Count: 4, Arc.StartVertexIndex: 1 } path }
            ? SweepBend(id, section, path) : null;
    }

    private static SceneGeometry? Sweep(int id, ModelRectangularPolybeamGeometry geometry)
    {
        var inside = geometry.InnerBoundary;
        var outside = geometry.OuterBoundary;
        double outerRadius = outside.Radius * Metres;
        double maxStep = CircularArcSampling.MaxStep(outerRadius, Math.PI / 36);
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

    private static SceneGeometry? SweepBend(int id, ModelRectangularSection section, ModelPolybeamPath path)
    {
        var arc = path.Arc;
        double radius = arc.Radius * Metres, halfWidth = section.Width * Metres / 2;
        double maxStep = CircularArcSampling.MaxStep(radius + halfWidth, Math.PI / 36);
        double steps = Math.Ceiling(arc.SweepRadians / maxStep);
        if (!(steps is >= 1 and <= 1024) || !(radius > halfWidth))
            return null;

        var center = Vector(arc.Center) * Metres;
        var normal = Vector(arc.Normal);
        var startRadial = (Vector(path.Vertices[1]) * Metres - center).Normalized();
        var endRadial = (Vector(path.Vertices[2]) * Metres - center).Normalized();
        var tangent = Vector3d.Cross(normal, startRadial);
        var halfHeight = normal * (section.Height * Metres / 2);
        int count = (int)steps;
        var lower = new Vector3d[2 * (count + 3)];

        AddStation(0, Vector(path.Vertices[0]) * Metres, startRadial);
        AddStation(1, Vector(path.Vertices[1]) * Metres, startRadial);
        for (int i = 1; i < count; i++)
        {
            var (sin, cos) = Math.SinCos(arc.SweepRadians * i / count);
            var radial = startRadial * cos + tangent * sin;
            AddStation(i + 1, center + radial * radius, radial);
        }
        AddStation(count + 1, Vector(path.Vertices[2]) * Metres, endRadial);
        AddStation(count + 2, Vector(path.Vertices[3]) * Metres, endRadial);
        return ExtrusionMesh.Create(id, lower.Select(point => point + 2 * halfHeight).ToArray(), lower, normal);

        void AddStation(int index, Vector3d point, Vector3d radial)
        {
            lower[index] = point - halfHeight + radial * halfWidth;
            lower[lower.Length - 1 - index] = point - halfHeight - radial * halfWidth;
        }
    }

    private static Vector3d Vector(ModelVector3D point) => new(point.X, point.Y, point.Z);
}
