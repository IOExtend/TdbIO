namespace TdbIO.Internal;

internal static partial class BoltReferenceFrameReader
{
    private const double FaceTolerance = 1e-5;
    private const double AxisTolerance = 1e-6;

    public static ModelBoltFrame? Resolve(ModelBolt bolt, ProfileCatalogDocument? catalog = null) =>
        Resolve(bolt, allowSectionMembers: true, catalog, out _);

    public static IReadOnlyList<ModelBoltPlatePassage> ResolvePlatePassages(ModelBolt bolt) =>
        EnumeratePassages(bolt, includeSectionMembers: false, catalog: null)
            .Select(pass => new ModelBoltPlatePassage(pass.Index, pass.Part, pass.Segment.First, pass.Segment.Second))
            .ToList().AsReadOnly();

    public static IReadOnlyList<ModelBoltBasePassage> ResolveBasePassages(ModelBolt bolt, ProfileCatalogDocument? catalog = null) =>
        EnumeratePassages(bolt, includeSectionMembers: true, catalog)
            .Select(pass => new ModelBoltBasePassage(pass.Index, pass.Part, pass.Segment.First, pass.Segment.Second))
            .ToList().AsReadOnly();

    internal static IReadOnlyList<ModelBoltPassage> ResolvePassages(ModelBolt bolt, ProfileCatalogDocument? catalog) =>
        EnumerateResolvedPassages(bolt, catalog).Select(result => result.Passage).ToList().AsReadOnly();

    private static IEnumerable<(ModelBoltPassage Passage, ModelBoltFrame Frame,
        ModelVector3D? FirstFaceNormal, ModelVector3D? SecondFaceNormal)> EnumerateResolvedPassages(
        ModelBolt bolt, ProfileCatalogDocument? catalog)
    {
        bool hasBasePassages = false;
        foreach (var (index, part, segment, frame) in EnumeratePassages(bolt, includeSectionMembers: true, catalog,
            includeNominalPassages: true))
        {
            hasBasePassages = true;
            yield return (new(index, part, segment.First, segment.Second, segment.Source), frame,
                segment.FirstFaceNormal, segment.SecondFaceNormal);
        }
        if (hasBasePassages) yield break;

        foreach (var (split, frame, firstNormal, secondNormal) in EnumerateSplitPlatePassages(bolt))
            yield return (new(split.PatternPointIndex, split.Part, split.Start, split.End, ModelBoltPassageSource.SplitPlate),
                frame, firstNormal, secondNormal);
    }

    private static IEnumerable<(int Index, ModelPart Part, BoltFacePassage Segment, ModelBoltFrame Frame)> EnumeratePassages(
        ModelBolt bolt, bool includeSectionMembers, ProfileCatalogDocument? catalog, bool includeNominalPassages = false)
    {
        if (bolt.StoredPointList?.Points is not { Count: > 0 } points ||
            Resolve(bolt, includeSectionMembers, catalog, out var verifiedParts) is not { } frame)
            yield break;

        var parts = verifiedParts ?? ReadPassageParts(bolt, frame, includeSectionMembers, catalog);
        var slots = includeNominalPassages ? ReadSlotSettings(bolt) : null;
        if (includeSectionMembers)
            parts.AddRange(ReadBentPlatePassageParts(bolt, frame));
        for (int index = 0; index < points.Count; index++)
        {
            var point = points[index];
            if (point is not { Code: 0, Position.Z: 0 } || point.Parameters != default)
                continue;

            foreach (var (part, plate, member, angle, iSection, allowTiltedPlate, allowBentPlateCrease) in parts)
            {
                if (angle is not null)
                {
                    foreach (var angleSegment in angle.Intersect(frame, point.Position, FaceTolerance))
                        yield return (index, part, angleSegment, frame);
                    continue;
                }

                if (iSection is not null)
                {
                    bool limitSlotToReference = slots?.GetValueOrDefault(part.Id).TryGetCenteredSlot(out _, out _) == true;
                    foreach (var iSegment in iSection.Intersect(frame, point.Position, FaceTolerance,
                        includeNominalPassages: includeNominalPassages, limitSlotToReference: limitSlotToReference))
                        yield return (index, part, iSegment, frame);
                    continue;
                }

                var segment = plate is null ? member?.Intersect(frame, point.Position, FaceTolerance) :
                    IntersectPlate(frame, point.Position, plate, allowTiltedPlate,
                        creasePlate: includeNominalPassages && allowBentPlateCrease ? part.BentPlateGeometry : null);
                if (segment is { } ends)
                    yield return (index, part, ends, frame);
            }
        }
    }

