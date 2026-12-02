using IOScene;

namespace TdbIO.Scene;

internal static class CenteredPlateMesh
{
    public static SceneGeometry? Create(int id, ModelPlateGeometry plate)
    {
        var normal = Scale(plate.Normal, 1);
        Vector3d[] top = SampleBoundary(plate.PositiveFace, plate.Arcs, normal, plate.Thickness / 2);
        Vector3d[] bottom = SampleBoundary(plate.NegativeFace, plate.Arcs, normal, -plate.Thickness / 2);
        int winding = ConvexWinding(top, normal);
        int[]? capTriangles = null;
        if (winding == 0)
        {
            capTriangles = PlateBoundaryTriangulation.Triangulate(top, normal, out winding);
            if (capTriangles is null) return null;
        }
        if (winding < 0)
        {
            Array.Reverse(top);
            Array.Reverse(bottom);
        }

        int count = top.Length;
        var vertices = new List<Vector3d>(6 * count);
        var normals = new List<Vector3d>(6 * count);
        var indices = new List<int>(12 * count - 12);
        AddCap(top, normal, reverse: false);
        AddCap(bottom, new Vector3d(-normal.X, -normal.Y, -normal.Z), reverse: true);

        for (int i = 0; i < count; i++)
        {
            int next = (i + 1) % count;
            Vector3d outward = Cross(Difference(bottom[next], bottom[i]), normal);
            double length = double.Hypot(double.Hypot(outward.X, outward.Y), outward.Z);
            if (length <= 0 || !double.IsFinite(length))
                return null;
            var side = new Vector3d(outward.X / length, outward.Y / length, outward.Z / length);
            int start = vertices.Count;
            vertices.AddRange([bottom[i], bottom[next], top[next], top[i]]);
            normals.AddRange([side, side, side, side]);
            indices.AddRange([start, start + 1, start + 2, start, start + 2, start + 3]);
        }

        return new SceneGeometry
        {
            Id = id,
            Topology = SceneTopology.Triangles,
            Vertices = vertices,
            Normals = normals,
            Indices = indices,
        };

        void AddCap(Vector3d[] boundary, Vector3d outward, bool reverse)
        {
            int start = vertices.Count;
            vertices.AddRange(boundary);
            for (int i = 0; i < count; i++)
                normals.Add(outward);
            if (capTriangles is null)
            {
                for (int i = 1; i + 1 < count; i++)
                    AddTriangle(0, i, i + 1);
            }
            else
            {
                for (int i = 0; i < capTriangles.Length; i += 3)
                    AddTriangle(capTriangles[i], capTriangles[i + 1], capTriangles[i + 2]);
            }

            void AddTriangle(int a, int b, int c)
            {
                indices.Add(start + a);
                indices.Add(start + (reverse ? c : b));
                indices.Add(start + (reverse ? b : c));
            }
        }
    }

    private static Vector3d[] SampleBoundary(IReadOnlyList<ModelVector3D> face, IReadOnlyList<ModelPlateArc> arcs,
        Vector3d normal, double depth)
    {
        const double metres = 0.001;
        if (arcs.Count == 0)
            return face.Select(point => Scale(point, metres)).ToArray();

        const double maxStep = Math.PI / 36;
        var boundary = new List<Vector3d>(face.Count);
        int arcIndex = 0;
        for (int i = 0; i < face.Count; i++)
        {
            Vector3d start = Scale(face[i], metres);
            boundary.Add(start);
            if (arcIndex == arcs.Count || arcs[arcIndex].StartVertexIndex != i) continue;

            ModelPlateArc arc = arcs[arcIndex++];
            Vector3d center = Scale(arc.Center, metres) + normal * (depth * metres);
            Vector3d radial = start - center;
            Vector3d tangent = Cross(normal, radial);
            int steps = (int)Math.Ceiling(Math.Abs(arc.SweepRadians) / maxStep);
            for (int step = 1; step < steps; step++)
            {
                var (sin, cos) = Math.SinCos(step * arc.SweepRadians / steps);
                boundary.Add(center + radial * cos + tangent * sin);
            }
        }
        return boundary.ToArray();
    }

    private static int ConvexWinding(ReadOnlySpan<Vector3d> boundary, Vector3d normal)
    {
        int winding = 0;
        for (int i = 0; i < boundary.Length; i++)
        {
            int next = (i + 1) % boundary.Length;
            Vector3d edge = Difference(boundary[next], boundary[i]);
            // Every other vertex must lie on the same side of each directed edge before using a triangle fan.
            for (int j = 0; j < boundary.Length; j++)
            {
                if (j == i || j == next) continue;
                Vector3d side = Cross(edge, Difference(boundary[j], boundary[i]));
                double turn = side.X * normal.X + side.Y * normal.Y + side.Z * normal.Z;
                if (turn == 0 || !double.IsFinite(turn)) return 0;
                int direction = Math.Sign(turn);
                if (winding != 0 && winding != direction) return 0;
                winding = direction;
            }
        }
        return winding;
    }

    private static Vector3d Scale(ModelVector3D point, double factor) => new(point.X * factor, point.Y * factor, point.Z * factor);

    private static Vector3d Difference(Vector3d a, Vector3d b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    private static Vector3d Cross(Vector3d a, Vector3d b) =>
        new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
}
