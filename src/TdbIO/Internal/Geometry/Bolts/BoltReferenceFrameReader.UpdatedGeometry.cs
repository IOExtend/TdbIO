namespace TdbIO.Internal;

internal static partial class BoltReferenceFrameReader
{
    private static ModelBoltFrame? ResolveFromUpdatedPlate(ModelBolt bolt, ModelVector3D origin, ModelVector3D x,
        PositioningRow position, out List<PassagePart>? parts)
    {
        parts = null;
        if (bolt.HoleCreationTimeIds is not { Earliest: > 0 } times || ReadPlateAndRectangle(bolt) is not { } pair)
            return null;

        var (a, b) = pair;
        var (plate, section) = a.Geometry.Plate is not null ? (a, b) : (b, a);
        if (plate.Geometry is not { Plate: { } geometry, AllowTiltedPlate: true } ||
            plate.Geometry.Part.LocalAxesCreationTimeId is not long plateTime || plateTime <= times.Latest ||
            section.Geometry.Part.LocalAxesCreationTimeId is not long sectionTime ||
            sectionTime <= 0 || sectionTime >= times.Earliest)
            return null;

        // The current plate axes were inserted after the saved hole boundaries.
        // The older rectangular section must determine the bolt direction on its own.
        var candidates = FindBoundaryCandidates([section], origin, x, position);
        if (candidates.Count == 0 ||
            ResolvePerpendicularSectionPassage(section.Geometry.Member!, candidates, origin, x,
                position, section.Matches) is not { } frame ||
            IntersectPlate(frame, plate.FirstPoint with { Z = 0 }, geometry, allowTilted: true) is null)
            return null;

        parts = [a.Geometry, b.Geometry];
        return frame;
    }

    private static ModelBoltFrame? ResolveFromUpdatedRectangle(ModelBolt bolt, ModelVector3D origin, ModelVector3D x,
        PositioningRow position, ProfileCatalogDocument? catalog, out List<PassagePart>? parts)
    {
        parts = null;
        if (catalog is null || bolt.HoleCreationTimeIds is not { Earliest: > 0 } times ||
            bolt.Penetrations is not [var first, var second] ||
            ReadPassageReference(first, catalog) is not { } a || ReadPassageReference(second, catalog) is not { } b)
            return null;

        var (section, rectangle) = a.Geometry.ISection is not null ? (a, b) : (b, a);
        if (section.Geometry.ISection is not { } iSection ||
            rectangle.Geometry.Member is not { } member ||
            rectangle.Geometry.Part.PositioningCreationTimeId is not long rectangleTime || rectangleTime <= times.Latest ||
            section.Geometry.Part.LocalAxesCreationTimeId is not long axesTime || axesTime <= 0 || axesTime >= times.Earliest ||
            section.Geometry.Part.PositioningCreationTimeId is not long sectionTime || sectionTime <= 0 || sectionTime >= times.Earliest)
            return null;

        // A complete passage with the exact web thickness fixes the direction normal to the web.
        double webSpan = section.FirstPoint.Z - section.SecondPoint.Z;
        if (Math.Abs(webSpan - iSection.Member.Section.WebThickness) > SectionSpanTolerance)
            return null;

        var frame = ResolveCandidates(origin, x, position, [iSection.Member.WidthAxis],
            candidate => iSection.Matches(candidate, FaceTolerance, AxisTolerance));
        if (!frame.HasValue && section.Geometry.Part.PartRecordTimeId > times.Latest &&
            rectangle.Geometry.Part.LocalAxesCreationTimeId is long rectangleAxes &&
            rectangleAxes > 0 && rectangleAxes < times.Earliest)
            frame = ResolveFromRetainedSectionSpans(section, rectangle, origin, x, position);

        if (frame is not { } resolved ||
            member.Intersect(resolved, rectangle.FirstPoint with { Z = 0 }, FaceTolerance) is null)
            return null;

        parts = [a.Geometry, b.Geometry];
        return resolved;
    }

    private static ModelBoltFrame? ResolveFromRetainedSectionSpans(PassageReference section, PassageReference rectangle,
        ModelVector3D origin, ModelVector3D x, PositioningRow position)
    {
        var web = section.Geometry.ISection!;
        var member = rectangle.Geometry.Member!;
        double webSpan = web.Member.Section.WebThickness;
        double memberSpan = rectangle.FirstPoint.Z - rectangle.SecondPoint.Z;
        var webNormal = web.Member.WidthAxis;
        var normals = member.Faces.Where(face => face.Minimum < 0 &&
            Math.Abs(memberSpan - (face.Maximum - face.Minimum)) <= SectionSpanTolerance &&
            (Close(face.Normal, webNormal) || Close(face.Normal, Negate(webNormal)))).Select(face => face.Normal);

        // The axes predate the holes and both saved spans are full section widths. The current
        // footprints must select one of the two orientations and still cross both full widths.
        return ResolveCandidates(origin, x, position, normals, candidate =>
            web.Intersect(candidate, section.FirstPoint with { Z = 0 }, FaceTolerance) is [var iPassage] &&
            Close(iPassage.First, Translate(iPassage.Second, candidate.AxisZ, webSpan)) &&
            member.Intersect(candidate, rectangle.FirstPoint with { Z = 0 }, FaceTolerance) is { } rPassage &&
            Close(rPassage.First, Translate(rPassage.Second, candidate.AxisZ, memberSpan)));
    }

    private static ModelBoltFrame? ResolveFromUpdatedISection(ModelBolt bolt, ModelVector3D origin, ModelVector3D x,
        PositioningRow position, ProfileCatalogDocument? catalog, out List<PassagePart>? parts)
    {
        parts = null;
        if (catalog is null || bolt.HoleCreationTimeIds is not { Earliest: > 0 } times ||
            bolt.Penetrations is not [var first, var second, var third] ||
            ReadPassageReference(first, catalog, useStoredAngleCenter: true) is not { } a ||
            ReadPassageReference(second, catalog, useStoredAngleCenter: true) is not { } b ||
            ReadPassageReference(third, catalog, useStoredAngleCenter: true) is not { } c)
            return null;

        PassageReference[] references = [a, b, c];
        var angles = references.Where(reference => reference.Geometry.Angle is not null).ToArray();
        if (angles is not [var firstAngle, var secondAngle] ||
            firstAngle.Geometry.Part.Id == secondAngle.Geometry.Part.Id ||
            angles.Any(angle => angle.Geometry.Part.PartRecordTimeId <= 0 ||
                angle.Geometry.Part.PartRecordTimeId >= times.Earliest) ||
            references.Single(reference => reference.Geometry.Angle is null) is not
                { Geometry: { ISection: { } iSection } } section ||
            section.Geometry.Part.PartRecordTimeId <= times.Latest)
            return null;

        var member = firstAngle.Geometry.Angle!.Member;
        double span = section.FirstPoint.Z - section.SecondPoint.Z;
        if (Math.Abs(span - iSection.Member.Section.WebThickness) > SectionSpanTolerance ||
            ResolveCandidates(origin, x, position, [member.HeightAxis, member.WidthAxis],
                candidate => angles.All(angle => angle.Geometry.Angle!.Matches(candidate, FaceTolerance, AxisTolerance))) is not { } frame ||
            iSection.Intersect(frame, section.FirstPoint with { Z = 0 }, FaceTolerance) is not [var web] ||
            !Close(web.First, Translate(web.Second, frame.AxisZ, span)))
            return null;

        parts = [a.Geometry, b.Geometry, c.Geometry];
        return frame;
    }
}