    private static List<PassagePart> ReadPassageParts(
        ModelBolt bolt, ModelBoltFrame frame, bool includeSectionMembers, ProfileCatalogDocument? catalog)
    {
        var parts = new List<PassagePart>();
        var includedIds = new HashSet<int>();
        var slotSettings = catalog is null ? null : ReadSlotSettings(bolt);
        foreach (var reference in bolt.Penetrations)
        {
            if (reference.First.Part is not { IsCuttingOperand: false } part || includedIds.Contains(part.Id))
                continue;

            // The resolved frame already agrees with every available straight plate reference.
            if (IsPlateReference(reference))
                parts.Add(new(part, Plate: part.CenteredPlateGeometry));
            else if (includeSectionMembers && RectangularBoltReference.Read(reference) is { } member &&
                member.Matches(frame, FaceTolerance, AxisTolerance))
                parts.Add(new(part, Member: member));
            else if (includeSectionMembers && AngleBoltReference.Read(reference, catalog) is { } angle &&
                angle.Matches(frame, FaceTolerance, AxisTolerance))
                parts.Add(new(part, Angle: angle));
            else if (catalog is not null &&
                ReadISectionReference(bolt, reference, catalog, slotSettings) is { } iSection &&
                iSection.Matches(frame, FaceTolerance, AxisTolerance))
                parts.Add(new(part, ISection: iSection));
            else
                continue;

            includedIds.Add(part.Id);
        }
        return parts;
    }

    private readonly record struct PassagePart(ModelPart Part, ModelPlateGeometry? Plate = null,
        RectangularBoltReference? Member = null, AngleBoltReference? Angle = null, ISectionBoltReference? ISection = null,
        bool AllowTiltedPlate = false, bool AllowBentPlateCrease = false);

    private static bool IsPlateReference(ModelBoltPenetration passage) =>
        passage.FirstLocalPoint.HasValue && passage.SecondLocalPoint.HasValue &&
        passage.First.Part?.CenteredPlateGeometry is
            { ChamferCrossing: null, Arcs.Count: 0, PositiveFace.Count: >= 3, NegativeFace.Count: >= 3 };

    private static ModelBoltFrame? Resolve(ModelBolt bolt, bool allowSectionMembers, ProfileCatalogDocument? catalog,
        out List<PassagePart>? verifiedParts)
    {
        verifiedParts = null;
        if (bolt.StoredPositioning is not { SupportsBoltPlanarOffsets: true } position ||
            !float.IsFinite(position.DepthOffset) ||
            bolt.FirstPoint is not { } first || bolt.SecondPoint is not { } second ||
            new ModelVector3D(second.X - first.X, second.Y - first.Y, second.Z - first.Z).Unit() is not { } x)
            return null;

        var plates = bolt.Penetrations.Where(IsPlateReference).ToArray();
        var origin = new ModelVector3D(first.X, first.Y, first.Z);
        var frame = ResolveWithoutCatalog(bolt, plates, origin, x, position, allowSectionMembers) ??
            (catalog is null ? null : ResolveWithCatalog(bolt, plates, origin, x, position, catalog));
        if (frame.HasValue || !allowSectionMembers)
            return frame;
        return ResolveFromFaceSpacing(bolt, origin, x, position, catalog, out verifiedParts) ??
            ResolveFromStoredAngleCenters(bolt, origin, x, position, catalog, out verifiedParts) ??
            ResolveFromBoundaryPlanes(bolt, origin, x, position, out verifiedParts) ??
            ResolveFromRoundHoleExtent(bolt, origin, x, position, out verifiedParts) ??
            ResolveFromUpdatedPlate(bolt, origin, x, position, out verifiedParts) ??
            ResolveFromUpdatedRectangle(bolt, origin, x, position, catalog, out verifiedParts) ??
            ResolveFromUpdatedISection(bolt, origin, x, position, catalog, out verifiedParts) ??
            ResolveFromBentPlate(bolt, origin, x, position, plates);
    }

