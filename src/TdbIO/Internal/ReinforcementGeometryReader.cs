namespace TdbIO.Internal;

internal static class ReinforcementGeometryReader
{
    internal static void Link(IReadOnlyList<TableSection> sections,
        IReadOnlyList<ModelReinforcement> reinforcements, ILookup<int, TableRow> directions,
        IReadOnlyDictionary<int, string> stringPool, ILookup<int, TableRow> points)
    {
        if (reinforcements.Count == 0) return;
        var definitions = TableRowIndex.Create(sections, ReinforcementPathReader.DefinitionTableKey,
            ReinforcementPathReader.DefinitionRowSize);
        if (definitions.Count == 0) return;

        var origins = TableRowIndex.Create(sections, CoordsysRow.TableKey, CoordsysRow.ExpectedRowSize);
        var attributes = TableRowIndex.Create(sections, ReinforcementPathReader.AttributeTableKey, ReinforcementPathReader.AttributeRowSize);
        var settings = TableRowIndex.Create(sections, ReinforcementPathReader.SettingsTableKey, ReinforcementPathReader.SettingsRowSize);
        var meshes = TableRowIndex.Create(sections, ReinforcementBentMesh.TableKey, ReinforcementBentMesh.RowSize);
        foreach (var reinforcement in reinforcements)
        {
            if (TableRowIndex.FindUnique(definitions, reinforcement.Id) is not { } definition) continue;
            TableRow? attribute = TableRowIndex.FindUnique(attributes,
                Bytes.I32(definition.Body.Span, ReinforcementPathReader.AttributeIdOffset));
            if (reinforcement.Subtype is 0 or 1 or 6 or 8 && attribute is { } classRow)
                reinforcement.Class = Bytes.I32(classRow.Body.Span, ReinforcementPathReader.ClassOffset);
            TableRow? setting = attribute is { } stored
                ? TableRowIndex.FindUnique(settings, Bytes.I32(stored.Body.Span, ReinforcementPathReader.SettingsIdOffset))
                : null;
            if (reinforcement.Subtype is 0 or 1)
            {
                const int radiiOffset = ReinforcementPathReader.BendRadiiIdOffset;
                reinforcement.BendRadii = ReinforcementPathReader.ReadBendRadii(
                    Bytes.I32(definition.Body.Span, radiiOffset), definition.Offset + 1 + radiiOffset, points);
                if (attribute is { } a)
                {
                    reinforcement.Grade = stringPool.GetValueOrDefault(Bytes.I32(a.Body.Span, 16));
                    reinforcement.Size = stringPool.GetValueOrDefault(Bytes.I32(a.Body.Span, 20));
                    const int hooksOffset = ReinforcementPathReader.HooksIdOffset;
                    if (Bytes.I32(a.Body.Span, ReinforcementPathReader.AttributeTailOffset) == 0)
                        reinforcement.Hooks = ReinforcementPathReader.ReadHooks(
                            Bytes.I32(a.Body.Span, hooksOffset), a.Offset + 1 + hooksOffset, points);
                }
            }
            if (reinforcement.Subtype == 1)
                reinforcement.Distribution = ReadReinforcementDistribution(definition, attribute, setting, points);
            if (TableRowIndex.FindUnique(origins, reinforcement.Id) is not { } origin) continue;
            const int idOffset = ReinforcementPathReader.ReferencePathIdOffset;
            int first = Bytes.I32(definition.Body.Span, idOffset);
            CoordsysRow frame = origin.AsCoordsys();
            if (first == 0 || TableRowIndex.FindUnique(directions, frame.AttrId) is not { } basis)
                continue;

            var localFrame = ReinforcementPathReader.ReadFrame(frame, origin.Offset + 1, basis);
            reinforcement.ReferencePath = ReinforcementPathReader.Read(first, definition.Offset + 1 + idOffset,
                localFrame, points);
            if (reinforcement.Subtype == 8 && attribute is { } meshAttribute)
            {
                ReadBentMesh(reinforcement, definition, meshAttribute, meshes, points, stringPool, localFrame);
                continue;
            }
            if (attribute is not { } attributeRow || setting is not { } settingRow) continue;
            if (reinforcement.Subtype == 1)
            {
                bool countInDefinition = reinforcement.Distribution?.DefinitionBarCount is not null;
                // For the confirmed straight layout, setting 2 omits the station before the first interval.
                bool omitFirst = reinforcement is
                    {
                        ReferencePath.Count: 2,
                        Distribution.SpacingModeCode: ReinforcementDistribution.ByExactSpacing,
                        Splices.Count: 0,
                        StoredPlaneOperationCount: 0,
                    } && Bytes.I32(settingRow.Body.Span, 28) == 2;
                int family = omitFirst ? 2 : reinforcement.ReferencePath.Count == 5 &&
                    reinforcement.Distribution?.SpacingModeCode == ReinforcementDistribution.FlexibleEnds &&
                    Bytes.I32(settingRow.Body.Span, 28) == 4 ? 4 : 1;
                double? overlapSpacing = reinforcement is
                    {
                        ReferencePath.Count: 6,
                        Distribution: { SpacingModeCode: ReinforcementDistribution.FlexibleEnds, SpacingValues: [var step] },
                    } ? step : null;
                if (HasTranslatedGroupDefinition(definition, attributeRow, settingRow, countInDefinition, family, overlapSpacing))
                {
                    reinforcement.Stirrup = ReinforcementStirrup.Read(reinforcement, localFrame, family);
                    var coveredElbow = ReinforcementCoveredElbow.Read(reinforcement, basis);
                    reinforcement.CoveredElbow = coveredElbow?.Shape;
                    reinforcement.ExactSpacingCandidates = coveredElbow?.ExactOffsets ??
                        ReinforcementExactSpacing.Resolve(reinforcement, basis, omitFirst);
                    if (reinforcement.ExactSpacingCandidates.Count > 0 && ReinforcementExactSpacing.SupportsPolyline(reinforcement))
                        reinforcement.PolylineReferenceNormal = localFrame.AxisZ;
                    reinforcement.GroupPlacementCandidate = coveredElbow?.Placement ?? (reinforcement.ExactSpacingCandidates.Count > 0
                        ? new ModelReinforcementGroupPlacement(reinforcement.ExactSpacingCandidates)
                        : ReinforcementFlexibleSpacing.Resolve(reinforcement, localFrame) ?? ResolveUniformGroup(reinforcement, basis, localFrame));
                    if (reinforcement.GroupPlacementCandidate is { } placement &&
                        reinforcement.ReferencePath.Count == 2 &&
                        reinforcement.Hooks is [var firstHook, var lastHook] && firstHook == default && lastHook == default)
                        reinforcement.StraightGroupCandidate = new ModelStraightReinforcementGroup(placement);
                    if (reinforcement.Splices.Count > 0 && !countInDefinition)
                        reinforcement.StraightLayout = StraightReinforcementLayoutReader.ReadSplicedUniform(reinforcement, localFrame);
                }
                else
                    reinforcement.StraightLayout = StraightReinforcementLayoutReader.ReadVariable(
                        reinforcement, localFrame, definition, attributeRow, settingRow);
                continue;
            }
            if (reinforcement.Subtype != 0 || !HasSingleBarDefinition(definition, attributeRow, settingRow))
                continue;

            ReadOnlySpan<byte> source = definition.Body.Span;
            bool hasPlainEnds = source[32..].IndexOfAnyExcept((byte)0) < 0 &&
                IsZeroReinforcementBlock(points, Bytes.I32(attributeRow.Body.Span, ReinforcementPathReader.HooksIdOffset), 6);
            const int placementOffset = ReinforcementPathReader.PlacementPointsIdOffset;
            int placementId = Bytes.I32(source, placementOffset);
            if (!IsZeroReinforcementBlock(points, placementId, 12))
            {
                if (hasPlainEnds && reinforcement is { ReferencePath.Count: 3, StoredPlaneOperationCount: 0 })
                    reinforcement.CoveredElbow = ReinforcementCoveredElbow.ReadSingle(reinforcement.ReferencePath,
                        ReinforcementPathReader.ReadPlacementPoints(placementId, definition.Offset + 1 + placementOffset, points),
                        localFrame.AxisZ);
                continue;
            }
            reinforcement.IsStraightBar = hasPlainEnds && reinforcement.ReferencePath is [var start, var end] && start != end;
            reinforcement.HasPlainBendDefinition = hasPlainEnds && reinforcement.ReferencePath.Count is 3 or 4;
            // The round-ended U has its own definition tail. The nonzero fields have no established meaning.
            reinforcement.HasRoundEndedUDefinition = reinforcement.ReferencePath.Count == 4 &&
                Bytes.I32(source, 32) != 0 && Bytes.I32(source, 36) == 0 &&
                double.IsFinite(Bytes.F64(source, 40)) && Bytes.F64(source, 40) != 0 &&
                Bytes.I32(source, 48) == 0 && Bytes.I32(source, 52) != 0;
        }
    }

