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

        var objRows = TableRowIndex.ReadFirstNonDeletedRows(sections, ObjectRow.TableKey, ObjectRow.ExpectedRowSize,
            r => r.AsObject());
        var assRows = TableRowIndex.ReadFirstNonDeletedRows(sections, AssemblyRow.TableKey, AssemblyRow.ExpectedRowSize,
            r => r.AsAssembly());
        var weldRows = TableRowIndex.ReadFirstNonDeletedRows(sections, WeldingRow.TableKey, WeldingRow.ExpectedRowSize,
            r => r.AsWelding());
        var ptRows = TableRowIndex.ReadFirstNonDeletedRows(sections, PointRow.TableKey, PointRow.ExpectedRowSize,
            r => (Row: r.AsPoint(), Offset: r.Offset + 1));
        var phaseRows = TableRowIndex.ReadFirstNonDeletedRows(sections, ObjectPhaseRow.TableKey, ObjectPhaseRow.ExpectedRowSize,
            r => r.AsObjectPhase());
        var assNumRows = TableRowIndex.ReadFirstNonDeletedRows(sections, AssemblyNumberingRow.TableKey, AssemblyNumberingRow.ExpectedRowSize,
            r => r.AsAssemblyNumbering());
        var objNumRows = TableRowIndex.ReadFirstNonDeletedRows(sections, ObjectNumberingRow.TableKey, ObjectNumberingRow.ExpectedRowSize,
            r => r.AsObjectNumbering());

        var objects = new Dictionary<int, ObjectRow>(objRows.Count);
        foreach (var o in objRows) objects[o.Id] = o;

        var stringPool = new StringPoolReader(sections).ReadTextValues();

        var points = new Dictionary<int, ModelPoint>(ptRows.Count);
        foreach (var (pt, offset) in ptRows) points[pt.Id] = new ModelPoint(pt.Id, pt.X, pt.Y, pt.Z) { Offset = offset };

        var partAxes = TableRowIndex.Create(sections, CoordsysAxesRow.TableKey, CoordsysAxesRow.ExpectedRowSize, CoordsysAxesRow.IdOffset);
        var geometryPoints = TableRowIndex.Create(sections, GeometryPointListRow.TableKey, GeometryPointListRow.ExpectedRowSize);
        var positioning = TableRowIndex.Create(sections, PositioningRow.TableKey, PositioningRow.ExpectedRowSize);

        var phases = new Dictionary<int, int>(phaseRows.Count);
        foreach (var ph in phaseRows) phases[ph.ObjectId] = ph.PhaseNumber;

        var assNumbering = new Dictionary<int, AssemblyNumberingRow>(assNumRows.Count);
        foreach (var an in assNumRows) assNumbering[an.Id] = an;

        var objNumberIds = new Dictionary<int, int>(objNumRows.Count);
        foreach (var on in objNumRows) objNumberIds[on.Id] = on.NumberingEntryId;

        var attributes = new ObjectAttributeReader(sections, stringPool);

        var assemblies = new List<ModelAssembly>(assRows.Count);
        var assembliesById = new Dictionary<int, ModelAssembly>(assRows.Count);
        foreach (var a in assRows)
        {
            var obj = objects.GetValueOrDefault(a.Id);
            int phase = phases.GetValueOrDefault(a.Id);
            int anId = objNumberIds.TryGetValue(a.Id, out int mappedAnId) ? mappedAnId : a.Id;
            assNumbering.TryGetValue(anId, out var an);
            var (strAttrs, numAttrs, numericOffsets) = attributes.ForObject(a.Id);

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
                NumericAttributeOffsets = numericOffsets,
                ParentAssemblyId = obj.AssemblyId > 0 && obj.AssemblyId != a.Id ? obj.AssemblyId : null,
            };

            assemblies.Add(assembly);
            assembliesById[a.Id] = assembly;
        }

        var (parts, partsById) = PartModelReader.Read(sections, objects, phases, points, stringPool, objNumberIds,
            attributes, partAxes, geometryPoints, positioning);
        GeometryOperationLinker.LinkSolids(sections, partsById);

        var (bolts, boltsById) = BoltModelReader.Read(sections, objects, phases, points, partsById, attributes,
            geometryPoints, positioning);

        // Build welds
        var welds = new List<ModelWeld>(weldRows.Count);
        var weldsById = new Dictionary<int, ModelWeld>(weldRows.Count);
        var weldSeamAttributes = TableRowIndex.Create(sections, WeldSeamAttrRow.TableKey, WeldSeamAttrRow.ExpectedRowSize);
        var weldCommonAttributes = TableRowIndex.Create(sections, WeldCommonAttrRow.TableKey, WeldCommonAttrRow.ExpectedRowSize);
        foreach (var w in weldRows)
        {
            var obj = objects.GetValueOrDefault(w.Id);
            int phase = phases.GetValueOrDefault(w.Id);
            var (strAttrs, numAttrs, numericOffsets) = attributes.ForObject(w.Id);

            WeldCommonAttrRow? common = TableRowIndex.FindUnique(weldCommonAttributes, w.CommonAttrId)?.AsWeldCommonAttr();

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
                NumericAttributeOffsets = numericOffsets,
                StoredWelding = w,
                StoredSeam1Attributes = TableRowIndex.FindUnique(weldSeamAttributes, w.Seam1Id)?.AsWeldSeamAttr(),
                StoredSeam2Attributes = TableRowIndex.FindUnique(weldSeamAttributes, w.Seam2Id)?.AsWeldSeamAttr(),
                StoredCommonAttributes = common,
                ReferenceText = common is { ReferenceTextId: > 0 } attr ? stringPool.GetValueOrDefault(attr.ReferenceTextId) : null,
            };

            welds.Add(weld);
            weldsById[w.Id] = weld;
        }

        AssemblyMembershipLinker.LinkHierarchy(assemblies, assembliesById);
        AssemblyMembershipLinker.LinkParts(assRows, assembliesById, parts, partsById);
        AssemblyMembershipLinker.LinkBolts(assemblies, assembliesById, parts, bolts);

        var reinforcementNumbering = new Dictionary<int, ReinforcementNumberingRow>();
        foreach (var row in TableRowIndex.ReadFirstNonDeletedRows(sections, ReinforcementNumberingRow.TableKey, ReinforcementNumberingRow.ExpectedRowSize,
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
                var (strAttrs, numAttrs, numericOffsets) = attributes.ForObject(o.Id);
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

        WeldConnectionReader.Link(sections, weldsById, partsById);
        WeldGeometryReader.Link(sections, welds, partAxes);
        AssemblyMembershipLinker.LinkWelds(assemblies, assembliesById, welds, FindObject);

        var reinforcements = remainingObjectsById.Values.OfType<ModelReinforcement>().ToList();
        LinkReinforcementHosts(sections, reinforcements, FindObject);
        var reinforcementSplices = remainingObjectsById.Values.OfType<ModelReinforcementSplice>().ToList();
        LinkReinforcementSplices(sections, reinforcementSplices, FindObject);
        var planeOperations = GeometryOperationLinker.LinkPlanes(sections, partAxes, FindObject);
        var reinforcementValues = TableRowIndex.Create(sections, ReinforcementPathReader.PointTableKey,
            ReinforcementPathReader.PointRowSize);
        ReinforcementGeometryReader.Link(sections, reinforcements, partAxes, stringPool, reinforcementValues);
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
            TableRowIndex.FindFirstSection(sections, RelationRow.TableKey, RelationRow.ExpectedRowSize) is not { } section)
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
}
