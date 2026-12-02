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

        return Assemble(id, top, bottom, normal, [top.Length], [1], capTriangles);
    }

    internal static SceneGeometry? Create(int id, Vector3d[] top, Vector3d[] bottom, Vector3d normal,
        Vector2d[] outer, IReadOnlyList<PlateOpening> openings)
    {
        var holes = openings.Select(opening => opening.Projected).ToArray();
        if (PlateBoundaryTriangulation.Triangulate(outer, holes, out int[] winding) is not { } triangles)
            return null;
        var counts = new[] { top.Length }.Concat(holes.Select(hole => hole.Length)).ToArray();
        var capTop = top.Concat(openings.SelectMany(opening => opening.Top)).ToArray();
        var capBottom = bottom.Concat(openings.SelectMany(opening => opening.Bottom)).ToArray();
        return Assemble(id, capTop, capBottom, normal, counts, winding, triangles);
    }

    private static SceneGeometry? Assemble(int id, Vector3d[] top, Vector3d[] bottom, Vector3d normal,
        int[] ringCounts, int[] winding, int[]? capTriangles)
    {
        int count = top.Length;
        var vertices = new List<Vector3d>(6 * count);
        var normals = new List<Vector3d>(6 * count);
        var indices = new List<int>(12 * count - 12);
        AddCap(top, normal, reverse: false);
        AddCap(bottom, new Vector3d(-normal.X, -normal.Y, -normal.Z), reverse: true);

        int offset = 0;
        for (int ring = 0; ring < ringCounts.Length; ring++)
        {
            int ringCount = ringCounts[ring];
            int direction = ring == 0 ? winding[ring] : -winding[ring];
            for (int j = 0; j < ringCount; j++)
            {
                int i = offset + j;
                int next = offset + (j + direction + ringCount) % ringCount;
                Vector3d outward = Vector3d.Cross(bottom[next] - bottom[i], normal);
                double length = double.Hypot(double.Hypot(outward.X, outward.Y), outward.Z);
                if (length <= 0 || !double.IsFinite(length))
                    return null;
                var side = new Vector3d(outward.X / length, outward.Y / length, outward.Z / length);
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
