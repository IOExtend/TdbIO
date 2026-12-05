using Clipper2Lib;
using IOScene;
using static TdbIO.Scene.PolygonCapTriangulation;

namespace TdbIO.Scene;

internal static partial class PlanarPlateCuts
{
    private const double GridUnitsPerMetre = 100_000_000;
    // Keep the clipping grid well below the range where intersection precision degrades.
    private const double MaxGridCoordinate = 1e13;
    private const double CutEdgeTolerance = 0.0001 * SectionExtrusionFrame.MetresPerMillimetre * GridUnitsPerMetre;

    // A successful result with no mesh means the cuts removed the entire plate.
    internal static bool TryCreate(int id, ModelPlateGeometry plate, Vector3d[] top, Vector3d[] bottom, Vector3d normal,
        IReadOnlyList<ModelPartGeometryOperation> operations, ProfileCatalogDocument? catalog,
        IEnumerable<ModelBoltRoundHoleRim> boltRims, out SceneGeometry? mesh)
    {
        mesh = null;
        Vector3d along = Vector3d.Cross(Vector3d.Cross(normal, top[1] - top[0]), normal);
        double length = double.Hypot(double.Hypot(along.X, along.Y), along.Z);
        if (!(length > 0) || !double.IsFinite(length)) return false;

        Vector3d origin = top[0];
        Vector3d x = along * (1 / length), y = Vector3d.Cross(normal, x);
        double bottomDepth = Vector3d.Dot(bottom[0] - origin, normal);
        var plane = new PlatePlane(origin, x, y, normal, bottomDepth);
        var footprints = new List<Footprint>();
        foreach (var operation in operations)
        {
            if (operation.ResolvePlateThroughCutGeometry(plate, catalog) is { } cut)
                footprints.Add(new(cut.PositiveFaceContour.Select(Metres).ToArray(),
                    cut.InPlaneShiftToNegativeFace is { } shift ? Metres(shift) : null));
        }
        foreach (var rim in boltRims)
            if (ReadBoltFootprint(plane, rim) is { } footprint)
                footprints.Add(footprint);

        if (footprints.Count == 0) return false;
        if (footprints.Any(f => f.Shift.HasValue) && TryCreateInclined(id, plane, top, footprints, out mesh))
            return true;

        var tools = new Paths64();
        foreach (var footprint in footprints)
        {
            if (!footprint.Shift.HasValue && plane.Project(footprint.Top, GridUnitsPerMetre) is { } path)
                tools.Add(path);
        }
        if (tools.Count == 0 || plane.Project(top, GridUnitsPerMetre, normalizeWinding: false) is not { } subject ||
            Subtract([subject], tools) is not { } remaining)
            return false;
        if (remaining.Count == 0) return true;

        RemoveCutEdgeFragments(remaining, tools);
        Int128 remainingArea = TwiceArea(remaining);
        if (remainingArea <= 0 || remainingArea >= Int128.Abs(TwiceArea(subject))) return false;
        if (TriangulateCap(remaining, remainingArea) is not { } capIndices)
            return false;

        Vector3d[] cap = remaining.SelectMany(path => path).Select(point =>
            plane.Lift(point, GridUnitsPerMetre)).ToArray();
        Vector3d[] lower = cap.Select(point => point + normal * bottomDepth).ToArray();
        mesh = ExtrusionMesh.Assemble(id, cap, lower, normal, remaining.Select(path => path.Count).ToArray(), capIndices);
        return mesh is not null;
    }

    private static Footprint? ReadBoltFootprint(PlatePlane plane, ModelBoltRoundHoleRim rim)
    {
        const double tolerance = BoltHoleOutline.FaceToleranceMetres;
        var top = Metres(rim.Passage.First);
        var bottom = Metres(rim.Passage.Second);
        double depthTop = Vector3d.Dot(top - plane.Origin, plane.Normal);
        double depthBottom = Vector3d.Dot(bottom - plane.Origin, plane.Normal);
        if (depthTop < depthBottom)
        {
            (top, bottom) = (bottom, top);
            (depthTop, depthBottom) = (depthBottom, depthTop);
        }
        if (!(Math.Abs(depthTop) <= tolerance && Math.Abs(depthBottom - plane.BottomDepth) <= tolerance))
            return null;

        var x = Metres(rim.RadiusX);
        var y = Metres(rim.RadiusY);
        var boundary = new Vector3d[BoltHoleOutline.Segments];
        for (int i = 0; i < boundary.Length; i++)
            boundary[i] = BoltHoleOutline.At(top, x, y, i);
        var shift = bottom - top - plane.Normal * (depthBottom - depthTop);
        return new(boundary, shift.LengthSquared <= tolerance * tolerance ? null : shift);
    }

