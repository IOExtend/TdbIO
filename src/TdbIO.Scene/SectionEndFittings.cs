using IOScene;

namespace TdbIO.Scene;

internal static class SectionEndFittings
{
    private const double PositionToleranceMetres = 1e-9;
    private const double DirectionTolerance = 1e-8;

    internal static void Apply(SceneGeometry geometry, ModelPart part, ModelPoint start, ModelPoint end)
    {
        if (!part.PlaneOperations.Any(operation => operation.IsFitting) ||
            SectionExtrusionFrame.Create(part, start, end) is not { } frame ||
            geometry.Normals is not { } originalNormals)
            return;

        Vector3d axis = frame.Axis;
        double middle = Vector3d.Dot(frame.End - frame.Start, axis) / 2;
        EndFitting first = default, last = default;
        foreach (var operation in part.PlaneOperations)
        {
            if (!operation.IsFitting) continue;
            var normal = new Vector3d(operation.Normal.X, operation.Normal.Y, operation.Normal.Z);
            double forward = Vector3d.Dot(normal, axis);
            if (Math.Abs(forward) <= DirectionTolerance) continue;
            var origin = new Vector3d(operation.Origin.X, operation.Origin.Y, operation.Origin.Z)
                * SectionExtrusionFrame.MetresPerMillimetre;
            var plane = new EndPlane(origin, forward > 0 ? normal : -normal, Math.Abs(forward));
            double station = plane.AlongAxisFrom(frame.Start);
            if (!double.IsFinite(station) || Math.Abs(station - middle) <= PositionToleranceMetres) return;
            if (station < middle) first = first.Add(plane);
            else last = last.Add(plane);
        }
        EndPlane? firstPlane = first.Resolved, lastPlane = last.Resolved;
        if (firstPlane is null && lastPlane is null) return;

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

    private readonly record struct EndPlane(Vector3d Origin, Vector3d Normal, double AxisProjection)
    {
        internal double AlongAxisFrom(Vector3d point) => Vector3d.Dot(Origin - point, Normal) / AxisProjection;

        internal bool CoincidesWith(EndPlane other)
        {
            const double planeAngleTolerance = 1e-10;
            Vector3d cross = Vector3d.Cross(Normal, other.Normal);
            Vector3d offset = other.Origin - Origin;
            return Vector3d.Dot(cross, cross) <= planeAngleTolerance * planeAngleTolerance &&
                Math.Abs(Vector3d.Dot(offset, Normal)) <= PositionToleranceMetres &&
                Math.Abs(Vector3d.Dot(offset, other.Normal)) <= PositionToleranceMetres;
        }
    }

    private readonly record struct EndFitting(EndPlane? Plane, bool Conflicts)
    {
        internal EndPlane? Resolved => Conflicts ? null : Plane;

        internal EndFitting Add(EndPlane plane) => Plane is { } previous
            ? this with { Conflicts = Conflicts || !previous.CoincidesWith(plane) }
            : new(plane, false);
    }
}
