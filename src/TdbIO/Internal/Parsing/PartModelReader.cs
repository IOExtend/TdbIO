namespace TdbIO.Internal;

internal static class PartModelReader
{
    internal static (List<ModelPart> Parts, Dictionary<int, ModelPart> ById) Read(
        IReadOnlyList<TableSection> sections,
        IReadOnlyDictionary<int, ObjectRow> objects,
        IReadOnlyDictionary<int, int> phases,
        IReadOnlyDictionary<int, ModelPoint> points,
        IReadOnlyDictionary<int, string> stringPool,
        IReadOnlyDictionary<int, int> objNumberIds,
        ObjectAttributeReader attributes,
        ILookup<int, TableRow> partAxes,
        ILookup<int, TableRow> geometryPoints,
        ILookup<int, TableRow> positioning,
        IReadOnlySet<string> roundBarProfileAliases)
    {
        var partRows = TableRowIndex.ReadFirstNonDeletedRows(sections, PartRow.TableKey, PartRow.ExpectedRowSize,
            r => (Row: r.AsPart(), Offset: r.Offset + 1, TimeId: r.DeletionTimeId));
        var csysRows = TableRowIndex.ReadFirstNonDeletedRows(sections, CoordsysRow.TableKey, CoordsysRow.ExpectedRowSize,
            r => (Row: r.AsCoordsys(), Offset: r.Offset + 1));
        var paRows = TableRowIndex.ReadFirstNonDeletedRows(sections, PartAttrRow.TableKey, PartAttrRow.ExpectedRowSize,
            r => r.AsPartAttr());
        var partNumRows = TableRowIndex.ReadFirstNonDeletedRows(sections, PartNumberingRow.TableKey, PartNumberingRow.ExpectedRowSize,
            r => r.AsPartNumbering());

        var coords = new Dictionary<int, ModelCoordsys>(csysRows.Count);
        foreach (var (cs, offset) in csysRows) coords[cs.Id] = new ModelCoordsys(cs.Id, cs.X, cs.Y, cs.Z, cs.Length) { Offset = offset };

        var geometryRoots = TableRowIndex.Create(sections, PartGeometryNodeRow.TableKey, PartGeometryNodeRow.ExpectedRowSize);

        var partAttrs = new Dictionary<int, PartAttrRow>(paRows.Count);
        foreach (var pa in paRows) partAttrs[pa.Id] = pa;

        var partNumbering = new Dictionary<int, PartNumberingRow>(partNumRows.Count);
        foreach (var pn in partNumRows) partNumbering[pn.Id] = pn;

        var parts = new List<ModelPart>(partRows.Count);
        var partsById = new Dictionary<int, ModelPart>(partRows.Count);
        foreach (var (p, pBodyOffset, partTimeId) in partRows)
        {
            var obj = objects.GetValueOrDefault(p.Id);
            int phase = phases.GetValueOrDefault(p.Id);
            partAttrs.TryGetValue(p.PartAttrId, out var pa);
            int pnId = objNumberIds.TryGetValue(p.Id, out int mappedPnId) ? mappedPnId : p.Id;
            bool hasNumbering = partNumbering.TryGetValue(pnId, out var pn);

            string name = pa.Name ?? string.Empty;
            string rawProf = pa.Profile ?? string.Empty;
            string paramStr = pa.ParameterStringId > 0 && stringPool.TryGetValue(pa.ParameterStringId, out var sp) ? sp : string.Empty;
            string profile = string.IsNullOrEmpty(rawProf) ? paramStr : rawProf + paramStr;
            string material = pa.Material ?? string.Empty;
            string prefix = hasNumbering ? pn.Prefix : (pa.Prefix ?? string.Empty);
            int startNo = pn.StartNumber;
            int posNo = pn.FPos;
            int @class = pa.ObjClass;
            string finish = pa.Finish ?? string.Empty;

            var startPt = points.TryGetValue(p.StartPointId, out var pt1) ? pt1 : (ModelPoint?)null;
            var endPt = points.TryGetValue(p.EndPointId, out var pt2) ? pt2 : (ModelPoint?)null;
            var csys = coords.TryGetValue(p.CoordsysAttrId, out var cs) ? cs : (ModelCoordsys?)null;

            var (strAttrs, numAttrs, numericOffsets) = attributes.ForObject(p.Id);

            int? assId = obj.AssemblyId > 0 ? obj.AssemblyId : null;
            var savedAxes = FindLinkedRow(partAxes, p.CoordsysAttrId, pBodyOffset + 24, "coordinate system direction");
            ModelPartFrame? localFrame = ReadPartFrame(p, pBodyOffset, savedAxes);
            ModelPartGeometry? geometry = ReadPartGeometry(p, pBodyOffset, geometryRoots, geometryPoints);
            ModelPolybeamPath? polybeamPath = PolybeamPathReader.Read(obj, startPt, endPt, geometry);
            TableRow? positionRow = TableRowIndex.FindUnique(positioning, p.PositioningAttrId);
            PositioningRow? position = positionRow?.AsPositioning();
            ModelAngleSection? angle = ParametricSectionReader.ReadAngle(obj, pa, paramStr);
            ModelRectangularSection? rectangle = ParametricSectionReader.ReadRectangle(obj, pa, paramStr);
            var (sweptRectangle, sweptPlacement) =
                ParametricSectionReader.ReadPolybeamRectangle(obj, pa, paramStr, polybeamPath, localFrame, position);
            var (explicitPlate, numericPlate) = CenteredPlateReader.ReadPart(obj, pa, profile, paramStr, localFrame, geometry,
                position, startPt, endPt);
            Guid? catalogShapeId = obj is { Type: 2, Subtype: 5 } && pa is { ObjType: 2, FormType: 105, Profile: "" } &&
                Guid.TryParseExact(paramStr, "D", out var shapeId) ? shapeId : null;
            ModelRoundSection? round = polybeamPath is null
                ? ParametricSectionReader.ReadRound(obj, pa, paramStr, roundBarProfileAliases)
                : ParametricSectionReader.ReadPolybeamRound(obj, pa, paramStr, position, roundBarProfileAliases);
            ModelISectionPlacement? sectionPlacement = ParametricSectionReader.ReadISectionPlacement(obj, position);
            if (obj.Type == 38 && round.HasValue && ParametricSectionReader.HasUnshiftedSectionPosition(position))
                sectionPlacement = new(0, 0);
            var (bentPlate, hasOverlappingFold) = BentPlateReader.Read(obj, pa, paramStr, localFrame,
                geometry, position, startPt, endPt);
            ModelParametricProfile? parametricProfile = ParametricSectionReader.ReadParametricProfile(obj, pa, paramStr);

            var part = new ModelPart(
                p.Id,
                obj.Guid,
                obj.Type,
                obj.Subtype,
                phase,
                obj.ParentId > 0 ? obj.ParentId : null,
                assId,
                name,
                profile,
                material,
                prefix,
                startNo,
                posNo,
                @class,
                finish,
                startPt,
                endPt,
                p.Length,
                csys,
                strAttrs,
                numAttrs,
                lengthOffset: pBodyOffset + 56)
            {
                NumericAttributeOffsets = numericOffsets,
                LocalFrame = localFrame,
                LocalAxesCreationTimeId = savedAxes?.CreationTimeId,
                PartRecordTimeId = partTimeId,
                StoredGeometry = geometry,
                CatalogShapeId = catalogShapeId,
                CatalogShapeFrame = catalogShapeId.HasValue && ParametricSectionReader.HasUnshiftedSectionPosition(position)
                    ? localFrame : null,
                HasCatalogShapeDepthTwo = catalogShapeId.HasValue && ParametricSectionReader.HasCatalogShapeDepthTwoPosition(position),
                CatalogOutlinePosition = ParametricSectionReader.ReadCatalogOutlinePosition(obj, pa, position),
                PolybeamPath = polybeamPath,
                HasDefaultPositioning = position is { IsDefault: true },
                StoredPositioning = position,
                PositioningCreationTimeId = positionRow?.CreationTimeId,
                ISectionPlacement = sectionPlacement,
                TaperedISection = ParametricSectionReader.ReadTaperedISection(obj, pa, paramStr, position, localFrame, startPt),
                RoundSection = round,
                RoundSectionDepthOffset = ParametricSectionReader.ReadRoundDepthOffset(pa, round, position, localFrame,
                    startPt, roundBarProfileAliases),
                AngleSection = angle,
                AngleSectionPlacement = angle.HasValue ? ParametricSectionReader.ReadAnglePlacement(position) : null,
                RectangularSection = rectangle ?? sweptRectangle ??
                    ParametricSectionReader.ReadCenteredPolybeamRectangle(obj, pa, paramStr, polybeamPath, localFrame, position),
                TaperedRectangularSection = ParametricSectionReader.ReadTaperedRectangle(obj, pa, paramStr),
                ParametricProfile = parametricProfile,
                ParametricProfilePlacement = parametricProfile is { } parametric
                    ? ParametricSectionReader.ReadParametricProfilePlacement(parametric, position)
                    : null,
                FlaredFootingGeometry = FlaredFootingReader.Read(obj, pa, paramStr, p.Length, localFrame, startPt, endPt, position),
                RectangularSectionPlacement = rectangle is { } section
                    ? ParametricSectionReader.ReadRectanglePlacement(section, obj, pa, paramStr,
                        position, localFrame, startPt, endPt)
                    : null,
                PolybeamRectangularPlacement = sweptPlacement,
                ChannelSectionPlacement = ParametricSectionReader.ReadChannelPlacement(obj, pa, paramStr, position),
                CenteredPlateGeometry = explicitPlate,
                BentPlateGeometry = bentPlate,
                HasOverlappingBentPlateFold = hasOverlappingFold,
                NumericPlateGeometry = numericPlate,
            };

            parts.Add(part);
            partsById[p.Id] = part;
        }

        return (parts, partsById);
    }

