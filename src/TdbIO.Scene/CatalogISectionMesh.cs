using IOScene;

namespace TdbIO.Scene;

internal static class CatalogISectionMesh
{
    internal static SceneGeometry? Create(int id, ModelPart part, ModelPoint start, ModelPoint end, ProfileCatalogISection section)
    {
        if (part is not { Type: 2, Subtype: 0, ISectionPlacement: { } placement, LocalFrame: { } frame })
            return null;

        const double metres = 0.001;
        var origin = new Vector3d(start.X * metres, start.Y * metres, start.Z * metres);
        var finish = new Vector3d(end.X * metres, end.Y * metres, end.Z * metres);
        var direction = finish - origin;
        if (!(direction.Length >= 1e-6)) return null;

        Vector3d axis = direction.Normalized();
        var storedAxis = Convert(frame.Axes.FirstDirection).Normalized();
        var savedY = Convert(frame.Axes.SecondDirection).Normalized();
        const double directionTolerance = 1e-8;
        if (!(Vector3d.Dot(axis, storedAxis) >= 1 - directionTolerance) ||
            !(Math.Abs(Vector3d.Dot(axis, savedY)) <= directionTolerance))
            return null;

        Vector3d widthAxis = Vector3d.Cross(axis, savedY).Normalized();
        Vector3d heightAxis = Vector3d.Cross(axis, widthAxis);
        Vector3d centerShift = widthAxis * (placement.WidthFactor * section.Width * metres)
            - heightAxis * (placement.HeightFactor * section.Height * metres);
        origin += centerShift;
        finish += centerShift;
        Vector2d[] contour = Outline(section);
        Vector3d[] front = contour.Select(point => At(finish, point)).ToArray();
        Vector3d[] back = contour.Select(point => At(origin, point)).ToArray();
        return ExtrusionMesh.Create(id, front, back, axis);

        Vector3d At(Vector3d basePoint, Vector2d point) =>
            basePoint + widthAxis * (point.X * metres) + heightAxis * (point.Y * metres);
    }

    private static Vector2d[] Outline(ProfileCatalogISection section)
    {
        double w = section.Width / 2;
        double h = section.Height / 2;
        double inner = h - section.FlangeThickness;
        double web = section.WebThickness / 2;
        double radius = section.RootRadius;
        double u = web + radius;
        double v = inner - radius;

        var points = new List<Vector2d> { new(-w, -h), new(w, -h), new(w, -inner) };
        AddRoot(u, -v, 0, -1);
        AddRoot(u, v, -1, 0);
        points.AddRange([new(w, inner), new(w, h), new(-w, h), new(-w, inner)]);
        AddRoot(-u, v, 0, 1);
        AddRoot(-u, -v, 1, 0);
        points.Add(new(-w, -inner));
        return points.ToArray();

        void AddRoot(double x, double y, int dx, int dy)
        {
            points.Add(new(x + radius * dx, y + radius * dy));
            if (radius == 0) return;

            const int steps = 18;
            for (int step = 1; step < steps; step++)
            {
                var (sin, cos) = Math.SinCos(step * (Math.PI / 2) / steps);
                points.Add(new(x + radius * (dx * cos + dy * sin), y + radius * (dy * cos - dx * sin)));
            }
            points.Add(new(x + radius * dy, y - radius * dx));
        }
    }

    private static Vector3d Convert(ModelVector3D value) => new(value.X, value.Y, value.Z);
}
