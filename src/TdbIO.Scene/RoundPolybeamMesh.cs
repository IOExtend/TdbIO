using IOScene;

namespace TdbIO.Scene;

internal static class RoundPolybeamMesh
{
    internal static SceneGeometry Create(int id, ModelRoundPolybeamGeometry geometry)
    {
        const double metres = SectionExtrusionFrame.MetresPerMillimetre;
        double outer = geometry.Section.OuterDiameter * (metres / 2);
        double inner = geometry.Section.InnerDiameter * (metres / 2);
        ModelPolybeamArc arc = geometry.Arc;
        double radius = arc.Radius * metres;

        Vector3d start = ToMetres(geometry.ArcStart), end = ToMetres(geometry.ArcEnd);
        Vector3d center = ToMetres(arc.Center);
        var normal = new Vector3d(arc.Normal.X, arc.Normal.Y, arc.Normal.Z);
        Vector3d radial = (start - center).Normalized();
        Vector3d along = Vector3d.Cross(normal, radial);
        Vector3d endRadial = (end - center).Normalized();
        const int segments = RoundSectionMesh.Segments;
        int subdivisions = (int)Math.Ceiling(arc.SweepRadians * segments / Math.Tau);
        var vertices = new List<Vector3d>();
        var normals = new List<Vector3d>();
        var indices = new List<int>();

        if (geometry.LegStart is { } legStart) AddStation(ToMetres(legStart), radial);
        AddStation(start, radial);
        for (int j = 1; j < subdivisions; j++)
        {
            var (sin, cos) = Math.SinCos(j * arc.SweepRadians / subdivisions);
            Vector3d direction = radial * cos + along * sin;
            AddStation(center + direction * radius, direction);
        }
        AddStation(end, endRadial);
        if (geometry.LegEnd is { } legEnd) AddStation(ToMetres(legEnd), endRadial);

        int lastStation = vertices.Count - 2 * segments;
        AddCap(0, -along, startCap: true);
        AddCap(lastStation, Vector3d.Cross(normal, endRadial), startCap: false);
        return new SceneGeometry
        {
            Id = id,
            Topology = SceneTopology.Triangles,
            Vertices = vertices,
            Normals = normals,
            Indices = indices,
        };

        void AddStation(Vector3d point, Vector3d direction)
        {
            int offset = vertices.Count;
            for (int i = 0; i < segments; i++)
            {
                var (sin, cos) = Math.SinCos(i * Math.Tau / segments);
                Vector3d outward = direction * cos - normal * sin;
                vertices.Add(point + outward * outer);
                normals.Add(outward);
                vertices.Add(point + outward * inner);
                normals.Add(-outward);
            }
            if (offset == 0) return;
            AddBand(offset - 2 * segments, 0, offset, 0);
            AddBand(offset, 1, offset - 2 * segments, 1);
        }

        void AddCap(int source, Vector3d direction, bool startCap)
        {
            int offset = vertices.Count;
            for (int i = 0; i < 2 * segments; i++)
            {
                vertices.Add(vertices[source + i]);
                normals.Add(direction);
            }
            AddBand(offset, startCap ? 1 : 0, offset, startCap ? 0 : 1);
        }

        void AddBand(int a, int firstSide, int b, int secondSide)
        {
            for (int i = 0; i < segments; i++)
            {
                int j = (i + 1) % segments;
                indices.Add(a + 2 * i + firstSide);
                indices.Add(a + 2 * j + firstSide);
                indices.Add(b + 2 * j + secondSide);
                indices.Add(a + 2 * i + firstSide);
                indices.Add(b + 2 * j + secondSide);
                indices.Add(b + 2 * i + secondSide);
            }
        }
    }

    private static Vector3d ToMetres(ModelVector3D p) => new(
        p.X * SectionExtrusionFrame.MetresPerMillimetre,
        p.Y * SectionExtrusionFrame.MetresPerMillimetre,
        p.Z * SectionExtrusionFrame.MetresPerMillimetre);
}