    private static ModelBoltFrame? ResolveWithoutCatalog(ModelBolt bolt, ModelBoltPenetration[] plates,
        ModelVector3D origin, ModelVector3D x, PositioningRow position, bool allowSectionMembers)
    {
        if (plates.Length != 0)
            return ResolveCandidates(origin, x, position, [plates[0].First.Part!.CenteredPlateGeometry!.Normal],
                frame => plates.All(pass => Matches(frame, pass)));

        if (!allowSectionMembers)
            return null;

        var members = bolt.Penetrations.Select(RectangularBoltReference.Read).OfType<RectangularBoltReference>().ToArray();
        if (members.Length != 0)
            return ResolveCandidates(origin, x, position, members[0].Faces.Select(face => face.Normal),
                frame => members.All(member => member.Matches(frame, FaceTolerance, AxisTolerance)));

        var angles = bolt.Penetrations.Select(AngleBoltReference.Read).OfType<AngleBoltReference>().ToArray();
        if (angles.Length == 0)
            return null;

        var section = angles[0].Member;
        return ResolveCandidates(origin, x, position, [section.HeightAxis, section.WidthAxis],
            frame => angles.All(angle => angle.Matches(frame, FaceTolerance, AxisTolerance)));
    }

    private static ModelBoltFrame? ResolveWithCatalog(ModelBolt bolt, ModelBoltPenetration[] plates,
        ModelVector3D origin, ModelVector3D x, PositioningRow position, ProfileCatalogDocument catalog)
    {
        var slotSettings = ReadSlotSettings(bolt);
        var sections = bolt.Penetrations.Select(pass => ReadISectionReference(bolt, pass, catalog, slotSettings))
            .OfType<ISectionBoltReference>().ToArray();
        var angles = bolt.Penetrations.Select(pass => AngleBoltReference.Read(pass, catalog)).OfType<AngleBoltReference>().ToArray();
        if (sections.Length == 0 && angles.Length == 0)
            return null;

        var members = bolt.Penetrations.Select(RectangularBoltReference.Read).OfType<RectangularBoltReference>().ToArray();
        ModelVector3D[] normals = sections.Length == 0
            ? [angles[0].Member.HeightAxis, angles[0].Member.WidthAxis]
            : [sections[0].Member.HeightAxis, sections[0].Member.WidthAxis];
        return ResolveCandidates(origin, x, position, normals,
            frame => sections.All(item => item.Matches(frame, FaceTolerance, AxisTolerance)) &&
                plates.All(pass => Matches(frame, pass)) &&
                members.All(member => member.Matches(frame, FaceTolerance, AxisTolerance)) &&
                angles.All(angle => angle.Matches(frame, FaceTolerance, AxisTolerance)));
    }

    private static ISectionBoltReference? ReadISectionReference(ModelBolt bolt, ModelBoltPenetration reference,
        ProfileCatalogDocument catalog, Dictionary<int, BoltHoleSettingsRow>? slots)
    {
        var section = ISectionBoltReference.Read(reference, catalog, bolt.StoredAttributes?.RoundHoleDiameter);
        if (section is null || slots?.GetValueOrDefault(reference.First.PartId).TryGetCenteredSlot(out _, out _) != true)
            return section;

        return section.WithFullWidthSlot(bolt.Penetrations.Where(pair => pair.First.PartId == reference.First.PartId));
    }

    private static ModelBoltFrame? ResolveCandidates(ModelVector3D origin, ModelVector3D x, PositioningRow position,
        IEnumerable<ModelVector3D> normals, Func<ModelBoltFrame, bool> matches)
    {
        ModelBoltFrame? result = null;
        foreach (var normal in normals)
        {
            if (!(Math.Abs(x.Dot(normal)) <= AxisTolerance) || normal.Cross(x).Unit() is not { } y)
                continue;

            var z = x.Cross(y);
            var forward = CreateFrame(origin, x, y, z, position);
            var reverse = CreateFrame(origin, x, Negate(y), Negate(z), position);
            bool forwardMatches = matches(forward), reverseMatches = matches(reverse);
            if (forwardMatches && reverseMatches || result.HasValue && (forwardMatches || reverseMatches))
                return null;
            if (forwardMatches || reverseMatches)
                result = forwardMatches ? forward : reverse;
        }
        return result;
    }

    private static ModelBoltFrame CreateFrame(ModelVector3D origin, ModelVector3D x, ModelVector3D y, ModelVector3D z,
        PositioningRow position)
    {
        var axes = new ModelBoltFrame(origin, x, y, z);
        return axes with { Origin = axes.ToModelPoint(new(position.Field4, position.PlaneOffset, position.DepthOffset)) };
    }

    private static ModelVector3D Negate(ModelVector3D v) => new(-v.X, -v.Y, -v.Z);

    private static bool Matches(ModelBoltFrame frame, ModelBoltPenetration pass) =>
        Matches(frame, pass, pass.First.Part!.CenteredPlateGeometry!);

