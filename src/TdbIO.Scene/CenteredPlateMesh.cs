using IOScene;

namespace TdbIO.Scene;

internal static class CenteredPlateMesh
{
    public static bool TryCreate(int id, ModelPlateGeometry plate, IReadOnlyList<ModelPartGeometryOperation> operations,
        IReadOnlyList<ModelPlaneOperation> planeOperations, ProfileCatalogDocument? catalog,
        IEnumerable<ModelBoltRoundHoleRim> boltRims, out SceneGeometry? mesh)
    {
        mesh = null;
        var normal = Scale(plate.Normal, 1);
        if (plate.ChamferCrossing is { } crossing)
        {
            if (operations.Count != 0 || planeOperations.Count != 0 || boltRims.Any())
                return false;
            var crossedTop = SampleBoundary(plate.PositiveFace, plate.Arcs, normal, plate.Thickness / 2);
            var crossedBottom = SampleBoundary(plate.NegativeFace, plate.Arcs, normal, -plate.Thickness / 2);
            mesh = CrossedChamferMesh.Create(id, crossedTop, crossedBottom, normal,
                crossing.OtherEdgeStartVertexIndex, crossing.ChamferFraction);
            return mesh is not null;
        }
        var cutSamples = FindCutSamples(plate, normal, planeOperations);
        Vector3d[] top = SampleBoundary(plate.PositiveFace, plate.Arcs, normal, plate.Thickness / 2, cutSamples);
        Vector3d[] bottom = SampleBoundary(plate.NegativeFace, plate.Arcs, normal, -plate.Thickness / 2, cutSamples);
        bool throughCutsApplied = plate.Arcs.Count == 0 && boltRims.Any() &&
            PlanarPlateCuts.TryCreate(id, plate, top, bottom, normal, operations, catalog, boltRims, out mesh);
        if (!throughCutsApplied && plate.Arcs.Count == 0 && operations.Count != 0)
            throughCutsApplied = PlanarPlateCuts.TryCreate(id, plate, top, bottom, normal, operations, catalog, [], out mesh);
        if (!throughCutsApplied)
        {
            mesh = ExtrusionMesh.Create(id, top, bottom, normal);
            if (mesh is null && cutSamples is { Count: > 0 })
            {
                top = SampleBoundary(plate.PositiveFace, plate.Arcs, normal, plate.Thickness / 2);
                bottom = SampleBoundary(plate.NegativeFace, plate.Arcs, normal, -plate.Thickness / 2);
                mesh = ExtrusionMesh.Create(id, top, bottom, normal);
            }
        }
        if (mesh is not null && operations.Count != 0 && Math.Abs(normal.Z) >= 1 - 1e-10)
        {
            // Keep the through-cut boundary rules for explicit plate operands when adding pockets.
            bool allowFullDepthFallback = operations.Any(op => op.IsPolygonalContourCut ||
                (op.Operand.CenteredPlateGeometry is null && op.ResolveContourCutGeometry(catalog) is not null));
            if (ParallelPrismCuts.TryApply(mesh, operations, catalog, out var layered, throughCutsApplied,
                partialDepthOnly: !allowFullDepthFallback))
            {
                mesh = layered;
                return true;
            }
        }
        return throughCutsApplied || mesh is not null;
    }

    internal static Vector3d[] SampleBoundary(IReadOnlyList<ModelVector3D> face, IReadOnlyList<ModelPlateArc> arcs,
        Vector3d normal, double depth, IReadOnlyDictionary<int, double[]>? cutSamples = null)
    {
        const double metres = 0.001;
        if (arcs.Count == 0)
            return face.Select(point => Scale(point, metres)).ToArray();

        var boundary = new List<Vector3d>(face.Count);
        int arcIndex = 0;
        for (int i = 0; i < face.Count; i++)
        {
            Vector3d start = Scale(face[i], metres);
            boundary.Add(start);
            if (arcIndex == arcs.Count || arcs[arcIndex].StartVertexIndex != i) continue;

            ModelPlateArc arc = arcs[arcIndex++];
            var circle = new BoundaryArc(arc, start, normal, depth);
            foreach (double angle in cutSamples?.GetValueOrDefault(i) ?? UniformAngles(arc))
                boundary.Add(circle.At(angle));
        }
        return boundary.ToArray();
    }