    private static void ReadBentMesh(ModelReinforcement bar, TableRow definition, TableRow attribute,
        ILookup<int, TableRow> meshes, ILookup<int, TableRow> points, IReadOnlyDictionary<int, string> strings,
        ModelReinforcementFrame frame)
    {
        ReadOnlySpan<byte> source = definition.Body.Span;
        ReadOnlySpan<byte> attributes = attribute.Body.Span;
        if (TableRowIndex.FindUnique(meshes, Bytes.I32(source, ReinforcementBentMesh.DefinitionLinkOffset)) is not { } mesh ||
            Bytes.I32(source, 12) != 0 || Bytes.I32(source, ReinforcementPathReader.SpacingValuesIdOffset) != 0 ||
            source[32..].IndexOfAnyExcept((byte)0) >= 0 ||
            Bytes.I32(attributes, ReinforcementPathReader.AttributeTailOffset) != 0 ||
            !IsZeroReinforcementBlock(points, Bytes.I32(attributes, ReinforcementPathReader.HooksIdOffset), 6))
            return;

        const int placementOffset = ReinforcementPathReader.PlacementPointsIdOffset;
        var placement = ReinforcementPathReader.ReadPlacementPoints(Bytes.I32(source, placementOffset),
            definition.Offset + 1 + placementOffset, points);
        if (ReinforcementBentMesh.Read(mesh, strings, frame, placement, bar.ReferencePath) is not { } bent)
            return;

        const int radiiOffset = ReinforcementPathReader.BendRadiiIdOffset;
        bar.BendRadii = ReinforcementPathReader.ReadBendRadii(Bytes.I32(source, radiiOffset),
            definition.Offset + 1 + radiiOffset, points);
        bar.Grade = strings.GetValueOrDefault(Bytes.I32(attributes, 16));
        bar.BentMesh = bent;
    }

