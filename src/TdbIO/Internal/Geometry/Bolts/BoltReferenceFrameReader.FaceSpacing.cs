namespace TdbIO.Internal;

internal static partial class BoltReferenceFrameReader
{
    private static ModelBoltFrame? ResolveFromFaceSpacing(ModelBolt bolt, ModelVector3D origin, ModelVector3D x,
        PositioningRow position, ProfileCatalogDocument? catalog, out List<PassagePart>? parts)
    {
        parts = null;
        var references = new List<PassageReference>();
        var spacings = new List<FaceSpacing>();
        foreach (var penetration in bolt.Penetrations)
        {
            if (ReadPassageReference(penetration, catalog, spacings) is not { } reference)
                return null;
            references.Add(reference);
        }

        ModelBoltFrame? resolved = null;
        ReadOnlySpan<int> signs = [-1, 1];
        foreach (var spacing in spacings)
        {
            var perpendicular = RelativeTo(spacing.Normal, Scale(x, spacing.Normal.Dot(x)));
            if (perpendicular.Unit() is not { } projectedNormal)
                continue;

            // The endpoints differ only in local Z. Their separation along the face normal
            // fixes one component of the unit Z axis in the plane perpendicular to X.
            double alongNormal = spacing.Thickness / (spacing.Span * spacing.Normal.Dot(projectedNormal));
            if (!(alongNormal > 0 && alongNormal <= 1 + AxisTolerance))
                continue;
            alongNormal = Math.Min(1, alongNormal);
            var projectedTangent = x.Cross(projectedNormal);
            double alongTangent = Math.Sqrt(1 - alongNormal * alongNormal);
            foreach (int normalSign in signs)
            foreach (int tangentSign in signs)
            {
                var z = RelativeTo(Scale(projectedNormal, normalSign * alongNormal),
                    Scale(projectedTangent, tangentSign * alongTangent));
                if (resolved is { } previous && Close(previous.AxisZ, z))
                    continue;

                var frame = CreateFrame(origin, x, z.Cross(x), z, position);
                if (!references.All(reference => reference.Matches(frame)))
                    continue;
                if (resolved.HasValue)
                    return null;
                resolved = frame;
            }
        }

        if (resolved.HasValue)
            parts = references.Select(reference => reference.Geometry).DistinctBy(geometry => geometry.Part.Id).ToList();
        return resolved;
    }

    private static PassageReference? ReadPassageReference(ModelBoltPenetration penetration, ProfileCatalogDocument? catalog,
        List<FaceSpacing>? spacings = null, bool useStoredAngleCenter = false)
    {
        if (penetration.FirstLocalPoint is not { } first || penetration.SecondLocalPoint is not { } second ||
            penetration.First.Part is not { IsCuttingOperand: false } part ||
            first.X != second.X || first.Y != second.Y || !(first.Z - second.Z > FaceTolerance))
            return null;

        double span = first.Z - second.Z;
        if (IsPlateReference(penetration))
        {
            var plate = part.CenteredPlateGeometry!;
            spacings?.Add(new(plate.Normal, plate.Thickness, span));
            return new(new(part, Plate: plate, AllowTiltedPlate: IsConvexPrism(plate)), first, second);
        }
        if (RectangularBoltReference.Read(penetration) is { } rectangle)
        {
            spacings?.AddRange(rectangle.Faces.Select(face => new FaceSpacing(face.Normal, face.Maximum - face.Minimum, span)));
            return new(new(part, Member: rectangle), first, second);
        }
        if (AngleBoltReference.Read(penetration, catalog) is { } angle)
        {
            var placed = useStoredAngleCenter ? angle.WithStoredWidthCenter(part, FaceTolerance) : angle;
            spacings?.Add(new(angle.Member.HeightAxis, angle.Member.Section.Thickness, span));
            spacings?.Add(new(angle.Member.WidthAxis, angle.Member.Section.Thickness, span));
            return new(new(part, Angle: placed), first, second, !Close(angle.Member.StartCorner, placed.Member.StartCorner));
        }
        if (catalog is not null && ISectionBoltReference.Read(penetration, catalog) is { } section)
        {
            spacings?.Add(new(section.Member.HeightAxis, section.Member.Section.FlangeThickness, span));
            spacings?.Add(new(section.Member.WidthAxis, section.Member.Section.WebThickness, span));
            return new(new(part, ISection: section), first, second);
        }
        return null;
    }

    private static bool IsConvexPrism(ModelPlateGeometry plate)
    {
        var face = plate.NegativeFace;
        if (face.Count != plate.PositiveFace.Count)
            return false;

        var thicknessVector = Scale(plate.Normal, plate.Thickness);
        for (int i = 0; i < face.Count; i++)
        {
            if (!Close(RelativeTo(plate.PositiveFace[i], face[i]), thicknessVector) ||
                RelativeTo(face[(i + 1) % face.Count], face[i]).Unit() is not { } edge)
                return false;

            bool positive = false, negative = false;
            foreach (var vertex in face)
            {
                double side = edge.Cross(RelativeTo(vertex, face[i])).Dot(plate.Normal);
                positive |= side > FaceTolerance;
                negative |= side < -FaceTolerance;
            }
            if (positive == negative)
                return false;
        }
        return true;
    }

    private static bool Close(ModelVector3D a, ModelVector3D b) =>
        double.Hypot(double.Hypot(a.X - b.X, a.Y - b.Y), a.Z - b.Z) <= FaceTolerance;

    private static ModelVector3D Scale(ModelVector3D v, double s) => new(v.X * s, v.Y * s, v.Z * s);

    private readonly record struct FaceSpacing(ModelVector3D Normal, double Thickness, double Span);

    private readonly record struct PassageReference(PassagePart Geometry, ModelVector3D FirstPoint, ModelVector3D SecondPoint,
        bool HasCenterShift = false)
    {
        internal bool Matches(ModelBoltFrame frame)
        {
            var axisOrigin = FirstPoint with { Z = 0 };
            var first = frame.ToModelPoint(FirstPoint);
            var second = frame.ToModelPoint(SecondPoint);
            if (Geometry.Plate is { } plate)
                return IntersectPlate(frame, axisOrigin, plate, Geometry.AllowTiltedPlate) is { } ends &&
                    Close(ends.First, first) && Close(ends.Second, second);
            if (Geometry.Member is { } rectangle)
                return rectangle.Intersect(frame, axisOrigin, FaceTolerance) is { } ends &&
                    Close(ends.First, first) && Close(ends.Second, second);
            var segments = Geometry.Angle?.Intersect(frame, axisOrigin, FaceTolerance) ??
                Geometry.ISection!.Intersect(frame, axisOrigin, FaceTolerance);
            return segments.Any(segment => Close(segment.First, first) && Close(segment.Second, second));
        }
    }
}
