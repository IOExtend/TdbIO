using System.Globalization;

namespace TdbIO.Internal;

internal static class ModelBuilder
{
    public static TeklaModel Build(Db1Document doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        return BuildFromSections(doc, doc.ReadTables());
    }

    internal static TeklaModel BuildFromSections(Db1Document doc, IReadOnlyList<TableSection> sections)
    {
        ArgumentNullException.ThrowIfNull(doc);
        ArgumentNullException.ThrowIfNull(sections);

        // 1. Decoded active row collections (Marker == 0x0C excluded)
        var objRows = GetActiveRows(FindSection(sections, ObjectRow.TableKey, ObjectRow.ExpectedRowSize), ObjectRow.ExpectedRowSize, r => r.AsObject());
        var assRows = GetActiveRows(FindSection(sections, AssemblyRow.TableKey, AssemblyRow.ExpectedRowSize), AssemblyRow.ExpectedRowSize, r => r.AsAssembly());
        var partRows = GetActiveRows(FindSection(sections, PartRow.TableKey, PartRow.ExpectedRowSize), PartRow.ExpectedRowSize,
            r => (Row: r.AsPart(), Offset: r.Offset + 1, TimeId: r.DeletionTimeId));
        var boltRows = GetActiveRows(FindSection(sections, BoltRow.TableKey, BoltRow.ExpectedRowSize), BoltRow.ExpectedRowSize, r => (Row: r.AsBolt(), Offset: r.Offset + 1));
        var weldRows = GetActiveRows(FindSection(sections, WeldingRow.TableKey, WeldingRow.ExpectedRowSize), WeldingRow.ExpectedRowSize, r => r.AsWelding());
        var ptRows = GetActiveRows(FindSection(sections, PointRow.TableKey, PointRow.ExpectedRowSize), PointRow.ExpectedRowSize, r => (Row: r.AsPoint(), Offset: r.Offset + 1));
        var csysRows = GetActiveRows(FindSection(sections, CoordsysRow.TableKey, CoordsysRow.ExpectedRowSize), CoordsysRow.ExpectedRowSize, r => (Row: r.AsCoordsys(), Offset: r.Offset + 1));
        var paRows = GetActiveRows(FindSection(sections, PartAttrRow.TableKey, PartAttrRow.ExpectedRowSize), PartAttrRow.ExpectedRowSize, r => r.AsPartAttr());
        var numAttrRows = GetActiveRows(FindSection(sections, NumAttrRow.TableKey, NumAttrRow.ExpectedRowSize), NumAttrRow.ExpectedRowSize, r => r.AsNumAttr());
        var strAttrRows = GetActiveRows(FindSection(sections, StrAttrRow.TableKey, StrAttrRow.ExpectedRowSize), StrAttrRow.ExpectedRowSize, r => r.AsStrAttr());
        var numDefRows = GetActiveRows(FindSection(sections, NumAttrAttrRow.TableKey, NumAttrAttrRow.ExpectedRowSize), NumAttrAttrRow.ExpectedRowSize, r => (Row: r.AsNumAttrAttr(), Offset: r.Offset + 1));
        var strDefRows = GetActiveRows(FindSection(sections, StrAttrAttrRow.TableKey, StrAttrAttrRow.ExpectedRowSize), StrAttrAttrRow.ExpectedRowSize, r => r.AsStrAttrAttr());
        var phaseRows = GetActiveRows(FindSection(sections, ObjectPhaseRow.TableKey, ObjectPhaseRow.ExpectedRowSize), ObjectPhaseRow.ExpectedRowSize, r => r.AsObjectPhase());
        var partNumRows = GetActiveRows(FindSection(sections, PartNumberingRow.TableKey, PartNumberingRow.ExpectedRowSize), PartNumberingRow.ExpectedRowSize, r => r.AsPartNumbering());
        var assNumRows = GetActiveRows(FindSection(sections, AssemblyNumberingRow.TableKey, AssemblyNumberingRow.ExpectedRowSize), AssemblyNumberingRow.ExpectedRowSize, r => r.AsAssemblyNumbering());
        var objNumRows = GetActiveRows(FindSection(sections, ObjectNumberingRow.TableKey, ObjectNumberingRow.ExpectedRowSize), ObjectNumberingRow.ExpectedRowSize, r => r.AsObjectNumbering());
        var holeRows = GetActiveRows(FindSection(sections, BoltHoleRow.TableKey, BoltHoleRow.ExpectedRowSize), BoltHoleRow.ExpectedRowSize,
            r => (Row: r.AsBoltHole(), Offset: r.Offset + 1, TimeId: r.CreationTimeId));
        var boltPtRows = GetActiveRows(FindSection(sections, BoltHolePointsRow.TableKey, BoltHolePointsRow.ExpectedRowSize), BoltHolePointsRow.ExpectedRowSize, r => (Row: r.AsBoltHolePoints(), Offset: r.Offset + 1));

        // 2. Primary lookups
        var objects = new Dictionary<int, ObjectRow>(objRows.Count);
        foreach (var o in objRows) objects[o.Id] = o;

        var stringPool = new StringPoolReader(sections).ReadTextValues();

        var points = new Dictionary<int, ModelPoint>(ptRows.Count);
        foreach (var (pt, offset) in ptRows) points[pt.Id] = new ModelPoint(pt.Id, pt.X, pt.Y, pt.Z) { Offset = offset };

        var coords = new Dictionary<int, ModelCoordsys>(csysRows.Count);
        foreach (var (cs, offset) in csysRows) coords[cs.Id] = new ModelCoordsys(cs.Id, cs.X, cs.Y, cs.Z, cs.Length) { Offset = offset };

        var partAxes = TableRowIndex.Create(sections, CoordsysAxesRow.TableKey, CoordsysAxesRow.ExpectedRowSize, CoordsysAxesRow.IdOffset);
        var geometryRoots = TableRowIndex.Create(sections, PartGeometryNodeRow.TableKey, PartGeometryNodeRow.ExpectedRowSize);
        var geometryPoints = TableRowIndex.Create(sections, GeometryPointListRow.TableKey, GeometryPointListRow.ExpectedRowSize);
        var positioning = TableRowIndex.Create(sections, PositioningRow.TableKey, PositioningRow.ExpectedRowSize);

        var partAttrs = new Dictionary<int, PartAttrRow>(paRows.Count);
        foreach (var pa in paRows) partAttrs[pa.Id] = pa;

        var phases = new Dictionary<int, int>(phaseRows.Count);
        foreach (var ph in phaseRows) phases[ph.ObjectId] = ph.PhaseNumber;

        var partNumbering = new Dictionary<int, PartNumberingRow>(partNumRows.Count);
        foreach (var pn in partNumRows) partNumbering[pn.Id] = pn;

        var assNumbering = new Dictionary<int, AssemblyNumberingRow>(assNumRows.Count);
        foreach (var an in assNumRows) assNumbering[an.Id] = an;

        var objNumberIds = new Dictionary<int, int>(objNumRows.Count);
        foreach (var on in objNumRows) objNumberIds[on.Id] = on.NumberingEntryId;

        // 3. User & System Attributes
        var numDefs = new Dictionary<int, (string Name, double Value, long Offset)>(numDefRows.Count);
        foreach (var (nd, offset) in numDefRows)
            if (!string.IsNullOrEmpty(nd.Name))
                numDefs[nd.Id] = (nd.Name, nd.Value, offset + 8);

        var strDefs = new Dictionary<int, (string Name, string Value)>(strDefRows.Count);
        foreach (var sd in strDefRows)
        {
            if (string.IsNullOrEmpty(sd.Name)) continue;
            string val = !string.IsNullOrEmpty(sd.Value)
                ? sd.Value
                : (sd.ValueId > 0 && stringPool.TryGetValue(sd.ValueId, out var spVal) ? spVal : string.Empty);
            strDefs[sd.Id] = (sd.Name, val);
        }

        var numAttrsByObj = new Dictionary<int, Dictionary<string, double>>();
        var numAttrOffsetsByObj = new Dictionary<int, Dictionary<string, long>>();
        foreach (var na in numAttrRows)
        {
            if (numDefs.TryGetValue(na.AttrId, out var def))
            {
                if (!numAttrsByObj.TryGetValue(na.FatherId, out var dict))
                    numAttrsByObj[na.FatherId] = dict = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                dict[def.Name] = def.Value;

                if (!numAttrOffsetsByObj.TryGetValue(na.FatherId, out var offDict))
                    numAttrOffsetsByObj[na.FatherId] = offDict = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
                offDict[def.Name] = def.Offset;
            }
        }

        var strAttrsByObj = new Dictionary<int, Dictionary<string, string>>();
        foreach (var sa in strAttrRows)
        {
            if (strDefs.TryGetValue(sa.AttrId, out var def))
            {
                if (!strAttrsByObj.TryGetValue(sa.FatherId, out var dict))
                    strAttrsByObj[sa.FatherId] = dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                dict[def.Name] = def.Value;
            }
        }

        // 4. Build Assemblies
        var assemblies = new List<ModelAssembly>(assRows.Count);
        var assembliesById = new Dictionary<int, ModelAssembly>(assRows.Count);
        foreach (var a in assRows)
        {
            var obj = objects.GetValueOrDefault(a.Id);
            int phase = phases.GetValueOrDefault(a.Id);
            int anId = objNumberIds.TryGetValue(a.Id, out int mappedAnId) ? mappedAnId : a.Id;
            assNumbering.TryGetValue(anId, out var an);
            var numAttrs = numAttrsByObj.GetValueOrDefault(a.Id);
            var strAttrs = strAttrsByObj.GetValueOrDefault(a.Id);

            var assembly = new ModelAssembly(
                a.Id,
                obj.Guid,
                obj.Type,
                obj.Subtype,
                phase,
                obj.ParentId > 0 ? obj.ParentId : null,
                a.Name,
                an.Prefix ?? string.Empty,
                an.StartNumber,
                an.FPos,
                a.Type,
                a.Class,
                strAttrs,
                numAttrs)
            {
                NumericAttributeOffsets = numAttrOffsetsByObj.GetValueOrDefault(a.Id)
            };

            assemblies.Add(assembly);
            assembliesById[a.Id] = assembly;
        }

        // 5. Build Parts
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

            var numAttrs = numAttrsByObj.GetValueOrDefault(p.Id);
            var strAttrs = strAttrsByObj.GetValueOrDefault(p.Id);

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
            var (explicitPlate, numericPlate) = ReadPlateGeometry(obj, pa, profile, paramStr, localFrame, geometry, positionRow,
                startPt, endPt);
            Guid? catalogShapeId = obj is { Type: 2, Subtype: 5 } && pa is { ObjType: 2, FormType: 105, Profile: "" } &&
                Guid.TryParseExact(paramStr, "D", out var shapeId) ? shapeId : null;
            ModelRoundSection? round = polybeamPath is null ? ParametricSectionReader.ReadRound(obj, pa, paramStr) :
                ParametricSectionReader.ReadPolybeamRound(obj, pa, paramStr, position);
            ModelISectionPlacement? sectionPlacement = ReadISectionPlacement(obj, position);
            if (obj.Type == 38 && round.HasValue && ParametricSectionReader.HasUnshiftedSectionPosition(position))
                sectionPlacement = new(0, 0);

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
                NumericAttributeOffsets = numAttrOffsetsByObj.GetValueOrDefault(p.Id),
                LocalFrame = localFrame,
                LocalAxesCreationTimeId = savedAxes?.CreationTimeId,
                PartRecordTimeId = partTimeId,
                StoredGeometry = geometry,
                CatalogShapeId = catalogShapeId,
                CatalogShapeFrame = catalogShapeId.HasValue && ParametricSectionReader.HasUnshiftedSectionPosition(position)
                    ? localFrame : null,
                HasCatalogShapeDepthTwo = catalogShapeId.HasValue && ParametricSectionReader.HasCatalogShapeDepthTwoPosition(position),
                CatalogOutlineDepthMode = ParametricSectionReader.ReadCatalogOutlineDepthMode(obj, pa, position),
                PolybeamPath = polybeamPath,
                HasDefaultPositioning = positionRow is { } saved && saved.Body.Span[sizeof(int)..].IndexOfAnyExcept((byte)0) < 0,
                StoredPositioning = position,
                PositioningCreationTimeId = positionRow?.CreationTimeId,
                ISectionPlacement = sectionPlacement,
                TaperedISection = ParametricSectionReader.ReadTaperedISection(obj, pa, paramStr, position, localFrame, startPt),
                RoundSection = round,
                RoundSectionDepthOffset = ParametricSectionReader.ReadRoundDepthOffset(pa, round, position, localFrame, startPt),
                AngleSection = angle,
                AngleSectionPlacement = angle.HasValue ? ParametricSectionReader.ReadAnglePlacement(position) : null,
                RectangularSection = rectangle ?? sweptRectangle,
                TaperedRectangularSection = ParametricSectionReader.ReadTaperedRectangle(obj, pa, paramStr),
                RectangularSectionPlacement = rectangle is { } section
                    ? ParametricSectionReader.ReadRectanglePlacement(section, pa.Profile == "PL", obj.Type == 11, position)
                    : null,
                PolybeamRectangularPlacement = sweptPlacement,
                ChannelSectionPlacement = ParametricSectionReader.ReadChannelPlacement(obj, pa, paramStr, position),
                CenteredPlateGeometry = explicitPlate,
                NumericPlateGeometry = numericPlate,
            };