    private static ModelPartFrame? ReadPartFrame(PartRow part, long offset, TableRow? axes)
    {
        if (axes is not { } row)
            return null;

        var origin = new ModelVector3D(ReadOriginCoordinate(part.CoordsysX, offset + 32),
            ReadOriginCoordinate(part.CoordsysY, offset + 40), ReadOriginCoordinate(part.CoordsysZ, offset + 48));
        return new ModelPartFrame(origin, row.AsCoordsysAxes());
    }

    private static double ReadOriginCoordinate(double value, long offset)
    {
        if (!double.IsFinite(value))
            throw FormatError.At("part coordinate system origin must be finite", offset);
        return value;
    }

    private static ModelPartGeometry? ReadPartGeometry(PartRow part, long offset, ILookup<int, TableRow> roots,
        ILookup<int, TableRow> points)
    {
        if (FindLinkedRow(roots, part.GeometryTreeRootId, offset + 20, "geometry root") is not { } rootRow)
            return null;

        PartGeometryNodeRow root = rootRow.AsPartGeometryNode();
        IReadOnlyList<GeometryListPoint>? list = root.PointListId is int id
            ? GeometryPointListReader.Read(points[id], rootRow.Offset + 1 + 16)
            : null;
        return new ModelPartGeometry(root, list);
    }

    private static TableRow? FindLinkedRow(ILookup<int, TableRow> index, int id, long offset, string name)
    {
        if (id <= 0) return null;
        using var matches = index[id].GetEnumerator();
        if (!matches.MoveNext()) return null;
        TableRow row = matches.Current;
        if (matches.MoveNext())
            throw FormatError.At($"part has ambiguous {name} rows", offset);
        return row;
    }
}
