using IOScene;

namespace TdbIO.Scene;

internal static class SectionEndFittings
{
    private const double PositionToleranceMetres = 1e-9;
    private const double DirectionTolerance = 1e-8;

    internal static void Apply(SceneGeometry geometry, ModelPart part, ModelPoint start, ModelPoint end)
    {
        if (!part.PlaneOperations.Any(operation => operation.IsFitting) ||
            part.ResolveEndFittings() is not { } fittings || fittings is { Start: null, End: null } ||
            SectionExtrusionFrame.Create(part, start, end) is not { } frame ||
            geometry.Normals is not { } originalNormals)
            return;

        Vector3d axis = frame.Axis;
        var firstPlane = EndPlane.Create(fittings.Start, axis);
        var lastPlane = EndPlane.Create(fittings.End, axis);

        // Every vertex of a straight extrusion belongs to one of two section rings.
        double[] stations = geometry.Vertices.Select(point => Vector3d.Dot(point - frame.Start, axis)).ToArray();
        double firstStation = stations.Min(), lastStation = stations.Max();
        if (!(lastStation - firstStation >= 1e-6)) return;

        var vertices = new Vector3d[stations.Length];
        var normals = new Vector3d[stations.Length];
        bool moved = false;
        for (int i = 0; i < stations.Length; i++)
        {
            bool atStart = Math.Abs(stations[i] - firstStation) <= PositionToleranceMetres;
            if (!atStart && Math.Abs(stations[i] - lastStation) > PositionToleranceMetres) return;

            Vector3d point = geometry.Vertices[i];
            double toStart = firstPlane?.AlongAxisFrom(point) ?? (firstStation - stations[i]);
            double toEnd = lastPlane?.AlongAxisFrom(point) ?? (lastStation - stations[i]);
            // The separation of the two new faces is affine on the section. Its minimum
            // occurs at a boundary vertex, including when the section has an inner contour.
            if (!double.IsFinite(toStart) || !double.IsFinite(toEnd) || !(toEnd - toStart >= 1e-6)) return;

            EndPlane? plane = atStart ? firstPlane : lastPlane;
            Vector3d originalNormal = originalNormals[i];
            if (plane is not { } endPlane)
            {
                vertices[i] = point;
                normals[i] = originalNormal;
                continue;
            }

            double shift = atStart ? toStart : toEnd;
            vertices[i] = point + axis * shift;
            bool cap = Math.Abs(Vector3d.Dot(originalNormal, axis)) >= 1 - DirectionTolerance;
            normals[i] = cap ? (atStart ? -endPlane.Normal : endPlane.Normal) : originalNormal;
            moved |= Math.Abs(shift) > PositionToleranceMetres;
        }
        if (!moved) return;
        geometry.Vertices = vertices;
        geometry.Normals = normals;
    }

    internal static bool TryFitTaperedRings(ModelPart part, SectionExtrusionFrame frame, Vector3d[] near, Vector3d[] far,
        out Vector3d nearNormal, out Vector3d farNormal)
    {
        nearNormal = farNormal = frame.Axis;
        if (part.ResolveEndFittings() is not { } fittings) return false;
        var first = EndPlane.Create(fittings.Start, frame.Axis);
        var last = EndPlane.Create(fittings.End, frame.Axis);
        if (first is null && last is null) return true;
        nearNormal = first?.Normal ?? frame.Axis;
        farNormal = last?.Normal ?? frame.Axis;
        double length = (frame.End - frame.Start).Length;

        // Follow each sloping edge of the loft to the fitting plane.
        for (int i = 0; i < near.Length; i++)
        {
            Vector3d from = near[i], direction = far[i] - from;
            double a = first?.AlongEdgeFrom(from, direction) ?? 0;
            double b = last?.AlongEdgeFrom(from, direction) ?? 1;
            if (!double.IsFinite(a) || !double.IsFinite(b) || !((b - a) * length >= 1e-6))
                return false;
            if (first.HasValue) near[i] = from + direction * a;
            if (last.HasValue) far[i] = from + direction * b;
        }
        return true;
    }

    private readonly record struct EndPlane(Vector3d Origin, Vector3d Normal, double AxisProjection)
    {
        internal static EndPlane? Create(ModelPlaneOperation? operation, Vector3d axis)
        {
            if (operation is null) return null;
            var normal = new Vector3d(operation.Normal.X, operation.Normal.Y, operation.Normal.Z);
            double forward = Vector3d.Dot(normal, axis);
            var origin = new Vector3d(operation.Origin.X, operation.Origin.Y, operation.Origin.Z)
                * SectionExtrusionFrame.MetresPerMillimetre;
            return new(origin, forward > 0 ? normal : -normal, Math.Abs(forward));
        }

        internal double AlongAxisFrom(Vector3d point) => Vector3d.Dot(Origin - point, Normal) / AxisProjection;

        internal double AlongEdgeFrom(Vector3d point, Vector3d direction)
        {
            double advance = Vector3d.Dot(direction, Normal);
            return advance > DirectionTolerance * direction.Length
                ? Vector3d.Dot(Origin - point, Normal) / advance
                : double.NaN;
        }
    }
}