    private static bool Matches(ModelBoltFrame frame, ModelBoltPenetration pass, ModelPlateGeometry plate,
        double planeTolerance = FaceTolerance)
    {
        if (!(Math.Abs(Math.Abs(frame.AxisZ.Dot(plate.Normal)) - 1) <= AxisTolerance))
            return false;

        var a = frame.ToModelPoint(pass.FirstLocalPoint!.Value);
        var b = frame.ToModelPoint(pass.SecondLocalPoint!.Value);
        return OnFace(a, plate.NegativeFace, plate.Normal, frame, planeTolerance: planeTolerance) &&
            OnFace(b, plate.PositiveFace, plate.Normal, frame, planeTolerance: planeTolerance) ||
            OnFace(a, plate.PositiveFace, plate.Normal, frame, planeTolerance: planeTolerance) &&
            OnFace(b, plate.NegativeFace, plate.Normal, frame, planeTolerance: planeTolerance);
    }

    private static BoltFacePassage? IntersectPlate(
        ModelBoltFrame frame, ModelVector3D point, ModelPlateGeometry plate, bool allowTilted = false,
        double edgeTolerance = FaceTolerance, ModelBentPlateGeometry? creasePlate = null)
    {
        var normal = plate.Normal;
        // The projected boundary moves by at most this amount between the two faces.
        // Keep the entire axis segment inside the plate, including for a concave contour.
        double lateralShift = plate.Thickness * double.Hypot(normal.Dot(frame.AxisX), normal.Dot(frame.AxisY));
        if (!allowTilted && !(lateralShift <= FaceTolerance))
            return null;

        var origin = frame.ToModelPoint(point);
        double alignment = frame.AxisZ.Dot(normal);
        if (Math.Abs(alignment) <= AxisTolerance)
            return null;
        double negativeZ = RelativeTo(plate.NegativeFace[0], origin).Dot(normal) / alignment;
        double positiveZ = RelativeTo(plate.PositiveFace[0], origin).Dot(normal) / alignment;
        var negative = frame.ToModelPoint(point with { Z = negativeZ });
        var positive = frame.ToModelPoint(point with { Z = positiveZ });
        if (negativeZ == positiveZ ||
            !OnFace(positive, plate.PositiveFace, normal, frame, requireInterior: true, edgeTolerance))
            return null;

        bool atCrease = !OnFace(negative, plate.NegativeFace, normal, frame, requireInterior: true, edgeTolerance);
        if (atCrease && (creasePlate is null || !IsInsideBentPlateCrease(negative, creasePlate, plate)))
            return null;

        var source = atCrease ? ModelBoltPassageSource.BentPlateCrease : ModelBoltPassageSource.BaseGeometry;
        return positiveZ > negativeZ ? new(positive, negative, normal, normal, source) :
            new(negative, positive, normal, normal, source);
    }

    private static bool OnFace(ModelVector3D point, IReadOnlyList<ModelVector3D> face, ModelVector3D normal,
        ModelBoltFrame frame, bool requireInterior = false, double edgeTolerance = FaceTolerance,
        double planeTolerance = FaceTolerance)
    {
        var displacement = RelativeTo(face[0], point);
        if (!(Math.Abs(displacement.Dot(normal)) <= planeTolerance))
            return false;

        bool inside = false;
        var previous = RelativeTo(face[^1], point);
        foreach (var vertex in face)
        {
            var current = RelativeTo(vertex, point);
            double x1 = previous.Dot(frame.AxisX), y1 = previous.Dot(frame.AxisY);
            double x2 = current.Dot(frame.AxisX), y2 = current.Dot(frame.AxisY);
            if (requireInterior && IsNearEdge(x1, y1, x2, y2, edgeTolerance))
                return false;
            if ((y1 > 0) != (y2 > 0) && x1 - y1 * (x2 - x1) / (y2 - y1) > FaceTolerance)
                inside = !inside;
            previous = current;
        }
        return inside;
    }

    private static bool IsNearEdge(double x1, double y1, double x2, double y2, double tolerance = FaceTolerance)
    {
        double dx = x2 - x1, dy = y2 - y1;
        double lengthSquared = dx * dx + dy * dy;
        double t = lengthSquared > 0 ? Math.Clamp(-(x1 * dx + y1 * dy) / lengthSquared, 0, 1) : 0;
        return double.Hypot(x1 + t * dx, y1 + t * dy) <= tolerance;
    }

    private static ModelVector3D RelativeTo(ModelVector3D point, ModelVector3D origin) =>
        new(point.X - origin.X, point.Y - origin.Y, point.Z - origin.Z);
}
