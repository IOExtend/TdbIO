namespace TdbIO.Internal;

internal static partial class BoltReferenceFrameReader
{
    internal static IReadOnlyList<ModelBoltSplitPlatePassage> ResolveSplitPlatePassages(ModelBolt bolt) =>
        EnumerateSplitPlatePassages(bolt).Select(entry => entry.Passage).ToList().AsReadOnly();

    private static IEnumerable<(ModelBoltSplitPlatePassage Passage, ModelBoltFrame Frame,
        ModelVector3D? FirstFaceNormal, ModelVector3D? SecondFaceNormal)>
        EnumerateSplitPlatePassages(ModelBolt bolt)
    {
        if (bolt.StoredPositioning is not { SupportsBoltPlanarOffsets: true } position ||
            !float.IsFinite(position.DepthOffset) || bolt.StoredPointList?.Points is not { Count: > 0 } points ||
            bolt.FirstPoint is not { } start || bolt.SecondPoint is not { } end ||
            new ModelVector3D(end.X - start.X, end.Y - start.Y, end.Z - start.Z).Unit() is not { } x ||
            bolt.Penetrations.Count != 3)
            yield break;

        var curved = bolt.Penetrations.Where(reference => reference.First.Part?.CenteredPlateGeometry is { Arcs.Count: > 0 })
            .OrderByDescending(reference => reference.First.PointZ).ToArray();
        var plain = bolt.Penetrations.Where(IsPlateReference).ToArray();
        if (curved is not [var head, var tail] || plain is not [var adjacent] ||
            head.First.Part is not { IsCuttingOperand: false, PlaneOperations.Count: 0,
                CenteredPlateGeometry: { } plate, GeometryOperations: [var cut] } stock ||
            tail.First.Part != stock || cut.Relation.Type != 11 ||
            cut.Operand.ResolveRectangularCutGeometry() is not { } cutter ||
            adjacent.First.Part is not { IsCuttingOperand: false, PlaneOperations.Count: 0,
                GeometryOperations.Count: 0, CenteredPlateGeometry: { } otherPlate } neighbour ||
            !(Math.Abs(x.Dot(plate.Normal)) <= AxisTolerance) ||
            plate.Normal.Cross(x).Unit() is not { } y ||
            head.FirstLocalPoint is not { } reference)
            yield break;

        var origin = new ModelVector3D(start.X, start.Y, start.Z);
        var z = x.Cross(y);
        var forward = CreateFrame(origin, x, y, z, position);
        var reverse = CreateFrame(origin, x, Negate(y), Negate(z), position);
        var referencePoint = reference with { Z = 0 };
        bool updatedPlates = bolt.HoleCreationTimeIds is { Earliest: > 0 } times &&
            stock.LocalAxesCreationTimeId > times.Latest && neighbour.PartRecordTimeId > times.Latest &&
            cut.Operand.PartRecordTimeId > 0 && cut.Operand.PartRecordTimeId < times.Earliest;
        bool forwardMatches = MatchesReferences(forward);
        bool reverseMatches = MatchesReferences(reverse);
        if (!(forwardMatches && reverseMatches) && !(updatedPlates && (forwardMatches || reverseMatches)))
            yield break;

        for (int i = 0; i < points.Count; i++)
        {
            var point = points[i];
            if (point is not { Code: 0, Position.Z: 0 } || point.Parameters != default ||
                point.Position.Y + position.PlaneOffset != 0 ||
                ReadSplitSections(forward, point.Position, plate, otherPlate, cutter) is not { } a ||
                ReadSplitSections(reverse, point.Position, plate, otherPlate, cutter) is not { } b ||
                !Reversed(a.High, b.Low) || !Reversed(a.Low, b.High) || !Reversed(a.Adjacent, b.Adjacent))
                continue;

            // Forward local Z is positive along the stored plate normal. Use that normal only for endpoint order.
            yield return (new(i, stock, a.Low.Second, a.Low.First), forward, plate.Normal, a.LowCutFaceNormal);
            yield return (new(i, stock, a.High.Second, a.High.First), forward, a.HighCutFaceNormal, plate.Normal);
            yield return (new(i, neighbour, a.Adjacent.Second, a.Adjacent.First), forward, otherPlate.Normal, otherPlate.Normal);
        }

        bool MatchesReferences(ModelBoltFrame frame)
        {
            if (ReadSplitSections(frame, referencePoint, plate, otherPlate, cutter) is not { } sections ||
                ReadSplitReference(head, stock, referencePoint) is not { } high ||
                ReadSplitReference(tail, stock, referencePoint) is not { } low ||
                ReadSplitReference(adjacent, neighbour, referencePoint) is not { } plainReference)
                return false;

            if (!Close(frame.ToModelPoint(high.Second), sections.High.Second) ||
                !Close(frame.ToModelPoint(low.First), sections.Low.First))
                return false;

            if (Close(frame.ToModelPoint(high.First), sections.High.First) &&
                Close(frame.ToModelPoint(low.Second), sections.Low.Second) &&
                Close(frame.ToModelPoint(plainReference.First), sections.Adjacent.First) &&
                Close(frame.ToModelPoint(plainReference.Second), sections.Adjacent.Second))
                return true;

            // The older cutter still fixes both inner faces. Later plate records can translate the
            // outer faces and the neighbour, provided both complete plate spans are preserved.
            return updatedPlates &&
                SpanMatches(sections.High.First, sections.Low.Second, high.First.Z - low.Second.Z) &&
                SpanMatches(sections.Adjacent.First, sections.Adjacent.Second, plainReference.First.Z - plainReference.Second.Z);

            bool SpanMatches(ModelVector3D first, ModelVector3D second, double span) =>
                Math.Abs(RelativeTo(first, second).Dot(frame.AxisZ) - span) <= FaceTolerance;
        }
    }