    private static Dictionary<int, double[]>? FindCutSamples(ModelPlateGeometry plate, Vector3d normal,
        IReadOnlyList<ModelPlaneOperation> operations)
    {
        if (plate.Arcs.Count == 0 || operations.Count == 0) return null;
        var planes = operations.Where(op => !op.IsFitting)
            .Select(op => (Origin: Scale(op.Origin, 0.001), Normal: Scale(op.Normal, 1))).ToArray();
        if (planes.Length == 0) return null;

        var samples = new Dictionary<int, double[]>();
        foreach (var arc in plate.Arcs)
        {
            int index = arc.StartVertexIndex;
            var top = new BoundaryArc(arc, Scale(plate.PositiveFace[index], 0.001), normal, plate.Thickness / 2);
            var bottom = new BoundaryArc(arc, Scale(plate.NegativeFace[index], 0.001), normal, -plate.Thickness / 2);
            double sweep = Math.Abs(arc.SweepRadians);
            int sign = Math.Sign(arc.SweepRadians);
            double stepSize = sweep / StepCount(arc);
            // Merge points closer than the clipper's distance tolerance.
            double angleTolerance = PlaneCutMesh.PlaneToleranceMetres / (arc.Radius * 0.001);
            var angles = new List<double>();
            foreach (var (origin, direction) in planes)
            {
                top.AddCutAngles(origin, direction, sweep, sign, stepSize, angleTolerance, angles);
                bottom.AddCutAngles(origin, direction, sweep, sign, stepSize, angleTolerance, angles);
            }
            if (angles.Count == 0) continue;

            // Both faces need matching boundary vertices, including for an inclined plane.
            angles.Sort();
            var distinct = new List<double>(angles.Count);
            foreach (double angle in angles)
                if (distinct.Count == 0 || angle - distinct[^1] > angleTolerance)
                    distinct.Add(angle);
            samples.Add(index, distinct.Select(angle => angle * sign).Concat(UniformAngles(arc)
                .Where(angle => distinct.All(cutAngle => Math.Abs(Math.Abs(angle) - cutAngle) > angleTolerance)))
                .OrderBy(Math.Abs).ToArray());
        }
        return samples;
    }

    private static IEnumerable<double> UniformAngles(ModelPlateArc arc)
    {
        int steps = StepCount(arc);
        for (int step = 1; step < steps; step++)
            yield return step * arc.SweepRadians / steps;
    }

    private static int StepCount(ModelPlateArc arc)
    {
        double maxStep = CircularArcSampling.MaxStep(arc.Radius * 0.001, Math.PI / 36);
        return (int)Math.Clamp(Math.Ceiling(Math.Abs(arc.SweepRadians) / maxStep), 1, 1024);
    }

    private readonly struct BoundaryArc
    {
        private readonly Vector3d center;
        private readonly Vector3d radial;
        private readonly Vector3d tangent;

        internal BoundaryArc(ModelPlateArc arc, Vector3d start, Vector3d normal, double depth)
        {
            center = Scale(arc.Center, 0.001) + normal * (depth * 0.001);
            radial = start - center;
            tangent = Vector3d.Cross(normal, radial);
        }

        internal Vector3d At(double angle)
        {
            var (sin, cos) = Math.SinCos(angle);
            return center + radial * cos + tangent * sin;
        }

        internal void AddCutAngles(Vector3d origin, Vector3d normal, double sweep, int sign,
            double stepSize, double angleTolerance, List<double> angles)
        {
            double a = Vector3d.Dot(normal, radial), b = Vector3d.Dot(normal, tangent);
            double distance = Vector3d.Dot(normal, origin - center);
            double amplitude = double.Hypot(a, b);
            if (!(Math.Abs(distance) < amplitude)) return;

            double phase = Math.Atan2(b, a);
            double halfSpan = Math.Acos(distance / amplitude);
            double first = PositiveAngle(sign * (phase - halfSpan));
            double second = PositiveAngle(sign * (phase + halfSpan));
            AddInterior(first);
            AddInterior(second);
            // A short secant can cross the arc twice between consecutive mesh samples.
            if (first <= sweep && second <= sweep && Math.Floor(first / stepSize) == Math.Floor(second / stepSize))
                AddInterior((first + second) / 2);

            void AddInterior(double angle)
            {
                if (angle > angleTolerance && angle < sweep - angleTolerance)
                    angles.Add(angle);
            }

            static double PositiveAngle(double angle) => angle < 0 ? angle + Math.Tau : angle;
        }
    }

    private static Vector3d Scale(ModelVector3D point, double factor) => new(point.X * factor, point.Y * factor, point.Z * factor);
}
