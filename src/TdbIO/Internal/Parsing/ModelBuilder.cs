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
        var ptRows = TableRowIndex.ReadFirstNonDeletedRows(sections, PointRow.TableKey, PointRow.ExpectedRowSize,
            r => (Row: r.AsPoint(), Offset: r.Offset + 1));
        var phaseRows = TableRowIndex.ReadFirstNonDeletedRows(sections, ObjectPhaseRow.TableKey, ObjectPhaseRow.ExpectedRowSize,
            r => r.AsObjectPhase());

        var objects = new Dictionary<int, ObjectRow>(objRows.Count);
        foreach (var o in objRows) objects[o.Id] = o;

        var stringPool = new StringPoolReader(sections).ReadTextValues();

        var points = new Dictionary<int, ModelPoint>(ptRows.Count);
        foreach (var (pt, offset) in ptRows) points[pt.Id] = new ModelPoint(pt.Id, pt.X, pt.Y, pt.Z) { Offset = offset };

        var coordinateRows = new ModelCoordinateRows(sections);
        var geometryPoints = TableRowIndex.Create(sections, GeometryPointListRow.TableKey, GeometryPointListRow.ExpectedRowSize);
        var positioning = TableRowIndex.Create(sections, PositioningRow.TableKey, PositioningRow.ExpectedRowSize);

        var phases = new Dictionary<int, int>(phaseRows.Count);
        foreach (var ph in phaseRows) phases[ph.ObjectId] = ph.PhaseNumber;

        var objNumberIds = Db1NumberingReferenceReader.ReadModelEntryIds(sections);
        var attributes = new ObjectAttributeReader(sections, stringPool);

        var (assemblies, assembliesById, assRows) = AssemblyModelReader.Read(sections, objects, phases,
            objNumberIds, attributes);

        var (parts, partsById) = PartModelReader.Read(sections, objects, phases, points, stringPool, objNumberIds,
            attributes, coordinateRows.Directions, geometryPoints, positioning, doc.RoundBarProfileAliases);
        GeometryOperationLinker.LinkSolids(sections, partsById);

        var (bolts, boltsById) = BoltModelReader.Read(sections, objects, phases, points, partsById, attributes,
            geometryPoints, positioning);

        var (welds, weldsById) = WeldModelReader.Read(sections, objects, phases, attributes, stringPool);

        AssemblyMembershipLinker.LinkHierarchy(assemblies, assembliesById);
        AssemblyMembershipLinker.LinkParts(assRows, assembliesById, parts, partsById);
        AssemblyMembershipLinker.LinkBolts(assemblies, assembliesById, parts, bolts);

        var (remainingObjectsById, reinforcementNumbering) = ModelObjectReader.ReadRemaining(sections, objRows,
            id => assembliesById.ContainsKey(id) || partsById.ContainsKey(id) ||
                boltsById.ContainsKey(id) || weldsById.ContainsKey(id), phases, objNumberIds, attributes, stringPool);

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
        WeldGeometryReader.Link(sections, welds, coordinateRows);
        AssemblyMembershipLinker.LinkWelds(assemblies, assembliesById, welds, FindObject);

        var connections = remainingObjectsById.Values.OfType<ModelConnection>().ToList();
        var macros = remainingObjectsById.Values.OfType<ModelMacroComponent>().ToList();
        ComponentModelReader.LinkInputs(sections, connections, macros, points, FindObject);
        ComponentModelReader.LinkCoordinateSystems(coordinateRows, connections, macros);

        var reinforcements = remainingObjectsById.Values.OfType<ModelReinforcement>().ToList();
        AssemblyMembershipLinker.LinkReinforcement(assembliesById, reinforcements);
        ReinforcementRelationshipReader.LinkHosts(sections, reinforcements, FindObject);
        var reinforcementSplices = remainingObjectsById.Values.OfType<ModelReinforcementSplice>().ToList();
        ReinforcementRelationshipReader.LinkSplices(sections, reinforcementSplices, FindObject);
        var planeOperations = GeometryOperationLinker.LinkPlanes(sections, coordinateRows, FindObject);
        var reinforcementValues = TableRowIndex.Create(sections, ReinforcementPathReader.PointTableKey,
            ReinforcementPathReader.PointRowSize);
        ReinforcementGeometryReader.Link(sections, reinforcements, coordinateRows, stringPool, reinforcementValues);
        ReinforcementSubtype9Reader.Link(sections, reinforcements, stringPool, geometryPoints, coordinateRows,
            reinforcementValues, FindObject);
        var rebarLegSurfaces = remainingObjectsById.Values.OfType<ModelRebarLegSurface>().ToList();
        ReinforcementLegSurfaceReader.Link(sections, reinforcements, rebarLegSurfaces, FindObject);
        var rebarModifiers = remainingObjectsById.Values.OfType<ModelRebarModifier>().ToList();
        ReinforcementModifierReader.Link(sections, rebarModifiers, geometryPoints, coordinateRows, reinforcementValues);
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
            Connections = connections.AsReadOnly(),
            MacroComponents = macros.AsReadOnly(),
            Reinforcements = reinforcements.AsReadOnly(),
            ReinforcementSplices = reinforcementSplices.AsReadOnly(),
            GeneratedReinforcementGroups = generatedGroups.AsReadOnly(),
            RebarLegSurfaces = rebarLegSurfaces.AsReadOnly(),
            RebarModifiers = rebarModifiers.AsReadOnly(),
            PourObjects = pours.AsReadOnly(),
            PourUnits = pourUnits.AsReadOnly(),
        };
    }
}