    private static SplitSections? ReadSplitSections(ModelBoltFrame frame, ModelVector3D point,
        ModelPlateGeometry plate, ModelPlateGeometry neighbour, ModelRectangularMemberGeometry cutter)
    {
        if (plate.NegativeFace.Count < 3 || plate.PositiveFace.Count != plate.NegativeFace.Count ||
            IntersectPlate(frame, point, plate) is not { } stock || !ClearOfCircularEdges(plate, frame, stock.First) ||
            IntersectPlate(frame, point, neighbour, allowTilted: IsConvexPrism(neighbour)) is not { } adjacent ||
            RectangularBoltReference.Intersect(cutter, frame, point, FaceTolerance) is not { } gap ||
            !(RelativeTo(stock.First, gap.First).Dot(frame.AxisZ) > FaceTolerance &&
              RelativeTo(gap.Second, stock.Second).Dot(frame.AxisZ) > FaceTolerance))
            return null;

        return new((stock.First, gap.First), (gap.Second, stock.Second), (adjacent.First, adjacent.Second),
            gap.FirstFaceNormal, gap.SecondFaceNormal);
    }

    private static bool ClearOfCircularEdges(ModelPlateGeometry plate, ModelBoltFrame frame, ModelVector3D point)
    {
        foreach (var arc in plate.Arcs)
        {
            if (!(arc.Radius > 0 && double.IsFinite(arc.Radius) && Math.Abs(arc.SweepRadians) <= Math.PI) ||
                (uint)arc.StartVertexIndex >= (uint)plate.NegativeFace.Count)
                return false;
            int next = (arc.StartVertexIndex + 1) % plate.NegativeFace.Count;
            var a = RelativeTo(plate.NegativeFace[arc.StartVertexIndex], point);
            var b = RelativeTo(plate.NegativeFace[next], point);
            double sin = Math.Sin(arc.SweepRadians / 4);
            double sagitta = arc.Radius * (2 * sin * sin);
            // Outside this distance, replacing the chord with the arc cannot change polygon membership.
            if (IsNearEdge(a.Dot(frame.AxisX), a.Dot(frame.AxisY), b.Dot(frame.AxisX), b.Dot(frame.AxisY),
                    sagitta + FaceTolerance))
                return false;
        }
        return true;
    }

    private static (ModelVector3D First, ModelVector3D Second)? ReadSplitReference(
        ModelBoltPenetration reference, ModelPart part, ModelVector3D point) =>
        reference.Second.Part == part &&
        reference.FirstLocalPoint is { } a && reference.SecondLocalPoint is { } b &&
        a.X == point.X && a.Y == point.Y && b.X == point.X && b.Y == point.Y ? (a, b) : null;

    private static bool Reversed((ModelVector3D First, ModelVector3D Second) a, (ModelVector3D First, ModelVector3D Second) b) =>
        Close(a.First, b.Second) && Close(a.Second, b.First);

    private readonly record struct SplitSections((ModelVector3D First, ModelVector3D Second) High,
        (ModelVector3D First, ModelVector3D Second) Low, (ModelVector3D First, ModelVector3D Second) Adjacent,
        ModelVector3D? HighCutFaceNormal, ModelVector3D? LowCutFaceNormal);
}
