namespace TdbIO.Internal;

internal static class LegacyReferenceProfileResolver
{
    private const double MillimetresPerMetre = 1000;
    private const double Tolerance = 0.1;

    internal static LegacyReferenceCustomProfile? Resolve(LegacyReferenceCustomExtrusion extrusion,
        LegacyReferenceInstance instance, LegacyReferenceMesh mesh)
    {
        if (extrusion.Displacement.Unit() is not { } axisZ) return null;
        var axisY = axisZ.Cross(extrusion.AxisX);
        double determinant = axisY.Dot(axisY);
        if (!double.IsFinite(determinant) || determinant <= 0) return null;
        var reciprocalX = axisY.Cross(axisZ);
        var reciprocalZ = extrusion.AxisX.Cross(axisY);
        double length = extrusion.Displacement.Dot(axisZ);
        if (!double.IsFinite(length)) return null;
        var shift = new ModelVector3D(
            instance.Origin.X - extrusion.Origin.X / MillimetresPerMetre,
            instance.Origin.Y - extrusion.Origin.Y / MillimetresPerMetre,
            instance.Origin.Z - extrusion.Origin.Z / MillimetresPerMetre);

        var local = new ModelVector3D[mesh.Vertices.Count];
        for (int index = 0; index < local.Length; index++)
        {
            var vertex = mesh.Vertices[index];
            var placed = new ModelVector3D(
                shift.X + vertex.X * instance.AxisX.X + vertex.Y * instance.AxisY.X + vertex.Z * instance.AxisZ.X,
                shift.Y + vertex.X * instance.AxisX.Y + vertex.Y * instance.AxisY.Y + vertex.Z * instance.AxisZ.Y,
                shift.Z + vertex.X * instance.AxisX.Z + vertex.Y * instance.AxisY.Z + vertex.Z * instance.AxisZ.Z);
            local[index] = new(placed.Dot(reciprocalX) / determinant * MillimetresPerMetre,
                placed.Dot(axisY) / determinant * MillimetresPerMetre,
                placed.Dot(reciprocalZ) / determinant * MillimetresPerMetre);
        }

        int start = -1, end = -1;
        for (int index = 0; index < mesh.Polygons.Count; index++)
        {
            var contour = mesh.Polygons[index];
            if (contour.OuterContourIndex.HasValue) continue;
            bool atStart = OnPlane(contour, local, 0), atEnd = OnPlane(contour, local, length);
            if (atStart)
            {
                if (atEnd || start >= 0) return null;
                start = index;
            }
            if (atEnd)
            {
                if (end >= 0) return null;
                end = index;
            }
        }

        if (start < 0 || end < 0 ||
            ReadFace(mesh, local, instance.ObjectId, start, 0) is not { } first ||
            ReadFace(mesh, local, instance.ObjectId, end, length) is not { } last)
            return null;
        return RingsMatch(first.Outer, last.Outer) && HolesMatch(first.Holes, last.Holes) ? first : null;
    }

    private static LegacyReferenceCustomProfile? ReadFace(LegacyReferenceMesh mesh, ModelVector3D[] local,
        uint objectId, int face, double depth)
    {
        var holes = new List<IReadOnlyList<LegacyReferenceProfilePoint>>();
        foreach (var polygon in mesh.Polygons)
        {
            if (polygon.OuterContourIndex != face) continue;
            if (!OnPlane(polygon, local, depth)) return null;
            holes.Add(ReadRing(polygon));
        }
        return new(objectId, ReadRing(mesh.Polygons[face]), holes.AsReadOnly());

        IReadOnlyList<LegacyReferenceProfilePoint> ReadRing(LegacyReferencePolygon contour) => Array.AsReadOnly(
            contour.VertexIndices.Select(index => new LegacyReferenceProfilePoint(local[index].X, local[index].Y)).ToArray());
    }

    private static bool OnPlane(LegacyReferencePolygon ring, ModelVector3D[] points, double depth) =>
        ring.VertexIndices.Count >= 3 && ring.VertexIndices.All(index => Math.Abs(points[index].Z - depth) < Tolerance);

    private static bool HolesMatch(IReadOnlyList<IReadOnlyList<LegacyReferenceProfilePoint>> first,
        IReadOnlyList<IReadOnlyList<LegacyReferenceProfilePoint>> last)
    {
        if (first.Count != last.Count) return false;
        var matched = new bool[last.Count];
        foreach (var hole in first)
        {
            int match = -1;
            for (int index = 0; index < last.Count; index++)
            {
                if (!RingsMatch(hole, last[index])) continue;
                if (match >= 0 || matched[index]) return false;
                match = index;
            }
            if (match < 0) return false;
            matched[match] = true;
        }
        return true;
    }

    private static bool RingsMatch(IReadOnlyList<LegacyReferenceProfilePoint> first,
        IReadOnlyList<LegacyReferenceProfilePoint> last)
    {
        if (first.Count != last.Count) return false;
        for (int start = 0; start < last.Count; start++)
            if (SamePoint(first[0], last[start]) && (MatchesFrom(start, 1) || MatchesFrom(start, -1)))
                return true;
        return false;

        bool MatchesFrom(int index, int step)
        {
            for (int position = 1; position < first.Count; position++)
            {
                index += step;
                if (index == last.Count) index = 0;
                else if (index < 0) index = last.Count - 1;
                if (!SamePoint(first[position], last[index])) return false;
            }
            return true;
        }

        static bool SamePoint(LegacyReferenceProfilePoint a, LegacyReferenceProfilePoint b) =>
            Math.Abs(a.X - b.X) < Tolerance && Math.Abs(a.Y - b.Y) < Tolerance;
    }
}