    private static bool HasTranslatedGroupDefinition(TableRow definition, TableRow attribute, TableRow settings,
        bool countInDefinition, int family = 1, double? overlapSpacing = null)
    {
        ReadOnlySpan<byte> source = definition.Body.Span;
        ReadOnlySpan<byte> flags = settings.Body.Span;
        const int countOffset = ReinforcementPathReader.DefinitionBarCountOffset;
        int tailOffset = countInDefinition ? countOffset + sizeof(int) : countOffset;
        // The overlapping flexible layout repeats the interior step in both end slots.
        bool supportedTail = overlapSpacing is > 0 and var step
            ? source[tailOffset..40].IndexOfAnyExcept((byte)0) < 0 &&
                Bytes.F64(source, 40) == step && Bytes.F64(source, 48) == step
            : source[tailOffset..].IndexOfAnyExcept((byte)0) < 0;
        return source[8..16].IndexOfAnyExcept((byte)0) < 0 && supportedTail &&
            Bytes.I32(attribute.Body.Span, ReinforcementPathReader.AttributeTailOffset) == 0 &&
            Bytes.I32(flags, 4) == 0 && Bytes.I32(flags, 8) == 7 && Bytes.I32(flags, 16) == 0 &&
            Bytes.I32(flags, 28) == family && flags[32..44].IndexOfAnyExcept((byte)0) < 0 &&
            Bytes.I32(flags, 44) == 1 && flags[48..].IndexOfAnyExcept((byte)0) < 0;
    }