    private static void RemoveCutEdgeFragments(Paths64 remaining, Paths64 tools)
    {
        if (remaining.Count < 2) return;

        Path64[] boundaries = remaining.Where(ring => TwiceArea(ring) > 0).ToArray();
        if (boundaries.Length < 2) return;

        // Near-coincident cut edges can leave detached strips that extend the displayed bounds.
        Path64[] holes = remaining.Where(ring => TwiceArea(ring) < 0).ToArray();
        Path64[] fragments = boundaries.Where(ring => LiesAlongCutEdge(ring, tools) &&
            !holes.Any(hole => Clipper.PointInPolygon(hole[0], ring) != PointInPolygonResult.IsOutside)).ToArray();
        if (fragments.Length == boundaries.Length) return;

        foreach (Path64 fragment in fragments)
            remaining.Remove(fragment);
    }

    private static bool LiesAlongCutEdge(Path64 boundary, Paths64 tools)
    {
        foreach (Path64 tool in tools)
        {
            for (int i = 0; i < tool.Count; i++)
            {
                Point64 start = tool[i], end = tool[(i + 1) % tool.Count];
                double dx = end.X - start.X, dy = end.Y - start.Y;
                double length = double.Hypot(dx, dy);
                if (length > 0 && boundary.All(p => IsWithinCutEdgeTolerance(p, start, dx / length, dy / length, length)))
                    return true;
            }
        }
        return false;
    }

    private static bool IsWithinCutEdgeTolerance(Point64 point, Point64 start, double dx, double dy, double length)
    {
        double x = point.X - start.X, y = point.Y - start.Y;
        double station = Math.Clamp(x * dx + y * dy, 0, length);
        double offsetX = x - station * dx, offsetY = y - station * dy;
        return offsetX * offsetX + offsetY * offsetY <= CutEdgeTolerance * CutEdgeTolerance;
    }

    private static Paths64? Subtract(Paths64 subject, Paths64 tools)
    {
        if (tools.Count == 0) return subject;
        var clipper = new Clipper64 { PreserveCollinear = false };
        clipper.AddSubject(subject);
        clipper.AddClip(tools);
        var remaining = new Paths64();
        return clipper.Execute(ClipType.Difference, FillRule.NonZero, remaining) ? remaining : null;
    }

    private readonly record struct PlatePlane(Vector3d Origin, Vector3d X, Vector3d Y, Vector3d Normal, double BottomDepth)
    {
        internal Vector3d Lift(Point64 point, double scale) =>
            Origin + X * (point.X / scale) + Y * (point.Y / scale);

        internal Point64? ProjectVector(Vector3d v, double scale)
        {
            double u = Vector3d.Dot(v, X) * scale, w = Vector3d.Dot(v, Y) * scale;
            return Math.Abs(u) <= MaxGridCoordinate && Math.Abs(w) <= MaxGridCoordinate
                ? new Point64((long)Math.Round(u), (long)Math.Round(w))
                : null;
        }

        internal Path64? Project(Vector3d[] points, double scale, bool normalizeWinding = true)
        {
            var path = new Path64(points.Length);
            foreach (Vector3d p in points)
            {
                if (ProjectVector(p - Origin, scale) is not { } point) return null;
                path.Add(point);
            }
            var ring = path.Select(point => new Vector2d(point.X, point.Y)).ToArray();
            Int128 area = TwiceArea(path);
            if (area == 0 || !PlateBoundaryTriangulation.HasUsableRing(ring)) return null;
            // With NonZero fill, overlapping cutters of either stored winding must subtract their union.
            if (normalizeWinding && area < 0) path.Reverse();
            return path;
        }
    }

    private sealed record Footprint(Vector3d[] Top, Vector3d? Shift);

    private static Vector3d Metres(ModelVector3D point) => new(point.X * 0.001, point.Y * 0.001, point.Z * 0.001);
}
