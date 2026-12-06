using Clipper2Lib;
using IOScene;
using static TdbIO.Scene.PolygonCapTriangulation;

namespace TdbIO.Scene;

internal static class CatalogOutlineMesh
{
    private const double GridUnitsPerMillimetre = 100_000;
    private const double MaxGridCoordinate = 1e13;
    private const int CircleSegments = 36;

    internal static SceneGeometry? Create(int id, ModelCatalogOutlineMemberGeometry member)
    {
        const double metres = SectionExtrusionFrame.MetresPerMillimetre;
        var frame = new SectionExtrusionFrame(Vector(member.StartOrigin) * metres, Vector(member.EndOrigin) * metres,
            Vector(member.Axis), Vector(member.SectionXAxis), -Vector(member.SectionYAxis));
        var outline = member.Outline;

        var rings = new Paths64();
        var contours = new List<Vector2d[]>();
        var boundary = outline.OuterCircle is { } circle ? CirclePoints(circle) :
            outline.Boundary.Select(point => new Vector2d(point.X, -point.Y)).ToArray();
        if (!AddRing(boundary, outer: true)) return null;
        foreach (var hole in outline.Holes)
            if (!AddRing(CirclePoints(hole), outer: false)) return null;

        Int128 area = TwiceArea(rings);
        if (area <= 0 || TriangulateCap(rings, area) is not { } cap)
            return null;

        Vector2d[] profile = contours.SelectMany(ring => ring).ToArray();
        Vector3d[] top = profile.Select(point => frame.At(frame.End, point)).ToArray();
        Vector3d[] bottom = profile.Select(point => frame.At(frame.Start, point)).ToArray();
        return ExtrusionMesh.Assemble(id, top, bottom, frame.Axis, contours.Select(ring => ring.Length).ToArray(), cap);

        bool AddRing(Vector2d[] points, bool outer)
        {
            var path = new Path64(points.Length);
            foreach (var point in points)
            {
                double x = point.X * GridUnitsPerMillimetre, y = point.Y * GridUnitsPerMillimetre;
                if (!(Math.Abs(x) <= MaxGridCoordinate && Math.Abs(y) <= MaxGridCoordinate)) return false;
                path.Add(new((long)Math.Round(x), (long)Math.Round(y)));
            }
            Int128 winding = TwiceArea(path);
            if (winding == 0) return false;
            if ((winding > 0) != outer)
            {
                path.Reverse();
                Array.Reverse(points);
            }
            rings.Add(path);
            contours.Add(points);
            return true;
        }
    }

    private static Vector2d[] CirclePoints(ProfileCatalogCircle circle)
    {
        var points = new Vector2d[CircleSegments];
        for (int i = 0; i < points.Length; i++)
        {
            var (sin, cos) = Math.SinCos(i * Math.Tau / CircleSegments);
            points[i] = new(circle.Center.X + circle.Radius * cos, -circle.Center.Y - circle.Radius * sin);
        }
        return points;
    }

    private static Vector3d Vector(ModelVector3D value) => new(value.X, value.Y, value.Z);
}
