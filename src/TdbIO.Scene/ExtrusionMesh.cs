using IOScene;

namespace TdbIO.Scene;

internal static class ExtrusionMesh
{
    internal static SceneGeometry? Create(int id, Vector3d[] top, Vector3d[] bottom, Vector3d normal)
    {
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

        return Assemble(id, top, bottom, normal, [top.Length], capTriangles);
    }

    // Orient the outer boundaries counterclockwise and the holes clockwise.
    internal static SceneGeometry? Assemble(int id, Vector3d[] top, Vector3d[] bottom, Vector3d normal,
        int[] ringCounts, int[]? capTriangles, int[]? lowerTriangles = null,
        Vector3d? upperNormal = null, Vector3d? lowerNormal = null)
    {
        int count = top.Length;
        var vertices = new List<Vector3d>(6 * count);
        var normals = new List<Vector3d>(6 * count);
        var indices = new List<int>(12 * count - 12);
        AddCap(top, upperNormal ?? normal, capTriangles, reverse: false);
        AddCap(bottom, lowerNormal ?? -normal, lowerTriangles ?? capTriangles, reverse: true);

        int offset = 0;
        for (int ring = 0; ring < ringCounts.Length; ring++)
        {
            int ringCount = ringCounts[ring];
            for (int j = 0; j < ringCount; j++)
            {
                int i = offset + j;
                int next = offset + (j + 1) % ringCount;
                Vector3d rise = lowerTriangles is null ? normal : top[next] - bottom[i];
                Vector3d outward = Vector3d.Cross(bottom[next] - bottom[i], rise);
                double length = double.Hypot(double.Hypot(outward.X, outward.Y), outward.Z);
                if (length <= 0 || !double.IsFinite(length))
                    return null;
                var side = new Vector3d(outward.X / length, outward.Y / length, outward.Z / length);
                if (lowerTriangles is not null && !(Vector3d.Dot(side,
                    Vector3d.Cross(top[next] - bottom[i], top[i] - bottom[i])) > 0))
                    return null;
                int start = vertices.Count;
                vertices.AddRange([bottom[i], bottom[next], top[next], top[i]]);
                normals.AddRange([side, side, side, side]);
                indices.AddRange([start, start + 1, start + 2, start, start + 2, start + 3]);
            }
            offset += ringCount;
        }

        return new SceneGeometry
        {
            Id = id,
            Topology = SceneTopology.Triangles,
            Vertices = vertices,
            Normals = normals,
            Indices = indices,
        };

        void AddCap(Vector3d[] boundary, Vector3d outward, int[]? triangles, bool reverse)
        {
            int start = vertices.Count;
            vertices.AddRange(boundary);
            for (int i = 0; i < count; i++)
                normals.Add(outward);
            if (triangles is null)
            {
                for (int i = 1; i + 1 < count; i++)
                    AddTriangle(0, i, i + 1);
            }
            else
            {
                for (int i = 0; i < triangles.Length; i += 3)
                    AddTriangle(triangles[i], triangles[i + 1], triangles[i + 2]);
            }

            void AddTriangle(int a, int b, int c)
            {
                indices.Add(start + a);
                indices.Add(start + (reverse ? c : b));
                indices.Add(start + (reverse ? b : c));
            }
        }
    }

    private static int ConvexWinding(ReadOnlySpan<Vector3d> boundary, Vector3d normal)
    {
        int winding = 0;
        for (int i = 0; i < boundary.Length; i++)
        {
            int next = (i + 1) % boundary.Length;
            Vector3d edge = boundary[next] - boundary[i];
            // Every other vertex must lie on the same side of each directed edge before using a triangle fan.
            for (int j = 0; j < boundary.Length; j++)
            {
                if (j == i || j == next) continue;
                Vector3d side = Vector3d.Cross(edge, boundary[j] - boundary[i]);
                double turn = side.X * normal.X + side.Y * normal.Y + side.Z * normal.Z;
                if (turn == 0 || !double.IsFinite(turn)) return 0;
                int direction = Math.Sign(turn);
                if (winding != 0 && winding != direction) return 0;
                winding = direction;
            }
        }
        return winding;
    }

}
