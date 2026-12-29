using IOScene;

namespace TdbIO.Scene;

public static partial class TrimBimSceneReader
{
    private static void AddCurves(SceneDocument scene, TrimBimDocument document,
        TrimBimObjectPlacement[] placements, double metresPerUnit, double samplingScale, Action<int, string?> addLayer)
    {
        var arcPlacements = ReadArcPlacements(document, placements, metresPerUnit);
        var ids = new Dictionary<int, (int? Lines, int? Points)>();
        foreach (var curves in document.ReadCurveSets())
        {
            var arcs = curves.Arcs.ToArray();
            double[]? arcScales = null;
            if (arcPlacements?.TryGetValue(curves.CurveSetIndex, out var placed) == true)
            {
                var radii = new (Vector3d X, Vector3d Y)[arcs.Length];
                var active = new bool[arcs.Length];
                for (int index = 0; index < arcs.Length; index++)
                {
                    var arc = arcs[index];
                    Vector3d radiusX = Vector(arc.StartDirection) * (double)arc.Radius;
                    radii[index] = (radiusX, Vector3d.Cross(Vector(arc.Normal), radiusX));
                    active[index] = IsSampled(arc);
                }
                arcScales = CircularArcSampling.MaxArcStretches(radii, active, placed);
            }
            ids.Add(curves.CurveSetIndex, AddCurveGeometry(scene, curves.Segments,
                arcs.Select(arc => (arc.Center, arc.Normal, arc.StartDirection,
                    (double)arc.Radius, (double)arc.SweepRadians)), metresPerUnit, samplingScale, arcScales));
        }

        foreach (var instance in document.ReadCurveSetInstances())
        {
            addLayer(instance.ObjectIndex, instance.LayerName);
            var (lines, points) = ids[instance.CurveSetIndex];
            if (lines is int lineId) AddInstance(lineId, instance);
            if (points is int pointId) AddInstance(pointId, instance);
        }

        void AddInstance(int id, TrimBimCurveSetInstance instance)
            => scene.Instances.Add(CreateInstance(id, placements[instance.ObjectIndex], instance.Origin,
                instance.AxisX, instance.AxisY, instance.Color, metresPerUnit));
    }

    // Only sets with arcs to sample need their placements, so other caches stay streamed.
    private static Dictionary<int, HashSet<CircularArcSampling.LinearAxes>>? ReadArcPlacements(TrimBimDocument document,
        TrimBimObjectPlacement[] placements, double metresPerUnit)
    {
        Dictionary<int, HashSet<CircularArcSampling.LinearAxes>>? sets = null;
        foreach (var curves in document.ReadCurveSets())
            if (curves.Arcs.Any(IsSampled))
                (sets ??= []).Add(curves.CurveSetIndex, []);
        if (sets == null) return null;

        foreach (var instance in document.ReadCurveSetInstances())
        {
            if (!sets.TryGetValue(instance.CurveSetIndex, out var distinct)) continue;
            var placed = placements[instance.ObjectIndex].ResolveGeometryPlacement(instance.Origin,
                instance.AxisX, instance.AxisY, metresPerUnit);
            distinct.Add(new(Vector(placed.AxisX), Vector(placed.AxisY), Vector(placed.AxisZ)));
        }
        return sets;
    }

    private static bool IsSampled(TrimBimCircularArc arc) => arc.Radius != 0 && arc.SweepRadians != 0;

    internal static (int? Lines, int? Points) AddCurveGeometry(SceneDocument scene, IEnumerable<TrimBimLineSegment> segments,
        IEnumerable<(ModelVector3D Center, ModelVector3D Normal, ModelVector3D StartDirection, double Radius, double SweepRadians)> arcs,
        double metresPerUnit, double samplingScale = 1, IReadOnlyList<double>? arcSamplingScales = null)
    {
        var lines = new List<Vector3d>();
        var points = new List<Vector3d>();
        foreach (var segment in segments)
        {
            Vector3d p = Vector(segment.Start) * metresPerUnit;
            if (segment.Start == segment.End) points.Add(p);
            else
            {
                lines.Add(p);
                lines.Add(Vector(segment.End) * metresPerUnit);
            }
        }
        int arcIndex = 0;
        foreach (var arc in arcs)
        {
            double scale = arcSamplingScales is null ? samplingScale : samplingScale * arcSamplingScales[arcIndex];
            AddArc(arc, metresPerUnit, scale, lines, points);
            arcIndex++;
        }

        return (AddGeometry(SceneTopology.Lines, lines), AddGeometry(SceneTopology.Points, points));

        int? AddGeometry(SceneTopology topology, List<Vector3d> vertices)
        {
            if (vertices.Count == 0) return null;
            int id = (scene.Geometries.LastOrDefault()?.Id ?? 0) + 1;
            scene.Geometries.Add(new SceneGeometry { Id = id, Topology = topology, Vertices = vertices });
            return id;
        }
    }

    private static void AddArc(
        (ModelVector3D Center, ModelVector3D Normal, ModelVector3D StartDirection, double Radius, double SweepRadians) arc,
        double metresPerUnit, double samplingScale, List<Vector3d> lines, List<Vector3d> points)
    {
        Vector3d center = Vector(arc.Center) * metresPerUnit;
        Vector3d axisX = Vector(arc.StartDirection) * (arc.Radius * metresPerUnit);
        Vector3d axisY = Vector3d.Cross(Vector(arc.Normal), axisX);
        Vector3d start = center + axisX;
        if (arc.Radius == 0 || arc.SweepRadians == 0)
        {
            points.Add(start);
            return;
        }

        double radius = CircularArcSampling.MaxStretch(axisX, axisY, Vector3d.Zero);
        double placedRadius = radius * samplingScale;
        // A nonfinite bound cannot justify a coarser approximation.
        if (!double.IsFinite(placedRadius)) placedRadius = double.PositiveInfinity;
        double maxStep = CircularArcSampling.MaxStep(placedRadius, Math.PI / 36);
        const int maxSegments = 720;
        int segments = (int)Math.Clamp(Math.Ceiling(Math.Abs(arc.SweepRadians) / maxStep), 1, maxSegments);
        bool closed = Math.Abs(arc.SweepRadians) is Math.Tau or MathF.Tau;
        Vector3d previous = start;
        for (int i = 1; i <= segments; i++)
        {
            var (sin, cos) = Math.SinCos(arc.SweepRadians * i / segments);
            Vector3d end = closed && i == segments ? start : center + axisX * cos + axisY * sin;
            lines.Add(previous);
            lines.Add(end);
            previous = end;
        }
    }
}