            parts.Add(part);
            partsById[p.Id] = part;
        }
        LinkGeometryOperations(sections, partsById);

        // 6. Build Bolts and Bolt Holes
        var boltAttributes = TableRowIndex.Create(sections, BoltAttrRow.TableKey, BoltAttrRow.ExpectedRowSize);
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
            var numAttrs = numAttrsByObj.GetValueOrDefault(b.Id);
            var strAttrs = strAttrsByObj.GetValueOrDefault(b.Id);
            ModelBoltPointList? pointList = b.PolygonId > 0
                ? new ModelBoltPointList(b.PolygonId, GeometryPointListReader.Read(geometryPoints[b.PolygonId], bodyOffset + 20))
                : null;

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
                NumericAttributeOffsets = numAttrOffsetsByObj.GetValueOrDefault(b.Id),
                HoleSpans = spans,
                HoleCreationTimeIds = (holeGroup.EarliestTimeId, holeGroup.LatestTimeId),
                Penetrations = BoltPenetrationReader.Read(holes, spans, pointList),
                StoredAttributes = TableRowIndex.FindUnique(boltAttributes, b.BoltAttrId)?.AsBoltAttr(),
                StoredPositioning = TableRowIndex.FindUnique(positioning, b.PositioningAttrId)?.AsPositioning(),
                StoredPointList = pointList
            };

            var connectedParts = new List<ModelPart>();
            foreach (var h in holes)
            {
                if (h.Part != null && !connectedParts.Contains(h.Part))
                    connectedParts.Add(h.Part);
            }
            bolt.ConnectedParts = connectedParts;

            bolts.Add(bolt);
            boltsById[b.Id] = bolt;
        }

        // 7. Build Welds
        var welds = new List<ModelWeld>(weldRows.Count);
        var weldsById = new Dictionary<int, ModelWeld>(weldRows.Count);
        foreach (var w in weldRows)
        {
            var obj = objects.GetValueOrDefault(w.Id);
            int phase = phases.GetValueOrDefault(w.Id);
            var numAttrs = numAttrsByObj.GetValueOrDefault(w.Id);
            var strAttrs = strAttrsByObj.GetValueOrDefault(w.Id);

            var weld = new ModelWeld(
                w.Id,
                obj.Guid,
                obj.Type,
                obj.Subtype,
                phase,
                obj.ParentId > 0 ? obj.ParentId : null,
                obj.AssemblyId > 0 ? obj.AssemblyId : null,
                w.CommonAttrId,
                strAttrs,
                numAttrs)
            {
                NumericAttributeOffsets = numAttrOffsetsByObj.GetValueOrDefault(w.Id)
            };

            welds.Add(weld);
            weldsById[w.Id] = weld;
        }

        // 8. Link Assemblies, Parts, Bolts and Welds
        var partsByAssembly = new Dictionary<int, List<ModelPart>>();
        foreach (var part in parts)
        {
            if (part.AssemblyId.HasValue && assembliesById.TryGetValue(part.AssemblyId.Value, out var ass))
            {
                part.Assembly = ass;
                if (!partsByAssembly.TryGetValue(ass.Id, out var assParts))
                    partsByAssembly[ass.Id] = assParts = new List<ModelPart>();
                assParts.Add(part);
            }
        }

        foreach (var assRow in assRows)
        {
            if (assembliesById.TryGetValue(assRow.Id, out var ass))
            {
                var assParts = partsByAssembly.GetValueOrDefault(ass.Id) ?? new List<ModelPart>();
                ass.Parts = assParts;

                ModelPart? main = null;
                if (assRow.MainPartId > 0)
                    main = partsById.GetValueOrDefault(assRow.MainPartId);
                ass.MainPart = main;

                var secondaries = new List<ModelPart>(assParts.Count);
                foreach (var p in assParts)
                {
                    if (p != main) secondaries.Add(p);
                }
                ass.Secondaries = secondaries;
            }
        }

        var boltsByPart = new Dictionary<int, List<ModelBolt>>();
        var boltsByAssembly = new Dictionary<int, List<ModelBolt>>();
        foreach (var bolt in bolts)
        {
            if (bolt.AssemblyId.HasValue && assembliesById.TryGetValue(bolt.AssemblyId.Value, out var ass))
            {
                bolt.Assembly = ass;
                if (!boltsByAssembly.TryGetValue(ass.Id, out var assBolts))
                    boltsByAssembly[ass.Id] = assBolts = new List<ModelBolt>();
                assBolts.Add(bolt);
            }

            foreach (var cp in bolt.ConnectedParts)
            {
                if (!boltsByPart.TryGetValue(cp.Id, out var partBolts))
                    boltsByPart[cp.Id] = partBolts = new List<ModelBolt>();
                if (!partBolts.Contains(bolt))
                    partBolts.Add(bolt);

                if (cp.Assembly != null)
                {
                    if (!boltsByAssembly.TryGetValue(cp.Assembly.Id, out var assBolts))
                        boltsByAssembly[cp.Assembly.Id] = assBolts = new List<ModelBolt>();
                    if (!assBolts.Contains(bolt))
                        assBolts.Add(bolt);
                }
            }
        }

        foreach (var part in parts)
            part.Bolts = boltsByPart.GetValueOrDefault(part.Id) ?? (IReadOnlyList<ModelBolt>)Array.Empty<ModelBolt>();

        foreach (var ass in assemblies)
            ass.Bolts = boltsByAssembly.GetValueOrDefault(ass.Id) ?? (IReadOnlyList<ModelBolt>)Array.Empty<ModelBolt>();

        var reinforcementNumbering = new Dictionary<int, ReinforcementNumberingRow>();
        foreach (var row in GetActiveRows(FindSection(sections, ReinforcementNumberingRow.TableKey,
                     ReinforcementNumberingRow.ExpectedRowSize), ReinforcementNumberingRow.ExpectedRowSize,
                     r => r.AsReinforcementNumbering()))
        {
            reinforcementNumbering[row.Id] = row;
        }

        var remainingObjectsById = new Dictionary<int, ModelObject>();
        foreach (var o in objRows)
        {
            if (!assembliesById.ContainsKey(o.Id) &&
                !partsById.ContainsKey(o.Id) &&
                !boltsById.ContainsKey(o.Id) &&
                !weldsById.ContainsKey(o.Id))
            {
                int phase = phases.GetValueOrDefault(o.Id);
                var numAttrs = numAttrsByObj.GetValueOrDefault(o.Id);
                var strAttrs = strAttrsByObj.GetValueOrDefault(o.Id);
                var numericOffsets = numAttrOffsetsByObj.GetValueOrDefault(o.Id);
                if (o.Type == ModelReinforcement.TypeCode)
                {
                    ReinforcementNumberingRow? numbering = objNumberIds.TryGetValue(o.Id, out int entry)
                        && reinforcementNumbering.TryGetValue(entry, out var stored) ? stored : null;
                    remainingObjectsById[o.Id] = new ModelReinforcement(o, phase, numbering, strAttrs, numAttrs)
                    {
                        NumericAttributeOffsets = numericOffsets,
                    };
                }
                else if (o is { Type: ModelGeneratedReinforcementGroup.TypeCode, Subtype: 0 })
                {
                    remainingObjectsById[o.Id] = new ModelGeneratedReinforcementGroup(o, phase, strAttrs, numAttrs)
                    {
                        NumericAttributeOffsets = numericOffsets,
                    };
                }
                else if (o is { Type: ModelReinforcementSplice.TypeCode, Subtype: 0 })
                {
                    remainingObjectsById[o.Id] = new ModelReinforcementSplice(o, phase, strAttrs, numAttrs)
                    {
                        NumericAttributeOffsets = numericOffsets,
                    };
                }
                else if (o is { Type: ModelPourObject.TypeCode, Subtype: 0 })
                {
                    remainingObjectsById[o.Id] = new ModelPourObject(o, phase, strAttrs, numAttrs)
                    {
                        NumericAttributeOffsets = numericOffsets,
                    };
                }
                else if (o is { Type: ModelPourUnit.TypeCode, Subtype: 0 })
                {
                    remainingObjectsById[o.Id] = new ModelPourUnit(o, phase, strAttrs, numAttrs)
                    {
                        NumericAttributeOffsets = numericOffsets,
                    };
                }
                else if (o is { Type: ModelRebarLegSurface.TypeCode, Subtype: 1 })
                {
                    remainingObjectsById[o.Id] = new ModelRebarLegSurface(o, phase, strAttrs, numAttrs)
                    {
                        NumericAttributeOffsets = numericOffsets,
                    };
                }
                else if (o is { Type: ModelRebarModifier.TypeCode, Subtype: ModelRebarModifier.EndDetailSubtype or ModelRebarModifier.SplitterSubtype })
                {
                    remainingObjectsById[o.Id] = new ModelRebarModifier(o, phase, strAttrs, numAttrs)
                    {
                        NumericAttributeOffsets = numericOffsets,
                    };
                }
                else
                {
                    remainingObjectsById[o.Id] = new ModelObject(
                        o.Id, o.Guid, o.Type, o.Subtype, phase,
                        o.ParentId > 0 ? o.ParentId : null, o.AssemblyId > 0 ? o.AssemblyId : null, strAttrs, numAttrs)
                    {
                        NumericAttributeOffsets = numericOffsets,
                    };
                }
            }
        }

        ModelObject? FindObject(int id)
        {
            if (assembliesById.TryGetValue(id, out var a)) return a;
            if (partsById.TryGetValue(id, out var p)) return p;
            if (boltsById.TryGetValue(id, out var b)) return b;
            if (weldsById.TryGetValue(id, out var w)) return w;
            if (remainingObjectsById.TryGetValue(id, out var g)) return g;
            return null;
        }

        // Link welds
        var weldsByPart = new Dictionary<int, List<ModelWeld>>();
        var weldsByAssembly = new Dictionary<int, List<ModelWeld>>();
        foreach (var weld in welds)
        {
            if (weld.AssemblyId.HasValue && assembliesById.TryGetValue(weld.AssemblyId.Value, out var ass))
            {
                weld.Assembly = ass;
                if (!weldsByAssembly.TryGetValue(ass.Id, out var assWelds))
                    weldsByAssembly[ass.Id] = assWelds = new List<ModelWeld>();
                assWelds.Add(weld);
            }

            // Resolve weld parent from complete object index (including generic connections/components)
            if (weld.ParentId.HasValue)
            {
                var parent = FindObject(weld.ParentId.Value);
                if (parent != null)
                {
                    weld.Parent = parent;
                    if (weld.Assembly == null)
                    {
                        if (parent is ModelAssembly parentAss)
                            weld.Assembly = parentAss;
                        else if (parent is ModelPart parentPart)
                            weld.Assembly = parentPart.Assembly;
                        else if (parent.AssemblyId.HasValue && assembliesById.TryGetValue(parent.AssemblyId.Value, out var objAss))
                            weld.Assembly = objAss;
                    }
                }
            }

            if (weld.Assembly != null)
            {
                if (!weldsByAssembly.TryGetValue(weld.Assembly.Id, out var assWelds))
                    weldsByAssembly[weld.Assembly.Id] = assWelds = new List<ModelWeld>();
                if (!assWelds.Contains(weld))
                    assWelds.Add(weld);
            }
        }

        foreach (var part in parts)
            part.Welds = weldsByPart.GetValueOrDefault(part.Id) ?? (IReadOnlyList<ModelWeld>)Array.Empty<ModelWeld>();

        foreach (var ass in assemblies)
            ass.Welds = weldsByAssembly.GetValueOrDefault(ass.Id) ?? (IReadOnlyList<ModelWeld>)Array.Empty<ModelWeld>();

        var reinforcements = remainingObjectsById.Values.OfType<ModelReinforcement>().ToList();
        LinkReinforcementHosts(sections, reinforcements, FindObject);
        var reinforcementSplices = remainingObjectsById.Values.OfType<ModelReinforcementSplice>().ToList();
        LinkReinforcementSplices(sections, reinforcementSplices, FindObject);
        var planeOperations = LinkPlaneOperations(sections, partAxes, FindObject);
        var reinforcementValues = TableRowIndex.Create(sections, ReinforcementPathReader.PointTableKey,
            ReinforcementPathReader.PointRowSize);
        LinkReinforcementGeometry(sections, reinforcements, partAxes, stringPool, reinforcementValues);
        ReinforcementSubtype9Reader.Link(sections, reinforcements, stringPool, geometryPoints, partAxes,
            reinforcementValues, FindObject);
        var rebarLegSurfaces = remainingObjectsById.Values.OfType<ModelRebarLegSurface>().ToList();
        ReinforcementLegSurfaceReader.Link(sections, reinforcements, rebarLegSurfaces, FindObject);
        var rebarModifiers = remainingObjectsById.Values.OfType<ModelRebarModifier>().ToList();
        ReinforcementModifierReader.Link(sections, rebarModifiers, geometryPoints, partAxes, reinforcementValues);
        var generatedGroups = remainingObjectsById.Values.OfType<ModelGeneratedReinforcementGroup>().ToList();
        GeneratedReinforcementGroupReader.Link(sections, generatedGroups, FindObject, objNumberIds, reinforcementNumbering,
            reinforcementValues);

        var pours = remainingObjectsById.Values.OfType<ModelPourObject>().ToList();
        var pourUnits = remainingObjectsById.Values.OfType<ModelPourUnit>().ToList();
        PourObjectReader.Link(sections, pours, pourUnits);

        // 9. All objects list
        var allObjects = new List<ModelObject>(assemblies.Count + parts.Count + bolts.Count + welds.Count + remainingObjectsById.Count);
        allObjects.AddRange(assemblies);
        allObjects.AddRange(parts);
        allObjects.AddRange(bolts);
        allObjects.AddRange(welds);
        allObjects.AddRange(remainingObjectsById.Values);

        return new TeklaModel(doc, doc.ModelGuid, assemblies, parts, bolts, welds, allObjects, sections)
        {
            PlaneOperations = planeOperations,
            Reinforcements = reinforcements.AsReadOnly(),
            ReinforcementSplices = reinforcementSplices.AsReadOnly(),
            GeneratedReinforcementGroups = generatedGroups.AsReadOnly(),
            RebarLegSurfaces = rebarLegSurfaces.AsReadOnly(),
            RebarModifiers = rebarModifiers.AsReadOnly(),
            PourObjects = pours.AsReadOnly(),
            PourUnits = pourUnits.AsReadOnly(),
        };
    }

    private static void LinkReinforcementSplices(IReadOnlyList<TableSection> sections,
        IReadOnlyList<ModelReinforcementSplice> splices, Func<int, ModelObject?> findObject)
    {
        if (splices.Count == 0) return;
        var rows = TableRowIndex.Create(sections, ReinforcementSpliceRow.TableKey, ReinforcementSpliceRow.ExpectedRowSize);
        var byReinforcement = new Dictionary<ModelReinforcement, List<ModelReinforcementSplice>>();
        foreach (var splice in splices)
        {
            if (TableRowIndex.FindUnique(rows, splice.Id) is not { } row) continue;
            var stored = row.AsReinforcementSplice();
            splice.StoredSplice = stored;
            splice.StoredSpliceOffset = row.Offset + 1;
            splice.FirstReinforcement = findObject(stored.FirstReinforcementId) as ModelReinforcement;
            splice.SecondReinforcement = findObject(stored.SecondReinforcementId) as ModelReinforcement;
            AddReference(splice.FirstReinforcement, splice);
            if (splice.SecondReinforcement != splice.FirstReinforcement)
                AddReference(splice.SecondReinforcement, splice);
        }

        foreach (var (reinforcement, linked) in byReinforcement)
            reinforcement.Splices = linked.AsReadOnly();

        void AddReference(ModelReinforcement? reinforcement, ModelReinforcementSplice splice)
        {
            if (reinforcement is null) return;
            if (!byReinforcement.TryGetValue(reinforcement, out var linked))
                byReinforcement.Add(reinforcement, linked = []);
            linked.Add(splice);
        }
    }

    private static void LinkReinforcementHosts(IReadOnlyList<TableSection> sections,
        List<ModelReinforcement> reinforcements, Func<int, ModelObject?> findObject)
    {
        if (reinforcements.Count == 0 ||
            FindSection(sections, RelationRow.TableKey, RelationRow.ExpectedRowSize) is not { } section)
            return;

        var hostIds = new Dictionary<int, int?>();
        foreach (var row in section.Rows)
        {
            if (row.Marker != 4) continue;
            ReadOnlySpan<byte> body = row.Body.Span;
            if (Bytes.I32(body, 4) != ModelReinforcement.TypeCode) continue;
            int hostId = Bytes.I32(body, 8);
            int reinforcementId = Bytes.I32(body, 12);
            if (!hostIds.TryAdd(reinforcementId, hostId) && hostIds[reinforcementId] != hostId)
                hostIds[reinforcementId] = null;
        }

        foreach (var reinforcement in reinforcements)
        {
            if (hostIds.GetValueOrDefault(reinforcement.Id) is not int hostId || hostId <= 0) continue;
            reinforcement.HostId = hostId;
            reinforcement.Host = findObject(hostId);
        }
    }

    private static void LinkReinforcementGeometry(IReadOnlyList<TableSection> sections,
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
                        : ReinforcementFlexibleSpacing.Resolve(reinforcement, localFrame) ?? ResolveUniformGroup(reinforcement, basis));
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

    private static ModelReinforcementGroupPlacement? ResolveUniformGroup(ModelReinforcement reinforcement, TableRow basis)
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
            return span / (count - 1) > 1e-6 ? new ModelReinforcementGroupPlacement(count, delta) : null;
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

    private static IReadOnlyList<ModelPlaneOperation> LinkPlaneOperations(IReadOnlyList<TableSection> sections,
        ILookup<int, TableRow> directions, Func<int, ModelObject?> findObject)
    {
        var rows = sections.Where(section => section.Key == RelationRow.TableKey
                && section.RowSize == RelationRow.ExpectedRowSize)
            .SelectMany(section => section.Rows)
            .Where(row => row.IsActive && Bytes.I32(row.Body.Span, 4) is 9 or 12)
            .ToArray();
        if (rows.Length == 0) return [];

        var origins = TableRowIndex.Create(sections, CoordsysRow.TableKey, CoordsysRow.ExpectedRowSize);
        var operations = new List<ModelPlaneOperation>();
        var byTarget = new Dictionary<ModelObject, List<ModelPlaneOperation>>();
        foreach (var row in rows)
        {
            RelationRow relation = row.AsRelation();
            if (findObject(relation.Id1) is not { } target) continue;
            target.StoredPlaneOperationCount++;
            if (findObject(relation.Id2) is not { } operand ||
                operand.Type != relation.Type || TableRowIndex.FindUnique(origins, operand.Id) is not { } origin)
                continue;

            CoordsysRow coordinates = origin.AsCoordsys();
            if (TableRowIndex.FindUnique(directions, coordinates.AttrId) is not { } basis)
                continue;

            long bodyOffset = origin.Offset + 1;
            ValidatePlaneCoordinate(coordinates.X, bodyOffset + 8);
            ValidatePlaneCoordinate(coordinates.Y, bodyOffset + 16);
            ValidatePlaneCoordinate(coordinates.Z, bodyOffset + 24);
            ValidatePlaneCoordinate(coordinates.Length, bodyOffset + 32);
            CoordsysAxesRow axes = basis.AsCoordsysAxes();
            ModelVector3D a = axes.FirstDirection, b = axes.SecondDirection;
            var cross = new ModelVector3D(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
            double length = double.Hypot(double.Hypot(cross.X, cross.Y), cross.Z);
            if (!double.IsFinite(length) || length == 0)
                throw FormatError.At("plane operation directions must define a plane", basis.Offset + 1);

            var normal = new ModelVector3D(cross.X / length, cross.Y / length, cross.Z / length);
            var operation = new ModelPlaneOperation(relation, target, operand, coordinates, axes, normal)
            {
                RelationCreationTimeId = row.CreationTimeId,
            };
            operations.Add(operation);
            if (!byTarget.TryGetValue(target, out var list))
                byTarget.Add(target, list = []);
            list.Add(operation);
        }
        foreach (var (target, list) in byTarget) target.PlaneOperations = list.AsReadOnly();
        return operations.AsReadOnly();

        static void ValidatePlaneCoordinate(double value, long offset)
        {
            if (!double.IsFinite(value))
                throw FormatError.At("plane operation coordinate system values must be finite", offset);
        }
    }

    private static void LinkGeometryOperations(IReadOnlyList<TableSection> sections, Dictionary<int, ModelPart> parts)
    {
        var operationsByTarget = new Dictionary<int, List<ModelPartGeometryOperation>>();
        foreach (TableSection section in sections)
        {
            if (section.Key != RelationRow.TableKey || section.RowSize != RelationRow.ExpectedRowSize)
                continue;

            foreach (TableRow row in section.Rows)
            {
                if (!row.IsActive || Bytes.I32(row.Body.Span, 4) is not (11 or 38 or 39))
                    continue;

                RelationRow relation = row.AsRelation();
                if (!parts.TryGetValue(relation.Id1, out var target) || target.Type != 2 ||
                    !parts.TryGetValue(relation.Id2, out var operand) || operand.Type != relation.Type ||
                    (operand.Type, operand.Subtype) is not ((11, 0 or 1 or 2) or (38, 0) or (39, 1)))
                    continue;

                if (!operationsByTarget.TryGetValue(target.Id, out var operations))
                    operationsByTarget.Add(target.Id, operations = []);

                var operation = new ModelPartGeometryOperation(relation, operand);
                operations.Add(operation);
                if (operation.IsCut)
                    operand.IsCuttingOperand = true;
            }
        }

        foreach (var (target, operations) in operationsByTarget)
            parts[target].GeometryOperations = operations.AsReadOnly();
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

    private static (ModelPlateGeometry? ExplicitPlate, ModelPlateGeometry? NumericPlate) ReadPlateGeometry(
        ObjectRow obj, PartAttrRow attributes, string profile, string parameters, ModelPartFrame? frame,
        ModelPartGeometry? geometry, TableRow? positioning, ModelPoint? start, ModelPoint? end)
    {
        if (obj.Subtype != 1 || obj.Type is not (2 or 11 or 39) || frame is not { } basis ||
            geometry is not { Root.KindCode: 1, Points: { Count: >= 3 } points } ||
            positioning is not { } row)
            return default;

        if (obj.Type == 39)
        {
            if (attributes is not { ObjType: 39, FormType: 2, Profile: "PL" } ||
                points.Count != 3 || points.Any(p => p.Code != 0) ||
                !ParametricSectionReader.HasUnshiftedSectionPosition(row.AsPositioning()) ||
                !CenteredPlateReader.TryReadThickness(parameters.AsSpan(), out double bevelDepth))
                return default;
            return (CenteredPlateReader.Read(bevelDepth, basis, points), null);
        }

        if (obj.Type == 11 && attributes is { ObjType: 11, FormType: 2 or 62 } &&
            string.Equals(attributes.Profile, "BL", StringComparison.OrdinalIgnoreCase))
            return (CenteredPlateReader.ReadPolygonalCut(parameters.AsSpan(), basis, points, row.Body.Span, start), null);

        if (!CenteredPlateReader.HasSupportedPositioning(row.Body.Span))
        {
            if (obj.Type == 11 && attributes is { ObjType: 11, FormType: 2, Profile: "" } &&
                CenteredPlateReader.TryReadThickness(parameters.AsSpan(), out double toolThickness))
                return (null, CenteredPlateReader.ReadEdgeReferencedPlate(toolThickness, basis, points, row.Body.Span, start, end));

            if (obj.Type == 2 && attributes is { ObjType: 2, FormType: 2, Profile: "PL" } &&
                CenteredPlateReader.TryReadThickness(parameters.AsSpan(), out double positionedThickness))
                return (CenteredPlateReader.ReadShiftedDepthPlate(positionedThickness, basis, points, row.Body.Span, start) ??
                    CenteredPlateReader.ReadEdgeReferencedPlate(positionedThickness, basis, points, row.Body.Span, start, end), null);
            return default;
        }

        bool numericForm = attributes.FormType == 82 ||
            (obj.Type == 11 && attributes.FormType == 2 && row.Body.Span[sizeof(int)..].IndexOfAnyExcept((byte)0) < 0);
        if (numericForm && attributes is { Profile: "" } && attributes.ObjType == obj.Type &&
            CenteredPlateReader.TryReadThickness(parameters.AsSpan(), out double numericThickness))
        {
            var numericPlate = obj.Type == 2
                ? CenteredPlateReader.ReadNumericSlab(numericThickness, basis, points, row.Body.Span, start)
                : CenteredPlateReader.Read(numericThickness, basis, points);
            return (null, numericPlate);
        }

        if (obj.Type == 11 && (attributes is not { ObjType: 11, FormType: 2 } ||
            !string.Equals(attributes.Profile, "PL", StringComparison.OrdinalIgnoreCase) ||
            row.Body.Span[sizeof(int)..].IndexOfAnyExcept((byte)0) >= 0))
            return default;

        if (CenteredPlateReader.TryReadPlateProfile(profile, out double thickness))
            return (CenteredPlateReader.Read(thickness, basis, points), null);

        return default;
    }

    private static ModelISectionPlacement? ReadISectionPlacement(ObjectRow part, PositioningRow? positioning)
    {
        if (part is not { Type: 2, Subtype: 0 } || positioning is not
            { Field4: 0, Field8: 0, Field12: 0, Field16: 0, Field20: 0, Field24: 0,
              PlaneOffset: 0, Field36: 0, Field40: 0, DepthOffset: 0 } row)
            return null;

        return (row.PlaneCode, row.DepthCode) switch
        {
            (0, 0) => new(0, 0),
            (1, 0) => new(0.5, 0),
            (2, 0) => new(-0.5, 0),
            (1, 2) => new(0.5, -0.5),
            _ => null,
        };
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

    private static List<T> GetActiveRows<T>(TableSection? section, int expectedSize, Func<TableRow, T> decode)
    {
        if (section == null || section.RowSize != expectedSize)
            return [];
        var list = new List<T>(section.Rows.Count);
        for (int i = 0; i < section.Rows.Count; i++)
        {
            var row = section.Rows[i];
            if (row.Marker == 0x0C) continue;
            list.Add(decode(row));
        }
        return list;
    }

    private static TableSection? FindSection(IReadOnlyList<TableSection> sections, int key, int rowSize)
    {
        for (int i = 0; i < sections.Count; i++)
        {
            var s = sections[i];
            if (s.Key == key && s.RowSize == rowSize)
                return s;
        }
        return null;
    }
}
