namespace TdbIO.Internal;

internal static class CatalogOutlineMemberReader
{
    internal static ProfileCatalogOutline? Resolve(ModelPart part, ProfileCatalogDocument? catalog)
    {
        if (part.CatalogOutlinePosition is not { } position || part.LocalFrame is not { } frame ||
            part.StartPoint is not { } start || catalog is null || !catalog.TryGetOutline(part.Profile, out var outline))
            return null;

        ModelVector3D x = frame.Axes.FirstDirection, y = frame.Axes.SecondDirection;
        var z = new ModelVector3D(x.Y * y.Z - x.Z * y.Y, x.Z * y.X - x.X * y.Z, x.X * y.Y - x.Y * y.X);
        double lengthY = double.Hypot(double.Hypot(y.X, y.Y), y.Z);
        double lengthZ = double.Hypot(double.Hypot(z.X, z.Y), z.Z);
        if (!(lengthY > 0 && lengthZ > 0 && double.IsFinite(lengthY) && double.IsFinite(lengthZ)))
            return null;

        // K10 already includes the cross-section shift from the K13 reference point.
        double h = position.HeightFactor * outline.Dimensions.Height / lengthY;
        double w = position.WidthFactor * outline.Dimensions.Width / lengthZ;
        double dx = frame.Origin.X - start.X - y.X * h - z.X * w;
        double dy = frame.Origin.Y - start.Y - y.Y * h - z.Y * w;
        double dz = frame.Origin.Z - start.Z - y.Z * h - z.Z * w;
        return double.Hypot(double.Hypot(dx, dy), dz) <= 0.001 ? outline : null;
    }

    internal static ModelCatalogOutlineMemberGeometry? ResolveMember(ModelPart part, ProfileCatalogDocument? catalog)
    {
        if (Resolve(part, catalog) is not { } outline || part.LocalFrame is not { } local ||
            StraightMemberFrameReader.ReadReferenceFrame(part) is not { } frame)
            return null;

        var origin = new ModelVector3D(local.Origin.X, local.Origin.Y, local.Origin.Z);
        var end = new ModelVector3D(origin.X + (frame.End.X - frame.Start.X),
            origin.Y + (frame.End.Y - frame.Start.Y), origin.Z + (frame.End.Z - frame.Start.Z));

        // The section catalogue measures positive Y toward the saved K10 height direction.
        var sectionY = new ModelVector3D(-frame.HeightAxis.X, -frame.HeightAxis.Y, -frame.HeightAxis.Z);
        return new(outline, origin, end, frame.Axis, frame.WidthAxis, sectionY);
    }
}
