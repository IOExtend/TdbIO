using IOScene;

namespace TdbIO.Scene;

public static partial class TrimBimSceneReader
{
    private static void AddCurves(SceneDocument scene, TrimBimDocument document,
        TrimBimObjectPlacement[] placements, double metresPerUnit)
    {
        int nextId = (scene.Geometries.LastOrDefault()?.Id ?? 0) + 1;
        var ids = new Dictionary<int, (int? Lines, int? Points)>();
        foreach (var curves in document.ReadCurveSets())
        {
            var lines = new List<Vector3d>();
            var points = new List<Vector3d>();
            foreach (var segment in curves.Segments)
            {
                Vector3d p = Vector(segment.Start) * metresPerUnit;
                if (segment.Start == segment.End) points.Add(p);
                else
                {
                    lines.Add(p);
                    lines.Add(Vector(segment.End) * metresPerUnit);
                }
            }
            foreach (var arc in curves.Arcs)
                AddArc(arc, metresPerUnit, lines, points);

            ids.Add(curves.CurveSetIndex, (AddGeometry(SceneTopology.Lines, lines), AddGeometry(SceneTopology.Points, points)));
        }

        foreach (var instance in document.ReadCurveSetInstances())
        {
            var (lines, points) = ids[instance.CurveSetIndex];
            if (lines is int lineId) AddInstance(lineId, instance);
            if (points is int pointId) AddInstance(pointId, instance);
        }

        int? AddGeometry(SceneTopology topology, List<Vector3d> vertices)
        {
            if (vertices.Count == 0) return null;
            int id = nextId++;
            scene.Geometries.Add(new SceneGeometry { Id = id, Topology = topology, Vertices = vertices });
            return id;
        }

        void AddInstance(int id, TrimBimCurveSetInstance instance)
            => scene.Instances.Add(CreateInstance(id, placements[instance.ObjectIndex], instance.Origin,
                instance.AxisX, instance.AxisY, instance.Color, metresPerUnit));
    }

    private static void AddArc(TrimBimCircularArc arc, double metresPerUnit, List<Vector3d> lines, List<Vector3d> points)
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

        const double maxStep = Math.PI / 36;
        const int maxSegments = 720;
        int segments = (int)Math.Clamp(Math.Ceiling(Math.Abs(arc.SweepRadians) / maxStep), 1, maxSegments);
        bool closed = MathF.Abs(arc.SweepRadians) == MathF.Tau;
        Vector3d previous = start;
        for (int i = 1; i <= segments; i++)
        {
            var (sin, cos) = Math.SinCos((double)arc.SweepRadians * i / segments);
            Vector3d end = closed && i == segments ? start : center + axisX * cos + axisY * sin;
            lines.Add(previous);
            lines.Add(end);
            previous = end;
        }
    }
}
