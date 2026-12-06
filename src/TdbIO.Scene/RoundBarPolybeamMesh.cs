using IOScene;

namespace TdbIO.Scene;

internal static class RoundBarPolybeamMesh
{
    internal static SceneGeometry Create(int id, ModelRoundPolybeamGeometry sweep, ModelRoundPolybeamExtension? extension)
    {
        // The verified solid quarter bends have octagonal sections and four equal bend intervals.
        const int count = 8;
        const int bendIntervals = 4;
        double outer = sweep.Section.OuterDiameter / 2;
        var center = Vector(sweep.Arc.Center);
        var arcStart = Vector(sweep.ArcStart);
        var arcEnd = Vector(sweep.ArcEnd);
        var normal = Vector(sweep.Arc.Normal);
        var radial = (arcStart - center).Normalized();
        var endRadial = (arcEnd - center).Normalized();
        var along = Vector3d.Cross(normal, radial);
        var vertices = new List<Vector3d>();
        var normals = new List<Vector3d>();
        var indices = new List<int>();

        var bodyStart = Vector(sweep.LegStart ?? sweep.ArcStart);
        int startRing = AddRing(bodyStart, radial, outer);
        int previous = startRing;
        if (sweep.LegStart is not null)
            AddStation(arcStart, radial);
        for (int i = 1; i < bendIntervals; i++)
        {
            var (sin, cos) = Math.SinCos(i * sweep.Arc.SweepRadians / bendIntervals);
            var direction = radial * cos + along * sin;
            AddStation(center + direction * sweep.Arc.Radius, direction);
        }
        AddStation(arcEnd, endRadial);
        if (sweep.LegEnd is { } legEnd)
            AddStation(Vector(legEnd), endRadial);
        AddCap(previous, Vector3d.Cross(normal, endRadial), reverse: false);

        if (extension is { } tip)
        {
            int first = AddRing(Vector(tip.StartCenter), radial, tip.Radius);
            int last = AddRing(bodyStart, radial, tip.Radius);
            AddBand(first, last);
            HollowExtrusionMesh.AppendBand(vertices, normals, indices, vertices.GetRange(last, count).ToArray(),
                vertices.GetRange(startRing, count).ToArray(), Enumerable.Repeat(-along, count).ToArray());
            AddCap(first, -along, reverse: true);
        }
        else
        {
            AddCap(startRing, -along, reverse: true);
        }

        return new SceneGeometry
        {
            Id = id, Topology = SceneTopology.Triangles, Vertices = vertices, Normals = normals, Indices = indices,
        };

        void AddStation(Vector3d point, Vector3d direction)
        {
            int next = AddRing(point, direction, outer);
            AddBand(previous, next);
            previous = next;
        }

        int AddRing(Vector3d point, Vector3d direction, double radius)
        {
            int start = vertices.Count;
            for (int i = 0; i < count; i++)
            {
                var (sin, cos) = Math.SinCos(i * Math.Tau / count);
                var outward = direction * cos - normal * sin;
                vertices.Add((point + outward * radius) * SectionExtrusionFrame.MetresPerMillimetre);
                normals.Add(outward);
            }
            return start;
        }

        void AddBand(int first, int second)
        {
            for (int i = 0; i < count; i++)
            {
                int next = (i + 1) % count;
                indices.Add(first + i);
                indices.Add(first + next);
                indices.Add(second + next);
                indices.Add(first + i);
                indices.Add(second + next);
                indices.Add(second + i);
            }
        }

        void AddCap(int ring, Vector3d outward, bool reverse)
        {
            int start = vertices.Count;
            vertices.AddRange(vertices.GetRange(ring, count));
            normals.AddRange(Enumerable.Repeat(outward, count));
            for (int i = 1; i < count - 1; i++)
            {
                indices.Add(start);
                indices.Add(start + (reverse ? i + 1 : i));
                indices.Add(start + (reverse ? i : i + 1));
            }
        }
    }

    private static Vector3d Vector(ModelVector3D point) => new(point.X, point.Y, point.Z);
}