    private static ModelReinforcementGroupPlacement? ResolveUniformGroup(ModelReinforcement reinforcement, TableRow basis,
        ModelReinforcementFrame frame)
    {
        if (reinforcement is not
            {
                ReferencePath.Count: 2 or 3 or 4,
                Hooks: [var firstHook, var lastHook],
                Distribution:
                {
                    PlacementPoints: [var first, var last, var third, var fourth],
                    SpacingModeCode: 2 or 3,
                } distribution,
            } || firstHook != default || lastHook != default || third != default || fourth != default)
            return null;

        int? requested = distribution.RequestedBarCount;
        if (requested == 1)
            return new ModelReinforcementGroupPlacement(1, default);

        var delta = ReinforcementPathReader.TransformVector(basis,
            new ModelVector3D(last.X - first.X, last.Y - first.Y, last.Z - first.Z));
        double span = double.Hypot(double.Hypot(delta.X, delta.Y), delta.Z);
        if (!(span > 1e-6 && double.IsFinite(span))) return null;

        var path = reinforcement.ReferencePath;
        bool targetSpacing = path.Count == 2 && distribution.SpacingModeCode == 3;
        bool unsplicedTarget = targetSpacing && reinforcement.Splices.Count == 0;
        bool usePlacementDirection = unsplicedTarget || requested.HasValue && reinforcement.Splices.Count == 0 &&
            reinforcement.StoredPlaneOperationCount == 0;
        if (!IsTranslatedPointFinite(path[0], delta)) return null;
        for (int i = 1; i < path.Count; i++)
        {
            var a = path[i - 1];
            var b = path[i];
            var axis = new ModelVector3D(b.X - a.X, b.Y - a.Y, b.Z - a.Z);
            double length = double.Hypot(double.Hypot(axis.X, axis.Y), axis.Z);
            if (!(length > 1e-6 && double.IsFinite(length))) return null;
            double projection = (axis.X / length) * delta.X + (axis.Y / length) * delta.Y + (axis.Z / length) * delta.Z;
            if ((!usePlacementDirection && !(Math.Abs(projection) <= 1e-6 * span)) || !IsTranslatedPointFinite(b, delta))
                return null;
        }

        if (requested is int count)
        {
            const double lengthTolerance = 1e-6;
            if (count == 2 && usePlacementDirection && path is [var start, var end] && start == frame.Origin &&
                double.Hypot(first.X, first.Y) <= lengthTolerance && double.Hypot(last.X, last.Y) <= lengthTolerance &&
                first.Z > lengthTolerance && Math.Abs(first.Z + last.Z) <= lengthTolerance &&
                new ModelVector3D(end.X - start.X, end.Y - start.Y, end.Z - start.Z).Unit() is { } direction &&
                direction.Dot(frame.AxisX) >= 1 - 1e-12)
            {
                // This layout stores both stations relative to the reference path at the middle of the pair.
                var firstOffset = ReinforcementPathReader.TransformVector(basis, new(0, 0, first.Z));
                var lastOffset = ReinforcementPathReader.TransformVector(basis, new(0, 0, last.Z));
                return path.All(p => IsTranslatedPointFinite(p, firstOffset) && IsTranslatedPointFinite(p, lastOffset))
                    ? new ModelReinforcementGroupPlacement(count, firstOffset, default, default, lastOffset)
                    : null;
            }
            return span / (count - 1) > 1e-6 ? new ModelReinforcementGroupPlacement(count, delta) : null;
        }
        var values = distribution.SpacingValues;
        if (!targetSpacing || values.Count == 0 || values.Count == int.MaxValue || !(values[0] > 0))
            return null;
        double target = values[0];
        for (int i = 1; i < values.Count; i++)
            if (values[i] != 0) return null;

        if (!unsplicedTarget)
            return target * (values.Count - 1) < span - 1e-6 && span - 1e-6 <= target * values.Count
                ? new ModelReinforcementGroupPlacement(values.Count + 1, delta) : null;

        if (ReinforcementTargetSpacing.GetBarCount(span, target) is not int countByTarget || countByTarget - 1 > values.Count)
            return null;
        return new ModelReinforcementGroupPlacement(countByTarget, countByTarget == 1 ? default : delta);

        static bool IsTranslatedPointFinite(ModelVector3D p, ModelVector3D v) =>
            double.IsFinite(p.X + v.X) && double.IsFinite(p.Y + v.Y) && double.IsFinite(p.Z + v.Z);
    }

