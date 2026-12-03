using IOScene;

namespace TdbIO.Scene;

internal static class RoundReinforcementMesh
{
    private const int Segments = RoundSectionMesh.Segments;
    private const double Metres = SectionExtrusionFrame.MetresPerMillimetre;
    private const double CircularBarSagitta = 0.0005;

    internal static SceneGeometry Create(int id, ModelReinforcementPath path, double diameter)
    {
        double radius = diameter * (Metres / 2);
        Vector3d plane = Vector(path.Arcs[0].Normal);
        var firstArc = path.Arcs[0];
        var lastArc = path.Arcs[^1];
        Vector3d startTangent = firstArc.StartVertexIndex == 0
            ? Tangent(firstArc, path.Vertices[0])
            : (Point(path.Vertices[1]) - Point(path.Vertices[0])).Normalized();
        Vector3d endTangent = lastArc.StartVertexIndex == path.Vertices.Count - 2
            ? Tangent(lastArc, path.Vertices[^1])
            : (Point(path.Vertices[^1]) - Point(path.Vertices[^2])).Normalized();
        var vertices = new List<Vector3d>();
        var normals = new List<Vector3d>();
        var indices = new List<int>();
        Vector3d? previousSide = null;

        AddStation(Point(path.Vertices[0]), startTangent);
        int previousEnd = 0;
        foreach (var arc in path.Arcs)
        {
            Vector3d center = Point(arc.Center);
            Vector3d normal = Vector(arc.Normal);
            Vector3d start = Point(path.Vertices[arc.StartVertexIndex]);
            Vector3d end = Point(path.Vertices[arc.StartVertexIndex + 1]);
            Vector3d radial = (start - center).Normalized();
            Vector3d along = Vector3d.Cross(normal, radial);
            int subdivisions = path.Vertices.Count == 2
                ? CircularBarSubdivisions(arc, radius)
                : (int)Math.Ceiling(arc.SweepRadians * Segments / Math.Tau);
            if (arc.StartVertexIndex != previousEnd) AddStation(start, along);
            for (int j = 1; j < subdivisions; j++)
            {
                var (sin, cos) = Math.SinCos(j * arc.SweepRadians / subdivisions);
                Vector3d direction = radial * cos + along * sin;
                AddStation(center + direction * (arc.Radius * Metres), Vector3d.Cross(normal, direction));
            }
            AddStation(end, Vector3d.Cross(normal, (end - center).Normalized()));
            previousEnd = arc.StartVertexIndex + 1;
        }
        if (previousEnd != path.Vertices.Count - 1)
            AddStation(Point(path.Vertices[^1]), endTangent);
        int lastRing = vertices.Count - Segments;
        AddCap(0, -startTangent, reverse: true);
        AddCap(lastRing, endTangent, reverse: false);
        return new SceneGeometry
        {
            Id = id,
            Topology = SceneTopology.Triangles,
            Vertices = vertices,
            Normals = normals,
            Indices = indices,
        };

        void AddStation(Vector3d point, Vector3d tangent)
        {
            Vector3d side = Vector3d.Cross(plane, tangent);
            if (previousSide is { } prior && Vector3d.Dot(side, side) < 1e-12)
                side = prior - tangent * Vector3d.Dot(prior, tangent);
            side = side.Normalized();
            if (previousSide is { } last && Vector3d.Dot(side, last) < 0)
                side = -side;
            previousSide = side;
            Vector3d up = Vector3d.Cross(tangent, side).Normalized();
            int offset = vertices.Count;
            for (int i = 0; i < Segments; i++)
            {
                var (sin, cos) = Math.SinCos(i * Math.Tau / Segments);
                Vector3d outward = side * cos + up * sin;
                vertices.Add(point + outward * radius);
                normals.Add(outward);
            }
            if (offset == 0) return;

            int previous = offset - Segments;
            for (int i = 0; i < Segments; i++)
            {
                int next = (i + 1) % Segments;
                indices.Add(previous + i);
                indices.Add(previous + next);
                indices.Add(offset + next);
                indices.Add(previous + i);
                indices.Add(offset + next);
                indices.Add(offset + i);
            }
        }

        void AddCap(int source, Vector3d normal, bool reverse)
        {
            int start = vertices.Count;
            for (int i = 0; i < Segments; i++)
            {
                vertices.Add(vertices[source + i]);
                normals.Add(normal);
            }
            for (int i = 1; i < Segments - 1; i++)
            {
                indices.Add(start);
                indices.Add(start + (reverse ? i + 1 : i));
                indices.Add(start + (reverse ? i : i + 1));
            }
        }
    }

    private static Vector3d Vector(ModelVector3D p) => new(p.X, p.Y, p.Z);
    private static Vector3d Point(ModelVector3D p) => Vector(p) * Metres;
    private static Vector3d Tangent(ModelReinforcementArc arc, ModelVector3D point) =>
        Vector3d.Cross(Vector(arc.Normal), (Point(point) - Point(arc.Center)).Normalized());

    private static int CircularBarSubdivisions(ModelReinforcementArc arc, double tubeRadius)
    {
        double outerRadius = arc.Radius * Metres + tubeRadius;
        double maxStep = Math.Min(Math.Tau / Segments,
            4 * Math.Asin(Math.Sqrt(Math.Min(1, CircularBarSagitta / (2 * outerRadius)))));
        return (int)Math.Clamp(Math.Ceiling(arc.SweepRadians / maxStep), 1, 1024);
    }
}
