namespace TdbIO.Internal;

internal static class BoltModelReader
{
    internal static (List<ModelBolt> Bolts, Dictionary<int, ModelBolt> ById) Read(
        IReadOnlyList<TableSection> sections,
        IReadOnlyDictionary<int, ObjectRow> objects,
        IReadOnlyDictionary<int, int> phases,
        IReadOnlyDictionary<int, ModelPoint> points,
        IReadOnlyDictionary<int, ModelPart> partsById,
        ObjectAttributeReader attributes,
        ILookup<int, TableRow> geometryPoints,
        ILookup<int, TableRow> positioning)
    {
        var boltRows = TableRowIndex.ReadFirstNonDeletedRows(sections, BoltRow.TableKey, BoltRow.ExpectedRowSize,
            r => (Row: r.AsBolt(), Offset: r.Offset + 1));
        var holeRows = TableRowIndex.ReadFirstNonDeletedRows(sections, BoltHoleRow.TableKey, BoltHoleRow.ExpectedRowSize,
            r => (Row: r.AsBoltHole(), Offset: r.Offset + 1, TimeId: r.CreationTimeId));
        var boltPtRows = TableRowIndex.ReadFirstNonDeletedRows(sections, BoltHolePointsRow.TableKey, BoltHolePointsRow.ExpectedRowSize,
            r => (Row: r.AsBoltHolePoints(), Offset: r.Offset + 1));

        var boltAttributes = TableRowIndex.Create(sections, BoltAttrRow.TableKey, BoltAttrRow.ExpectedRowSize);
        var holeSettings = TableRowIndex.Create(sections, BoltHoleSettingsRow.TableKey, BoltHoleSettingsRow.ExpectedRowSize);
        var holesByBolt = new Dictionary<int, (List<ModelBoltHole> Holes, long EarliestTimeId, long LatestTimeId)>();
        foreach (var (h, offset, timeId) in holeRows)
        {
            if (!holesByBolt.TryGetValue(h.BoltId, out var group))
                group = (new List<ModelBoltHole>(), timeId, timeId);
            holesByBolt[h.BoltId] = (group.Holes, Math.Min(timeId, group.EarliestTimeId), Math.Max(timeId, group.LatestTimeId));

            var connectedPart = partsById.GetValueOrDefault(h.PartId);
            group.Holes.Add(new ModelBoltHole(
                h.No,
                h.PartId,
                connectedPart,
                h.PointZ,
                h.Length,
                h.LongHoleDir,
                h.LongHoleType,
                h.ShorteningLength)
            {
                Offset = offset
            });
        }

        var holeSpansByBolt = new Dictionary<int, List<ModelBoltHoleSpan>>();
        foreach (var (bp, offset) in boltPtRows)
        {
            if (!holeSpansByBolt.TryGetValue(bp.BoltId, out var list))
                holeSpansByBolt[bp.BoltId] = list = new List<ModelBoltHoleSpan>();
            var first = new ModelPoint(0, bp.IntPoint1X, bp.IntPoint1Y, bp.IntPoint1Z) { Offset = offset };
            var second = new ModelPoint(0, bp.IntPoint2X, bp.IntPoint2Y, bp.IntPoint2Z) { Offset = offset + 24 };
            list.Add(new(first, second, bp.NumHoles));
        }

        var bolts = new List<ModelBolt>(boltRows.Count);
        var boltsById = new Dictionary<int, ModelBolt>(boltRows.Count);
        foreach (var (b, bodyOffset) in boltRows)
        {
            var obj = objects.GetValueOrDefault(b.Id);
            int phase = phases.GetValueOrDefault(b.Id);
            var pt1 = points.TryGetValue(b.FirstPointId, out var p1) ? p1 : (ModelPoint?)null;
            var pt2 = points.TryGetValue(b.SecondPointId, out var p2) ? p2 : (ModelPoint?)null;
            var holeGroup = holesByBolt.GetValueOrDefault(b.Id);
            IReadOnlyList<ModelBoltHole> holes = holeGroup.Holes ?? (IReadOnlyList<ModelBoltHole>)Array.Empty<ModelBoltHole>();
            IReadOnlyList<ModelBoltHoleSpan> spans = holeSpansByBolt.TryGetValue(b.Id, out var savedSpans) ? savedSpans.AsReadOnly() : [];
            ModelPoint[] positions = spans.Count == 0 ? [] : new ModelPoint[checked(spans.Count * 2)];
            for (int i = 0; i < spans.Count; i++)
            {
                positions[2 * i] = spans[i].First;
                positions[2 * i + 1] = spans[i].Second;
            }
            var (strAttrs, numAttrs, numericOffsets) = attributes.ForObject(b.Id);
            ModelBoltPointList? pointList = b.PolygonId > 0
                ? new ModelBoltPointList(b.PolygonId, GeometryPointListReader.Read(geometryPoints[b.PolygonId], bodyOffset + 20))
                : null;
            var storedAttributes = TableRowIndex.FindUnique(boltAttributes, b.BoltAttrId)?.AsBoltAttr();
            var settings = ReadHoleSettings(storedAttributes, holeSettings);

            var bolt = new ModelBolt(
                b.Id,
                obj.Guid,
                obj.Type,
                obj.Subtype,
                phase,
                obj.ParentId > 0 ? obj.ParentId : null,
                obj.AssemblyId > 0 ? obj.AssemblyId : null,
                pt1,
                pt2,
                holes,
                positions,
                strAttrs,
                numAttrs)
            {
                NumericAttributeOffsets = numericOffsets,
                HoleSpans = spans,
                HoleCreationTimeIds = (holeGroup.EarliestTimeId, holeGroup.LatestTimeId),
                Penetrations = BoltPenetrationReader.Read(holes, spans, pointList, settings),
                StoredAttributes = storedAttributes,
                HoleSettings = settings,
                StoredPositioning = TableRowIndex.FindUnique(positioning, b.PositioningAttrId)?.AsPositioning(),
                StoredPointList = pointList
            };

            bolts.Add(bolt);
            boltsById[b.Id] = bolt;
        }

        return (bolts, boltsById);
    }

    private static IReadOnlyList<ModelBoltHoleSetting> ReadHoleSettings(BoltAttrRow? attributes,
        ILookup<int, TableRow> definitions)
    {
        if (attributes is not { } row || (row.SpecialHoleSelection == 0 && row.HoleSettingsIds == default))
            return [];

        var (first, second, third, fourth, fifth) = row.HoleSettingsIds;
        ReadOnlySpan<int> ids = [first, second, third, fourth, fifth];
        var settings = new ModelBoltHoleSetting[ids.Length];
        for (int i = 0; i < settings.Length; i++)
        {
            var definition = TableRowIndex.FindUnique(definitions, ids[i]);
            settings[i] = new((row.SpecialHoleSelection & (1U << i)) != 0, ids[i],
                definition.HasValue ? BoltHoleSettingsRow.Decode(definition.Value.Body.Span) : null);
        }
        return Array.AsReadOnly(settings);
    }
}
