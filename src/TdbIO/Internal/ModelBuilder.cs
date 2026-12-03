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
        var partRows = GetActiveRows(FindSection(sections, PartRow.TableKey, PartRow.ExpectedRowSize), PartRow.ExpectedRowSize, r => (Row: r.AsPart(), Offset: r.Offset + 1));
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
        var holeRows = GetActiveRows(FindSection(sections, BoltHoleRow.TableKey, BoltHoleRow.ExpectedRowSize), BoltHoleRow.ExpectedRowSize, r => (Row: r.AsBoltHole(), Offset: r.Offset + 1));
        var boltPtRows = GetActiveRows(FindSection(sections, BoltHolePointsRow.TableKey, BoltHolePointsRow.ExpectedRowSize), BoltHolePointsRow.ExpectedRowSize, r => (Row: r.AsBoltHolePoints(), Offset: r.Offset + 1));

        // 2. Primary lookups
        var objects = new Dictionary<int, ObjectRow>(objRows.Count);
        foreach (var o in objRows) objects[o.Id] = o;

        var stringPool = new StringPoolReader(sections).ReadTextValues();

        var points = new Dictionary<int, ModelPoint>(ptRows.Count);
        foreach (var (pt, offset) in ptRows) points[pt.Id] = new ModelPoint(pt.Id, pt.X, pt.Y, pt.Z) { Offset = offset };

        var coords = new Dictionary<int, ModelCoordsys>(csysRows.Count);
        foreach (var (cs, offset) in csysRows) coords[cs.Id] = new ModelCoordsys(cs.Id, cs.X, cs.Y, cs.Z, cs.Length) { Offset = offset };

        var partAxes = IndexActiveRows(sections, CoordsysAxesRow.TableKey, CoordsysAxesRow.ExpectedRowSize, CoordsysAxesRow.IdOffset);
        var geometryRoots = IndexActiveRows(sections, PartGeometryNodeRow.TableKey, PartGeometryNodeRow.ExpectedRowSize);
        var geometryPoints = IndexActiveRows(sections, GeometryPointListRow.TableKey, GeometryPointListRow.ExpectedRowSize);
        var positioning = IndexActiveRows(sections, PositioningRow.TableKey, PositioningRow.ExpectedRowSize);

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
        foreach (var (p, pBodyOffset) in partRows)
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
            ModelPartFrame? localFrame = ReadPartFrame(p, pBodyOffset, partAxes);
            ModelPartGeometry? geometry = ReadPartGeometry(p, pBodyOffset, geometryRoots, geometryPoints);
            ModelPolybeamPath? polybeamPath = PolybeamPathReader.Read(obj, startPt, endPt, geometry);
            TableRow? positionRow = FindUniqueRow(positioning, p.PositioningAttrId);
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
                StoredGeometry = geometry,
                CatalogShapeId = catalogShapeId,
                CatalogShapeFrame = catalogShapeId.HasValue && ParametricSectionReader.HasUnshiftedSectionPosition(position)
                    ? localFrame : null,
                HasCatalogShapeDepthTwo = catalogShapeId.HasValue && ParametricSectionReader.HasCatalogShapeDepthTwoPosition(position),
                CatalogOutlineDepthMode = ParametricSectionReader.ReadCatalogOutlineDepthMode(obj, pa, position),
                PolybeamPath = polybeamPath,
                HasDefaultPositioning = positionRow is { } saved && saved.Body.Span[sizeof(int)..].IndexOfAnyExcept((byte)0) < 0,
                StoredPositioning = position,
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
        var boltAttributes = IndexActiveRows(sections, BoltAttrRow.TableKey, BoltAttrRow.ExpectedRowSize);
        var holesByBolt = new Dictionary<int, List<ModelBoltHole>>();
        foreach (var (h, offset) in holeRows)
        {
            if (!holesByBolt.TryGetValue(h.BoltId, out var list))
                holesByBolt[h.BoltId] = list = new List<ModelBoltHole>();

            var connectedPart = partsById.GetValueOrDefault(h.PartId);
            list.Add(new ModelBoltHole(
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
            var holes = holesByBolt.GetValueOrDefault(b.Id) ?? (IReadOnlyList<ModelBoltHole>)Array.Empty<ModelBoltHole>();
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
                ? new ModelBoltPointList(b.PolygonId, ReadGeometryPointList(geometryPoints[b.PolygonId], bodyOffset + 20))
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
                Penetrations = BoltPenetrationReader.Read(holes, spans, pointList),
                StoredAttributes = FindUniqueRow(boltAttributes, b.BoltAttrId)?.AsBoltAttr(),
                StoredPositioning = FindUniqueRow(positioning, b.PositioningAttrId)?.AsPositioning(),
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
        LinkReinforcementGeometry(sections, reinforcements, partAxes, stringPool);
        LinkReinforcementSubtype9(sections, reinforcements, stringPool, geometryPoints);

        // 9. All objects list
        var allObjects = new List<ModelObject>(assemblies.Count + parts.Count + bolts.Count + welds.Count + remainingObjectsById.Count);
        allObjects.AddRange(assemblies);
        allObjects.AddRange(parts);
        allObjects.AddRange(bolts);
        allObjects.AddRange(welds);
        allObjects.AddRange(remainingObjectsById.Values);

        return new TeklaModel(doc, doc.ModelGuid, assemblies, parts, bolts, welds, allObjects)
        {
            PlaneOperations = LinkPlaneOperations(sections, partAxes, FindObject),
            Reinforcements = reinforcements.AsReadOnly(),
        };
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

    private static void LinkReinforcementSubtype9(IReadOnlyList<TableSection> sections,
        IReadOnlyList<ModelReinforcement> reinforcements, IReadOnlyDictionary<int, string> stringPool,
        ILookup<int, TableRow> geometryPoints)
    {
        if (!reinforcements.Any(reinforcement => reinforcement.Subtype == 9)) return;
        var definitions = IndexActiveRows(sections, 113, 28, alternateRowSize: 36);
        if (definitions.Count == 0) return;

        var attributes = IndexActiveRows(sections, 114, 58);
        var blocks = IndexActiveRows(sections, 102, 60);
        var elements8 = IndexActiveRows(sections, 115, 28, alternateRowSize: 32);
        var elements12 = IndexActiveRows(sections, 117, 32);
        foreach (var reinforcement in reinforcements)
        {
            if (reinforcement.Subtype != 9 || FindUniqueRow(definitions, reinforcement.Id) is not { } definition)
                continue;

            const int elements8Offset = 8;
            const int elements12Offset = 12;
            var body = definition.Body.Span;
            if (body[16..].IndexOfAnyExcept((byte)0) >= 0) continue;
            long offset = definition.Offset + 1;
            var attribute = ReadReinforcementSubtype9Attributes(FindUniqueRow(attributes, Bytes.I32(body, 4)), stringPool);
            reinforcement.StoredSubtype9Definition = new ModelReinforcementSubtype9Definition(attribute,
                ReadReinforcementSubtype9Elements(Bytes.I32(body, elements8Offset), offset + elements8Offset,
                    blocks, elements8, geometryPoints),
                ReadReinforcementSubtype9Elements(Bytes.I32(body, elements12Offset), offset + elements12Offset,
                    blocks, elements12, geometryPoints));
        }
    }

    private static ReinforcementSubtype9Attributes? ReadReinforcementSubtype9Attributes(TableRow? row,
        IReadOnlyDictionary<int, string> stringPool)
    {
        if (row is not { } attribute) return null;
        var body = attribute.Body.Span;
        double value = Bytes.F64(body, 24);
        if (!double.IsFinite(value))
            throw FormatError.At("reinforcement subtype-9 attribute value must be finite", attribute.Offset + 25);

        return new ReinforcementSubtype9Attributes(Bytes.I32(body, 0),
            stringPool.GetValueOrDefault(Bytes.I32(body, 8)), stringPool.GetValueOrDefault(Bytes.I32(body, 12)),
            stringPool.GetValueOrDefault(Bytes.I32(body, 16)), stringPool.GetValueOrDefault(Bytes.I32(body, 20)), value);
    }

    private static IReadOnlyList<ReinforcementSubtype9Element> ReadReinforcementSubtype9Elements(int id, long linkOffset,
        ILookup<int, TableRow> blocks, ILookup<int, TableRow> elements, ILookup<int, TableRow> geometryPoints)
    {
        if (id == 0) return [];
        const int nextOffset = 4;
        const int countOffset = 8;
        const int firstElementOffset = 20;
        const int pointsOffset = 4;
        var seen = new HashSet<int>();
        var result = new List<ReinforcementSubtype9Element>();
        while (id != 0)
        {
            if (!seen.Add(id))
                throw FormatError.At("cycle in reinforcement subtype-9 list blocks", linkOffset);
            if (FindUniqueRow(blocks, id) is not { } block)
                throw FormatError.At("missing or ambiguous reinforcement subtype-9 list block", linkOffset);
            var body = block.Body.Span;
            long offset = block.Offset + 1;
            int count = Bytes.I32(body, countOffset);
            if (count < 0 || count > (body.Length - firstElementOffset) / sizeof(int))
                throw FormatError.At("invalid reinforcement subtype-9 list count", offset + countOffset);
            for (int i = 0; i < count; i++)
            {
                int at = firstElementOffset + i * sizeof(int);
                int elementId = Bytes.I32(body, at);
                if (FindUniqueRow(elements, elementId) is not { } element)
                    throw FormatError.At("missing or ambiguous reinforcement subtype-9 element", offset + at);

                int pointListId = Bytes.I32(element.Body.Span, pointsOffset);
                var points = ReadGeometryPointList(geometryPoints[pointListId], element.Offset + 1 + pointsOffset);
                result.Add(new ReinforcementSubtype9Element(elementId, pointListId, points));
            }
            id = Bytes.I32(body, nextOffset);
            linkOffset = offset + nextOffset;
        }
        return result.AsReadOnly();
    }

    private static void LinkReinforcementGeometry(IReadOnlyList<TableSection> sections,
        IReadOnlyList<ModelReinforcement> reinforcements, ILookup<int, TableRow> directions,
        IReadOnlyDictionary<int, string> stringPool)
    {
        if (reinforcements.Count == 0) return;
        var definitions = IndexActiveRows(sections, ReinforcementPathReader.DefinitionTableKey,
            ReinforcementPathReader.DefinitionRowSize);
        if (definitions.Count == 0) return;

        var origins = IndexActiveRows(sections, CoordsysRow.TableKey, CoordsysRow.ExpectedRowSize);
        var points = IndexActiveRows(sections, ReinforcementPathReader.PointTableKey, ReinforcementPathReader.PointRowSize);
        var attributes = IndexActiveRows(sections, ReinforcementPathReader.AttributeTableKey, ReinforcementPathReader.AttributeRowSize);
        var settings = IndexActiveRows(sections, ReinforcementPathReader.SettingsTableKey, ReinforcementPathReader.SettingsRowSize);
        foreach (var reinforcement in reinforcements)
        {
            if (FindUniqueRow(definitions, reinforcement.Id) is not { } definition) continue;
            TableRow? attribute = FindUniqueRow(attributes,
                Bytes.I32(definition.Body.Span, ReinforcementPathReader.AttributeIdOffset));
            TableRow? setting = attribute is { } stored
                ? FindUniqueRow(settings, Bytes.I32(stored.Body.Span, ReinforcementPathReader.SettingsIdOffset))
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
            if (FindUniqueRow(origins, reinforcement.Id) is not { } origin) continue;
            const int idOffset = ReinforcementPathReader.ReferencePathIdOffset;
            int first = Bytes.I32(definition.Body.Span, idOffset);
            CoordsysRow frame = origin.AsCoordsys();
            if (first == 0 || FindUniqueRow(directions, frame.AttrId) is not { } basis)
                continue;

            reinforcement.ReferencePath = ReinforcementPathReader.Read(first, definition.Offset + 1 + idOffset,
                frame, origin.Offset + 1, basis, points);
            if (attribute is not { } attributeRow || setting is not { } settingRow) continue;
            if (reinforcement.Subtype == 1)
            {
                bool countInDefinition = reinforcement.Distribution?.DefinitionBarCount is not null;
                if (HasTranslatedGroupDefinition(definition, attributeRow, settingRow, countInDefinition))
                {
                    reinforcement.ExactSpacingCandidates = ReinforcementExactSpacing.Resolve(reinforcement, basis);
                    reinforcement.GroupPlacementCandidate = reinforcement.ExactSpacingCandidates.Count > 0
                        ? new ModelReinforcementGroupPlacement(reinforcement.ExactSpacingCandidates)
                        : ResolveUniformGroup(reinforcement, basis);
                    if (reinforcement.GroupPlacementCandidate is { } placement &&
                        reinforcement.ReferencePath.Count == 2 &&
                        reinforcement.Hooks is [var firstHook, var lastHook] && firstHook == default && lastHook == default)
                        reinforcement.StraightGroupCandidate = new ModelStraightReinforcementGroup(placement);
                }
                continue;
            }
            if (reinforcement.Subtype != 0 || !HasNeutralSingleBarPlacement(definition, attributeRow, settingRow, points))
                continue;

            ReadOnlySpan<byte> source = definition.Body.Span;
            bool hasPlainEnds = source[32..].IndexOfAnyExcept((byte)0) < 0 &&
                IsZeroReinforcementBlock(points, Bytes.I32(attributeRow.Body.Span, ReinforcementPathReader.HooksIdOffset), 6);
            reinforcement.IsStraightBar = hasPlainEnds && reinforcement.ReferencePath is [var start, var end] && start != end;
            reinforcement.HasPlainBendDefinition = hasPlainEnds && reinforcement.ReferencePath.Count is 3 or 4;
            // The round-ended U has its own definition tail. The nonzero fields have no established meaning.
            reinforcement.HasRoundEndedUDefinition = reinforcement.ReferencePath.Count == 4 &&
                Bytes.I32(source, 32) != 0 && Bytes.I32(source, 36) == 0 &&
                double.IsFinite(Bytes.F64(source, 40)) && Bytes.F64(source, 40) != 0 &&
                Bytes.I32(source, 48) == 0 && Bytes.I32(source, 52) != 0;
        }
    }

    private static bool HasTranslatedGroupDefinition(TableRow definition, TableRow attribute, TableRow settings,
        bool countInDefinition)
    {
        ReadOnlySpan<byte> source = definition.Body.Span;
        ReadOnlySpan<byte> flags = settings.Body.Span;
        const int countOffset = ReinforcementPathReader.DefinitionBarCountOffset;
        int tailOffset = countInDefinition ? countOffset + sizeof(int) : countOffset;
        return source[8..16].IndexOfAnyExcept((byte)0) < 0 && source[tailOffset..].IndexOfAnyExcept((byte)0) < 0 &&
            Bytes.I32(attribute.Body.Span, ReinforcementPathReader.AttributeTailOffset) == 0 &&
            Bytes.I32(flags, 4) == 0 && Bytes.I32(flags, 8) == 7 && Bytes.I32(flags, 16) == 0 &&
            Bytes.I32(flags, 28) == 1 && flags[32..44].IndexOfAnyExcept((byte)0) < 0 &&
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
        if (!IsTranslatedPointFinite(path[0], delta)) return null;
        for (int i = 1; i < path.Count; i++)
        {
            var a = path[i - 1];
            var b = path[i];
            var axis = new ModelVector3D(b.X - a.X, b.Y - a.Y, b.Z - a.Z);
            double length = double.Hypot(double.Hypot(axis.X, axis.Y), axis.Z);
            if (!(length > 1e-6 && double.IsFinite(length))) return null;
            double projection = (axis.X / length) * delta.X + (axis.Y / length) * delta.Y + (axis.Z / length) * delta.Z;
            if (!(Math.Abs(projection) <= 1e-6 * span) || !IsTranslatedPointFinite(b, delta))
                return null;
        }

        // The stored pair spans the two outermost bars. For the supported target-spacing
        // layout the first scalar is the target and the remaining gap slots are zero.
        if (requested is int count)
            return span / (count - 1) > 1e-6 ? new ModelReinforcementGroupPlacement(count, delta) : null;
        var values = distribution.SpacingValues;
        if (path.Count != 2 || distribution.SpacingModeCode != 3 || values.Count == 0 || values.Count == int.MaxValue)
            return null;
        double target = values[0];
        if (!(target > 0 && target * (values.Count - 1) < span - 1e-6 && span - 1e-6 <= target * values.Count))
            return null;
        for (int i = 1; i < values.Count; i++)
            if (values[i] != 0) return null;
        return new ModelReinforcementGroupPlacement(values.Count + 1, delta);

        static bool IsTranslatedPointFinite(ModelVector3D p, ModelVector3D v) =>
            double.IsFinite(p.X + v.X) && double.IsFinite(p.Y + v.Y) && double.IsFinite(p.Z + v.Z);
    }

    private static bool HasNeutralSingleBarPlacement(TableRow definition, TableRow attribute, TableRow setting,
        ILookup<int, TableRow> blocks)
    {
        ReadOnlySpan<byte> source = definition.Body.Span;
        ReadOnlySpan<byte> bar = attribute.Body.Span;
        ReadOnlySpan<byte> flags = setting.Body.Span;
        return source[8..16].IndexOfAnyExcept((byte)0) < 0 &&
            Bytes.I32(source, ReinforcementPathReader.SpacingValuesIdOffset) == 0 &&
            Bytes.I32(bar, ReinforcementPathReader.AttributeTailOffset) == 0 &&
            Bytes.I32(flags, 8) == 7 && flags[16..28].IndexOfAnyExcept((byte)0) < 0 &&
            Bytes.I32(flags, 28) == 1 && flags[32..44].IndexOfAnyExcept((byte)0) < 0 &&
            Bytes.I32(flags, 44) == 1 && flags[48..].IndexOfAnyExcept((byte)0) < 0 &&
            IsZeroReinforcementBlock(blocks, Bytes.I32(source, ReinforcementPathReader.PlacementPointsIdOffset), 12);
    }

    private static bool IsZeroReinforcementBlock(ILookup<int, TableRow> blocks, int id, int size) =>
        FindUniqueRow(blocks, id) is { } block &&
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
        var values = ReinforcementPathReader.ReadSpacingValues(Bytes.I32(body, spacingOffset), offset + spacingOffset, blocks);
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

        var origins = IndexActiveRows(sections, CoordsysRow.TableKey, CoordsysRow.ExpectedRowSize);
        var operations = new List<ModelPlaneOperation>();
        var byTarget = new Dictionary<ModelObject, List<ModelPlaneOperation>>();
        foreach (var row in rows)
        {
            RelationRow relation = row.AsRelation();
            if (findObject(relation.Id1) is not { } target || findObject(relation.Id2) is not { } operand ||
                operand.Type != relation.Type || FindUniqueRow(origins, operand.Id) is not { } origin)
                continue;

            CoordsysRow coordinates = origin.AsCoordsys();
            if (FindUniqueRow(directions, coordinates.AttrId) is not { } basis)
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
            var operation = new ModelPlaneOperation(relation, target, operand, coordinates, axes, normal);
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

    private static ModelPartFrame? ReadPartFrame(PartRow part, long offset, ILookup<int, TableRow> axes)
    {
        if (FindLinkedRow(axes, part.CoordsysAttrId, offset + 24, "coordinate system direction") is not { } row)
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
            ? ReadGeometryPointList(points[id], rootRow.Offset + 1 + 16)
            : null;
        return new ModelPartGeometry(root, list);
    }

    private static IReadOnlyList<GeometryListPoint>? ReadGeometryPointList(IEnumerable<TableRow> rows, long linkOffset)
    {
        TableRow[] blocks = rows.OrderBy(row => Bytes.I32(row.Body.Span, GeometryPointListRow.BlockIndexOffset)).ToArray();
        if (blocks.Length == 0) return null;

        var points = new List<GeometryListPoint>();
        for (int i = 0; i < blocks.Length; i++)
        {
            TableRow row = blocks[i];
            GeometryPointListRow block = row.AsGeometryPointList();
            if (block.BlockIndex != i)
                throw FormatError.At("geometry point list block indices must be consecutive", row.Offset + 1 + GeometryPointListRow.BlockIndexOffset);

            points.AddRange(block.Points);
            if (!block.HasEndMarker) continue;
            if (i != blocks.Length - 1)
                throw FormatError.At("geometry point list ends before its last block",
                    row.Offset + 1 + GeometryPointListRow.CodeOffset + block.Points.Count * sizeof(int));
            return points.AsReadOnly();
        }
        throw FormatError.At("geometry point list has no end marker", linkOffset);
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

    private static TableRow? FindUniqueRow(ILookup<int, TableRow> rows, int id)
    {
        if (id <= 0) return null;
        using var matches = rows[id].GetEnumerator();
        if (!matches.MoveNext()) return null;
        TableRow row = matches.Current;
        return matches.MoveNext() ? null : row;
    }

    private static ILookup<int, TableRow> IndexActiveRows(IReadOnlyList<TableSection> sections, int key,
        int rowSize, int idOffset = 0, int? alternateRowSize = null) =>
        sections.Where(section => section.Key == key && (section.RowSize == rowSize || section.RowSize == alternateRowSize))
            .SelectMany(section => section.Rows)
            .Where(row => row.IsActive)
            .ToLookup(row => Bytes.I32(row.Body.Span, idOffset));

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
