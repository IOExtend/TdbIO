using IOScene;

namespace TdbIO.Scene;

internal static class CenteredPlateMesh
{
    public static SceneGeometry? Create(int id, ModelPlateGeometry plate, IReadOnlyList<ModelPartGeometryOperation> operations)
    {
        var normal = Scale(plate.Normal, 1);
        Vector3d[] top = SampleBoundary(plate.PositiveFace, plate.Arcs, normal, plate.Thickness / 2);
        Vector3d[] bottom = SampleBoundary(plate.NegativeFace, plate.Arcs, normal, -plate.Thickness / 2);
        if (plate.Arcs.Count == 0 && operations.Count != 0 &&
            CreateWithOpenings(id, top, bottom, normal, operations) is { } mesh)
            return mesh;
        return ExtrusionMesh.Create(id, top, bottom, normal);
    }

    private static SceneGeometry? CreateWithOpenings(int id, Vector3d[] top, Vector3d[] bottom,
        Vector3d normal, IReadOnlyList<ModelPartGeometryOperation> operations)
    {
        var origin = top[0];
        double bottomDepth = Vector3d.Dot(bottom[0] - origin, normal);
        var outer = PlateBoundaryTriangulation.Project(top, normal, origin);
        var candidates = new List<PlateOpening>();
        foreach (var operation in operations)
        {
            if (!operation.IsCut || operation.Operand.CenteredPlateGeometry is not { Arcs.Count: 0 } tool)
                continue;
            if (ProjectThroughCut(tool, normal, origin, bottomDepth) is { } opening)
                candidates.Add(opening);
        }
        if (candidates.Count == 0 || !PlateBoundaryTriangulation.HasUsableRing(outer))
            return null;

        // A single inner ring is valid only when it lies in material and has no contact with any
        // other proven through cut. Cuts that cross the outside edge need a polygon difference.
        var openings = new List<PlateOpening>();
        foreach (var candidate in candidates)
        {
            Vector2d[] ring = candidate.Projected;
            if (PlateBoundaryTriangulation.Contains(outer, ring[0]) &&
                !PlateBoundaryTriangulation.BoundariesMeet(outer, ring) && !candidates.Any(other =>
                    !ReferenceEquals(other, candidate) && Interact(ring, other.Projected)))
                openings.Add(candidate);
        }
        return openings.Count == 0 ? null : ExtrusionMesh.Create(id, top, bottom, normal, outer, openings);
    }

    private static bool Interact(Vector2d[] first, Vector2d[] second) =>
        PlateBoundaryTriangulation.BoundariesMeet(first, second) ||
        PlateBoundaryTriangulation.Contains(first, second[0]) ||
        PlateBoundaryTriangulation.Contains(second, first[0]);

    private static PlateOpening? ProjectThroughCut(ModelPlateGeometry tool, Vector3d normal,
        Vector3d origin, double bottomDepth)
    {
        const double parallelTolerance = 1e-10;
        const double depthToleranceMetres = 1e-8;
        var turn = Vector3d.Cross(normal, Scale(tool.Normal, 1));
        if (!(Vector3d.Dot(turn, turn) <= parallelTolerance * parallelTolerance))
            return null;

        var upper = new Vector3d[tool.PositiveFace.Count];
        var lower = new Vector3d[upper.Length];
        for (int i = 0; i < upper.Length; i++)
        {
            Vector3d a = Scale(tool.PositiveFace[i], 0.001);
            Vector3d b = Scale(tool.NegativeFace[i], 0.001);
            double da = Vector3d.Dot(a - origin, normal), db = Vector3d.Dot(b - origin, normal);
            if (!(Math.Min(da, db) < bottomDepth - depthToleranceMetres && Math.Max(da, db) > depthToleranceMetres))
                return null;

            // Use the intersection with each face to keep the cut wall aligned with the tool.
            upper[i] = a + (b - a) * (-da / (db - da));
            lower[i] = a + (b - a) * ((bottomDepth - da) / (db - da));
        }

        Vector2d[] projected = PlateBoundaryTriangulation.Project(upper, normal, origin);
        return PlateBoundaryTriangulation.HasUsableRing(projected)
            ? new(upper, lower, projected)
            : null;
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
            Vector3d tangent = Vector3d.Cross(normal, radial);
            int steps = (int)Math.Ceiling(Math.Abs(arc.SweepRadians) / maxStep);
            for (int step = 1; step < steps; step++)
            {
                var (sin, cos) = Math.SinCos(step * arc.SweepRadians / steps);
                boundary.Add(center + radial * cos + tangent * sin);
            }
        }
        return boundary.ToArray();
    }

    private static Vector3d Scale(ModelVector3D point, double factor) => new(point.X * factor, point.Y * factor, point.Z * factor);
}

internal sealed record PlateOpening(Vector3d[] Top, Vector3d[] Bottom, Vector2d[] Projected);