    private static bool HasSingleBarDefinition(TableRow definition, TableRow attribute, TableRow setting)
    {
        ReadOnlySpan<byte> source = definition.Body.Span;
        ReadOnlySpan<byte> bar = attribute.Body.Span;
        ReadOnlySpan<byte> flags = setting.Body.Span;
        return source[8..16].IndexOfAnyExcept((byte)0) < 0 &&
            Bytes.I32(source, ReinforcementPathReader.SpacingValuesIdOffset) == 0 &&
            Bytes.I32(bar, ReinforcementPathReader.AttributeTailOffset) == 0 &&
            Bytes.I32(flags, 8) == 7 && flags[16..28].IndexOfAnyExcept((byte)0) < 0 &&
            Bytes.I32(flags, 28) == 1 && flags[32..44].IndexOfAnyExcept((byte)0) < 0 &&
            Bytes.I32(flags, 44) == 1 && flags[48..].IndexOfAnyExcept((byte)0) < 0;
    }

    private static bool IsZeroReinforcementBlock(ILookup<int, TableRow> blocks, int id, int size) =>
        TableRowIndex.FindUnique(blocks, id) is { } block &&
        Bytes.I32(block.Body.Span, ReinforcementPathReader.NextBlockIdOffset) == 0 &&
        Bytes.I32(block.Body.Span, ReinforcementPathReader.ComponentCountOffset) == size &&
        block.Body.Span[ReinforcementPathReader.CoordinatesOffset..].IndexOfAnyExcept((byte)0) < 0;

    private static ReinforcementDistribution? ReadReinforcementDistribution(TableRow definition,
        TableRow? attribute, TableRow? setting, ILookup<int, TableRow> blocks)
    {
        ReadOnlySpan<byte> body = definition.Body.Span;
        long offset = definition.Offset + 1;
        int spacingOffset = ReinforcementPathReader.SpacingValuesIdOffset;
        int placementOffset = ReinforcementPathReader.PlacementPointsIdOffset;
        var values = ReinforcementPathReader.ReadScalarValues(Bytes.I32(body, spacingOffset), offset + spacingOffset, blocks);
        var placement = ReinforcementPathReader.ReadPlacementPoints(Bytes.I32(body, placementOffset), offset + placementOffset, blocks);

        int? mode = null;
        if (setting is { } settingRow)
        {
            ReadOnlySpan<byte> stored = settingRow.Body.Span;
            int code = Bytes.I32(stored, ReinforcementPathReader.SpacingModeOffset);
            if (code == Bytes.I32(stored, ReinforcementPathReader.OtherSpacingModeOffset)) mode = code;
        }

        int? definitionCount = null;
        if (mode == ReinforcementDistribution.ByBarCount && Bytes.I32(body, spacingOffset) == 0 &&
            placement is [_, _, var third, var fourth] && third == default && fourth == default &&
            Bytes.I32(body, ReinforcementPathReader.DefinitionBarCountOffset) is > 0 and var count &&
            attribute is { } attributeRow && setting is { } flags &&
            HasTranslatedGroupDefinition(definition, attributeRow, flags, countInDefinition: true))
            definitionCount = count;

        return mode is null && values.Count == 0 && placement.Count == 0
            ? null
            : new ReinforcementDistribution(mode, values, placement, definitionCount);
    }
}
