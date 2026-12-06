namespace TdbIO.Internal;

internal static partial class BoltReferenceFrameReader
{
    private static ModelBoltFrame? ResolveFromStoredAngleCenters(ModelBolt bolt, ModelVector3D origin, ModelVector3D x,
        PositioningRow position, ProfileCatalogDocument? catalog, out List<PassagePart>? parts)
    {
        parts = null;
        var references = new List<PassageReference>();
        var normals = new List<ModelVector3D>();
        bool hasCenterShift = false;
        foreach (var penetration in bolt.Penetrations)
        {
            // This alternate placement is accepted only when every linked material interval can be checked.
            if (ReadPassageReference(penetration, catalog, useStoredAngleCenter: true) is not { } reference)
                return null;
            references.Add(reference);
            if (reference.Geometry.Angle is not { } angle)
                continue;

            hasCenterShift |= reference.HasCenterShift;
            normals.Add(angle.Member.HeightAxis);
            normals.Add(angle.Member.WidthAxis);
        }
        if (!hasCenterShift)
            return null;

        ModelBoltFrame? result = null;
        foreach (var normal in normals)
        {
            if (!(Math.Abs(x.Dot(normal)) <= AxisTolerance) || normal.Cross(x).Unit() is not { } y)
                continue;

            var z = x.Cross(y);
            var forward = CreateFrame(origin, x, y, z, position);
            var reverse = CreateFrame(origin, x, Negate(y), Negate(z), position);
            bool first = references.All(reference => reference.Matches(forward));
            bool second = references.All(reference => reference.Matches(reverse));
            if (first && second)
                return null;
            if (!first && !second)
                continue;

            var candidate = first ? forward : reverse;
            if (result is { } previous && !Close(previous.AxisZ, candidate.AxisZ))
                return null;
            result ??= candidate;
        }

        if (result.HasValue)
            parts = references.Select(reference => reference.Geometry).DistinctBy(geometry => geometry.Part.Id).ToList();
        return result;
    }
}
