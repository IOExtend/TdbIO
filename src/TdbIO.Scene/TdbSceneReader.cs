using System.Globalization;
using System.Reflection;
using IOScene;
using TdbIO;
using TdbIO.Internal.Export;
using Vector3d = IOScene.Vector3d;
using RgbaColor = IOScene.RgbaColor;

namespace TdbIO.Scene;

/// <summary>
/// Converts Tekla Structures models (<see cref="TeklaModel"/>) or model files into an <see cref="SceneDocument"/>.
/// The scene reconstructs supported part geometry and uses rectangular proxies when only part axes are usable.
/// Confirmed bolt passages also have line geometry.
/// <see cref="TdbSceneResult.GeometryDiagnostics"/> reports default proxy dimensions
/// and parts without a mesh.
/// </summary>
public static partial class TdbSceneReader
{
    private const int ModelId = 1;

    internal static readonly string Producer = "TdbIO.Scene "
        + (typeof(TdbSceneReader).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "unknown");

    /// <summary>Reads a Tekla model database file (.db1) and converts it into a scene.</summary>
    /// <param name="path">Path to the model database file (.db1).</param>
    /// <param name="options">Conversion options, or <c>null</c> for defaults.</param>
    /// <returns>The scene and conversion report.</returns>
    public static TdbSceneResult Read(string path, TdbSceneOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        string key = options?.ModelKey ?? Path.GetFileName(path);
        if (key.Length == 0)
        {
            throw new ArgumentException("TdbSceneOptions.ModelKey must not be empty; leave it null to use the file name.", nameof(options));
        }

        var doc = TdbFile.Open(path);
        if (doc is not Db1Document db1)
        {
            throw new NotSupportedException($"TdbIO.Scene requires a Tekla model database (.db1), but found '{doc.Kind}'.");
        }

        var model = db1.ReadModel();
        return Convert(model, key, path, options);
    }

    /// <summary>Converts an in-memory <see cref="TeklaModel"/> into a scene.</summary>
    /// <param name="model">The decoded Tekla model.</param>
    /// <param name="options">Conversion options.</param>
    /// <returns>The scene and conversion report.</returns>
    public static TdbSceneResult Read(TeklaModel model, TdbSceneOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (options?.ModelKey != null && options.ModelKey.Length == 0)
        {
            throw new ArgumentException("TdbSceneOptions.ModelKey must not be empty.", nameof(options));
        }

        string key = options?.ModelKey
            ?? (model.ModelGuid != Guid.Empty ? $"model_{model.ModelGuid:N}.db1" : "model.db1");

        return Convert(model, key, null, options);
    }

    private static TdbSceneResult Convert(TeklaModel model, string key, string? path, TdbSceneOptions? options)
    {
        model.ValidateFiniteNumbers();
        options ??= new TdbSceneOptions();
        string? referenceDirectory = options.ReferenceModelDirectory;
        if (options.IncludeReferenceModels)
        {
            referenceDirectory ??= path is not null ? Path.GetDirectoryName(Path.GetFullPath(path))
                : throw new ArgumentException("A reference model directory is required when reading an in-memory model.", nameof(options));
            referenceDirectory = Path.GetFullPath(referenceDirectory!);
        }
        var scene = new SceneDocument { Title = key };
        var diagnostics = new List<SceneDiagnostic>();
        var objectAppearance = ModelObjectAppearance.Read(options, diagnostics);
        RgbaColor? ResolveColor(ModelObject item, RgbaColor? fallback) =>
            objectAppearance?.Evaluate(item)?.Apply(fallback) ?? fallback;

        scene.Models.Add(new SceneModel
        {
            Id = ModelId,
            Key = key,
            Name = key,
            Path = path,
            SourceFormat = "db1",
            Producer = Producer,
            SourceLengthUnit = "mm",
            Application = "Tekla Structures",
        });

        // Root element of the model
        const long rootElemId = 1L;
        scene.Elements.Add(new SceneElement
        {
            Id = rootElemId,
            ModelId = ModelId,
            Kind = SceneNodeKind.Model,
            Name = key,
        });

        long nextElemId = 2L;
        int nextPsetId = 1;
        int nextGeomId = 1;
        int nextMatId = 1;

        var materialCache = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var componentPropertySets = new Dictionary<int, int>();
        IReadOnlyList<Db1TaskHierarchy> taskHierarchies = options.IncludeTaskSchedule || options.TaskScenarioId.HasValue
            ? model.ResolveTaskHierarchies(options.TaskScenarioId) : [];
        var sceneObjects = options.ModelViews is { Count: > 0 } || taskHierarchies.Count > 0
            ? new Dictionary<long, ModelObject>()
            : null;
        var asmElementMap = new Dictionary<int, long>(model.Assemblies.Count);
        ReinforcementCatalog? reinforcementCatalog = options.GenerateGeometry ? options.ReinforcementCatalog : null;
        var partElementMap = reinforcementCatalog is null ? null : new Dictionary<int, long>(model.Parts.Count);

        int convertedElements = 0;
        int elementsWithGeometry = 0;
        int centeredPlateCount = 0;
        int catalogISectionCount = 0;
        int roundSectionCount = 0;
        int rectangularHollowSectionCount = 0;
        int catalogAngleSectionCount = 0;
        int parametricAngleSectionCount = 0;
        int rectangularSectionCount = 0;
        int catalogChannelSectionCount = 0;
        int taperedISectionCount = 0;
        int catalogShapeCount = 0;
        int catalogOutlineCount = 0;
        int parametricProfileCount = 0;
        int straightReinforcementCount = 0;
        int bentReinforcementCount = 0;
        int straightReinforcementGroupCount = 0;
        int bentReinforcementGroupCount = 0;
        int boltPassageGroupCount = 0;
        var boltElements = new List<(long ElementId, ModelBolt Bolt)>();
        // Keep native rows intact, but resolve each bolt once for geometry, cuts and scene identity.
        var bolts = model.Bolts.Where(bolt => ReferenceEquals(model.FindBolt(bolt.Id), bolt))
            .DistinctBy(bolt => bolt.Id).ToArray();
        var boltGeometries = options.GenerateGeometry
            ? bolts.ToDictionary(bolt => bolt.Id, bolt => bolt.ResolveHoleGeometry(options.ProfileCatalog))
            : null;
        var boltRimsByPart = boltGeometries?.SelectMany(group =>
                BoltHoleOutline.ReadPairedRims(group.Value).Select(rim => (BoltId: group.Key, Rim: rim)))
            .ToLookup(entry => entry.Rim.Passage.Part.Id);
        var boltSlotsByPart = boltGeometries?.Values.SelectMany(BoltHoleOutline.ReadPairedSlots)
            .ToLookup(rim => rim.Passage.Part.Id);
        var weldElements = new List<(long ElementId, ModelWeld Weld)>();
        var coordinateWeldElements = new List<(long ElementId, ModelWeld Weld, ModelWeldSegment Segment)>();
        var catalogMeshes = new Dictionary<ShapeGeometryDocument, CatalogShapeMesh?>();
        var roundExtensions = options.GenerateGeometry ? model.ResolveRoundExtensions() : null;
        var polybeamExtensions = options.GenerateGeometry ? model.ResolveRoundPolybeamExtensions() : null;
        var joinedOperands = roundExtensions?.Values.Select(extension => extension.OperandId).ToHashSet();
        if (polybeamExtensions is not null)
            joinedOperands?.UnionWith(polybeamExtensions.Values.Select(extension => extension.OperandId));
        int partCount = 0;
        int proxyBoxCount = 0;
        var geometryDiagnostics = new List<TdbGeometryDiagnostic>();

        // The native model retains duplicate stored rows. Use the same occurrences as its ID lookups
        // (and IFC export), assigning scene IDs only to the resolved assemblies in file order.
        var assemblies = model.Assemblies.Where(asm => ReferenceEquals(model.FindAssembly(asm.Id), asm))
            .DistinctBy(asm => asm.Id).ToArray();
        foreach (var assembly in assemblies)
            asmElementMap.Add(assembly.Id, nextElemId++);

        // 1. Assemblies
        foreach (var asm in assemblies)
        {
            long asmId = asmElementMap[asm.Id];
            var parent = asm.ParentAssembly;
            long parentId = parent is not null && asmElementMap.TryGetValue(parent.Id, out var parentIdValue)
                ? parentIdValue
                : rootElemId;
            convertedElements++;

            var asmElement = new SceneElement
            {
                Id = asmId,
                ModelId = ModelId,
                Kind = SceneNodeKind.Group,
                ParentId = parentId,
                Name = AssemblyDisplayName(asm),
                Category = "Assembly",
                TypeName = string.IsNullOrEmpty(asm.Prefix) ? "Assembly" : asm.Prefix,
                SourceId = asm.Guid != Guid.Empty ? asm.Guid.ToString("D") : $"asm:{asm.Id}",
                IfcGuid = asm.IfcGuid,
            };

            // Assembly PropertySet
            var asmProps = new List<SceneProperty>();
            void AddProp(string name, string? keyNamespace, SceneValue val) =>
                asmProps.Add(new SceneProperty { Name = name, Key = keyNamespace, Value = val });

            AddProp("Assembly Mark", "tekla:assembly:mark", SceneValue.FromText($"{asm.Prefix}{asm.PositionNumber}"));
            AddProp("Prefix", "tekla:assembly:prefix", SceneValue.FromText(asm.Prefix));
            AddProp("Start Number", "tekla:assembly:start_number", SceneValue.FromInteger(asm.StartNumber, asm.StartNumber.ToString(CultureInfo.InvariantCulture)));
            AddProp("Position Number", "tekla:assembly:position_number", SceneValue.FromInteger(asm.PositionNumber, asm.PositionNumber.ToString(CultureInfo.InvariantCulture)));
            AddProp("Class", "tekla:assembly:class", SceneValue.FromInteger(asm.Class, asm.Class.ToString(CultureInfo.InvariantCulture)));
            AddProp("Phase", "tekla:assembly:phase", SceneValue.FromInteger(asm.Phase, asm.Phase.ToString(CultureInfo.InvariantCulture)));
            AddProp("Assembly Type", "tekla:assembly:type", SceneValue.FromInteger(asm.AssemblyType, asm.AssemblyType.ToString(CultureInfo.InvariantCulture)));
            if (asm.ParentAssemblyId is int savedParentId)
                AddProp("Parent Assembly Id", "tekla:assembly:parent_id",
                    SceneValue.FromInteger(savedParentId, savedParentId.ToString(CultureInfo.InvariantCulture)));
            if (parent is not null)
                AddProp("Parent Assembly", "tekla:assembly:parent_name", SceneValue.FromText(AssemblyDisplayName(parent)));
            int subassemblyCount = asm.Subassemblies.Count(child =>
                ReferenceEquals(model.FindAssembly(child.Id), child) && ReferenceEquals(child.ParentAssembly, asm));
            if (subassemblyCount > 0)
                AddProp("Subassembly Count", "tekla:assembly:subassembly_count",
                    SceneValue.FromInteger(subassemblyCount, subassemblyCount.ToString(CultureInfo.InvariantCulture)));

            foreach (var (k, v) in asm.StringAttributes)
            {
                AddProp(k, $"tekla:attr:{k}", SceneValue.FromText(v));
            }
            foreach (var (k, v) in asm.NumericAttributes)
            {
                AddProp(k, $"tekla:attr:{k}", SceneValue.FromNumber(v, null, v.ToString("G", CultureInfo.InvariantCulture)));
            }

            var asmPset = new ScenePropertySet
            {
                Id = nextPsetId++,
                Name = "Assembly",
                Key = "tekla:assembly",
                Properties = asmProps,
            };
            scene.PropertySets.Add(asmPset);
            asmElement.PropertySetIds.Add(asmPset.Id);

            scene.Elements.Add(asmElement);
        }

        // 2. Parts
        foreach (var part in model.Parts)
        {
            if (!ReferenceEquals(model.FindPart(part.Id), part) || part.IsCuttingOperand || joinedOperands?.Contains(part.Id) == true)
                continue;

            partCount++;
            long partId = nextElemId++;
            if (partElementMap != null) partElementMap[part.Id] = partId;
            convertedElements++;

            long parentId = (part.Assembly != null && asmElementMap.TryGetValue(part.Assembly.Id, out var asmElemId))
                ? asmElemId
                : rootElemId;

            string partName = string.IsNullOrEmpty(part.Name) ? "Part" : part.Name;
            string partMark = part.Mark;
            if (!string.IsNullOrWhiteSpace(partMark))
            {
                partName = $"{partMark.Trim()} {partName}";
            }

            var partElement = new SceneElement
            {
                Id = partId,
                ModelId = ModelId,
                Kind = SceneNodeKind.Element,
                ParentId = parentId,
                Name = partName,
                Category = "Part",
                TypeName = string.IsNullOrEmpty(part.Profile) ? "Part" : part.Profile,
                SourceId = part.Guid != Guid.Empty ? part.Guid.ToString("D") : $"part:{part.Id}",
                IfcGuid = part.IfcGuid,
            };

            // Part PropertySet
            var partProps = new List<SceneProperty>();
            void AddPartProp(string name, string? keyNamespace, SceneValue val) =>
                partProps.Add(new SceneProperty { Name = name, Key = keyNamespace, Value = val });

            AddPartProp("Part Mark", "tekla:part:mark", SceneValue.FromText(partMark));
            AddPartProp("Profile", "tekla:part:profile", SceneValue.FromText(part.Profile));
            AddPartProp("Material", "tekla:part:material", SceneValue.FromText(part.Material));
            AddPartProp("Class", "tekla:part:class", SceneValue.FromInteger(part.Class, part.Class.ToString(CultureInfo.InvariantCulture)));
            AddPartProp("Phase", "tekla:part:phase", SceneValue.FromInteger(part.Phase, part.Phase.ToString(CultureInfo.InvariantCulture)));
            if (!string.IsNullOrEmpty(part.Finish))
            {
                AddPartProp("Finish", "tekla:part:finish", SceneValue.FromText(part.Finish));
            }
            if (part.Length > 0)
            {
                AddPartProp("Length", "tekla:part:length", SceneValue.FromNumber(part.Length * 0.001, "m",
                    FormattableString.Invariant($"{part.Length:F1} mm")));
            }

            foreach (var (k, v) in part.StringAttributes)
            {
                AddPartProp(k, $"tekla:attr:{k}", SceneValue.FromText(v));
            }
            foreach (var (k, v) in part.NumericAttributes)
            {
                AddPartProp(k, $"tekla:attr:{k}", SceneValue.FromNumber(v, null, v.ToString("G", CultureInfo.InvariantCulture)));
            }

            var partPset = new ScenePropertySet
            {
                Id = nextPsetId++,
                Name = "Part",
                Key = "tekla:part",
                Properties = partProps,
            };
            scene.PropertySets.Add(partPset);
            partElement.PropertySetIds.Add(partPset.Id);
            AddComponentProperties(partElement, part);

            scene.Elements.Add(partElement);
            sceneObjects?.Add(partId, part);

            // Material
            string matKey = $"{part.Class}_{part.Material}";
            var classColor = ColorForClass(part.Class);
            var color = ResolveColor(part, classColor) ?? classColor;
            if (color.A == 0) continue;
            if (color != classColor)
                matKey = string.Create(CultureInfo.InvariantCulture,
                    $"\0{color.R:X2}{color.G:X2}{color.B:X2}{color.A:X2}{matKey}");
            if (options.TransparentParts) color = color with { A = 128 };
            if (!materialCache.TryGetValue(matKey, out int matId))
            {
                matId = nextMatId++;
                scene.Materials.Add(new SceneMaterial
                {
                    Id = matId,
                    Name = string.IsNullOrEmpty(part.Material) ? $"Class {part.Class}" : part.Material,
                    Color = color,
                    Roughness = 0.4,
                    Metalness = 0.6,
                });
                materialCache[matKey] = matId;
            }

            if (!options.GenerateGeometry) continue;
            if (part.HasOverlappingBentPlateFold)
            {
                geometryDiagnostics.Add(new(TdbGeometryDiagnosticKind.NoGeometry, partId, partElement.SourceId, part.Profile,
                    $"Part {partElement.SourceId}: the inner miter extends beyond the outgoing leg; no mesh was emitted."));
                continue;
            }

            if (roundExtensions is not null && roundExtensions.TryGetValue(part.Id, out var roundExtension))
            {
                AddGeometry(RoundSectionMesh.CreateExtension(nextGeomId, roundExtension));
                roundSectionCount++;
                continue;
            }
            if (options.ShapeCatalog is { } shapeCatalog &&
                shapeCatalog.TryGetPlacedGeometry(part, out var shape, out var shapePlacement))
            {
                if (!catalogMeshes.TryGetValue(shape, out var catalogMesh))
                    catalogMeshes.Add(shape, catalogMesh = CatalogShapeMesh.Create(shape));
                if (catalogMesh is not null)
                {
                    var itemMesh = catalogMesh.Place(nextGeomId, shapePlacement);
                    if (catalogMesh.IsClosed)
                    {
                        if (AddSolidGeometry(itemMesh)) catalogShapeCount++;
                    }
                    else
                    {
                        AddGeometry(itemMesh);
                        catalogShapeCount++;
                    }
                    continue;
                }
            }
            bool hasSlots = boltSlotsByPart?.Contains(part.Id) == true;
            if (part.GetCenteredPlateGeometry(options.ProfileCatalog) is { } plate &&
                (plate.ChamferCrossing is null || !bolts.Any(bolt =>
                    bolt.Penetrations.Any(hole => hole.First.PartId == part.Id || hole.Second.PartId == part.Id))) &&
                CenteredPlateMesh.TryCreate(nextGeomId, plate, part.GeometryOperations, part.PlaneOperations,
                    options.ProfileCatalog, hasSlots ? [] : boltRimsByPart?[part.Id].Select(entry => entry.Rim) ?? [],
                    out var plateMesh))
            {
                if (plateMesh is not null && AddSolidGeometry(plateMesh, applyBoltHoles: hasSlots))
                    centeredPlateCount++;
                continue;
            }

            if (part.BentPlateGeometry is { } bentPlate &&
                ExtrusionMesh.Create(nextGeomId, bentPlate.PositiveSide.Select(ToMetres).ToArray(),
                    bentPlate.NegativeSide.Select(ToMetres).ToArray(),
                    new(bentPlate.WidthAxis.X, bentPlate.WidthAxis.Y, bentPlate.WidthAxis.Z)) is { } bentPlateMesh)
            {
                AddSolidGeometry(bentPlateMesh, applyContourCuts: true, applyBoltHoles: true);
                continue;
            }

            if (part.StartPoint is not { } start || part.EndPoint is not { } end)
            {
                geometryDiagnostics.Add(new(TdbGeometryDiagnosticKind.NoGeometry, partId, partElement.SourceId, part.Profile,
                    string.Create(CultureInfo.InvariantCulture, $"Part {partElement.SourceId}: no start or end point; no mesh was emitted.")));
                continue;
            }

            if (part.FlaredFootingGeometry is { } footing &&
                ExtrusionMesh.Create(nextGeomId, footing.EndContour.Select(ToMetres).ToArray(),
                    footing.StartContour.Select(ToMetres).ToArray(), new(footing.Axis.X, footing.Axis.Y, footing.Axis.Z))
                    is { } footingMesh)
            {
                AddSectionGeometry(footingMesh);
                continue;
            }

            if (TaperedISectionMesh.Create(nextGeomId, part) is { } taperedI)
            {
                if (AddSolidGeometry(taperedI)) taperedISectionCount++;
                continue;
            }

            if (part.ResolveCatalogOutlineMemberGeometry(options.ProfileCatalog) is { } outline &&
                CatalogOutlineMesh.Create(nextGeomId, outline) is { } outlineMesh)
            {
                if (AddSectionGeometry(outlineMesh)) catalogOutlineCount++;
                continue;
            }

            if (part.ResolveParametricProfileMemberGeometry() is { } parametricProfile &&
                CatalogOutlineMesh.Create(nextGeomId, parametricProfile) is { } parametricMesh)
            {
                if (AddSectionGeometry(parametricMesh)) parametricProfileCount++;
                continue;
            }

            if (part.ResolveISectionMemberGeometry(options.ProfileCatalog) is { } iSection &&
                CatalogISectionMesh.Create(nextGeomId, iSection) is { } sectionMesh)
            {
                if (AddSectionGeometry(sectionMesh, iSection)) catalogISectionCount++;
                continue;
            }

            if (part.ResolveRoundPolybeamGeometry() is { } polybeam)
            {
                ModelRoundPolybeamExtension? extension = polybeamExtensions is not null &&
                    polybeamExtensions.TryGetValue(part.Id, out var added) ? added : null;
                var sweep = polybeam.Section.InnerDiameter == 0
                    ? RoundBarPolybeamMesh.Create(nextGeomId, polybeam, extension)
                    : RoundPolybeamMesh.Create(nextGeomId, polybeam);
                if (AddSolidGeometry(sweep)) roundSectionCount++;
                continue;
            }

            var fittedRound = part.ResolveFittedRoundMemberGeometry(options.ProfileCatalog);
            if ((fittedRound?.Stock ?? part.ResolveRoundMemberGeometry(options.ProfileCatalog)) is { } roundMember &&
                RoundSectionMesh.Create(nextGeomId, roundMember, fittedRound) is { } roundMesh)
            {
                if (AddSolidGeometry(roundMesh)) roundSectionCount++;
                continue;
            }

            if (part.ResolveRectangularHollowMemberGeometry(options.ProfileCatalog) is { } rectangular)
            {
                if (AddSectionGeometry(CatalogRectangularHollowSectionMesh.Create(nextGeomId, rectangular)))
                    rectangularHollowSectionCount++;
                continue;
            }

            if (part.ResolveAngleProfileGeometry(options.ProfileCatalog) is { } angle)
            {
                var angleMesh = AngleSectionMesh.Create(nextGeomId, angle);
                if (angleMesh is null && angle.UsesCatalog && part.ResolveAngleProfileGeometry() is { } parametric)
                {
                    angle = parametric;
                    angleMesh = AngleSectionMesh.Create(nextGeomId, angle);
                }
                if (angleMesh is not null)
                {
                    if (AddSectionGeometry(angleMesh))
                    {
                        if (angle.UsesCatalog) catalogAngleSectionCount++;
                        else parametricAngleSectionCount++;
                    }
                    continue;
                }
            }

            if (part.ResolveChannelMemberGeometry(options.ProfileCatalog) is { } channel &&
                CatalogChannelSectionMesh.Create(nextGeomId, channel) is { } channelMesh)
            {
                if (AddSectionGeometry(channelMesh)) catalogChannelSectionCount++;
                continue;
            }

            if (RectangularPolybeamMesh.Create(nextGeomId, part) is { } curvedRectangle)
            {
                if (AddRectangularGeometry(curvedRectangle)) rectangularSectionCount++;
                continue;
            }

            if (RectangularSectionMesh.Create(nextGeomId, part) is { } rectangleMesh)
            {
                if (AddRectangularGeometry(rectangleMesh)) rectangularSectionCount++;
                continue;
            }

            var (geomVertices, geomNormals, geomIndices, degenerateAxis, hasDimensions) =
                BuildBoxMesh(start, end, part.Profile, 0.001, options.ProfileCatalog);
            if (degenerateAxis)
            {
                geometryDiagnostics.Add(new(TdbGeometryDiagnosticKind.NoGeometry, partId, partElement.SourceId, part.Profile,
                    string.Create(CultureInfo.InvariantCulture, $"Part {partElement.SourceId}: the start and end points coincide, the axis is degenerate; no mesh was emitted.")));
                continue;
            }
            if (geomVertices.Count == 0) continue;

            AddGeometry(new SceneGeometry
            {
                Id = nextGeomId,
                Topology = SceneTopology.Triangles,
                Vertices = geomVertices,
                Normals = geomNormals,
                Indices = geomIndices,
            });

            proxyBoxCount++;
            if (!hasDimensions)
            {
                geometryDiagnostics.Add(new(TdbGeometryDiagnosticKind.FallbackDimensions, partId, partElement.SourceId, part.Profile,
                    string.Create(CultureInfo.InvariantCulture, $"Part {partElement.SourceId}: no dimensions were read from the profile name; the proxy box uses the default dimensions 150x150 mm.")));
            }

            bool AddSectionGeometry(SceneGeometry geometry, ModelISectionMemberGeometry? iSection = null)
            {
                SectionEndFittings.Apply(geometry, part);
                return AddSolidGeometry(geometry, applyContourCuts: true, applyBoltHoles: true, boltSection: iSection);
            }

            bool AddRectangularGeometry(SceneGeometry geometry)
            {
                var stock = geometry;
                if (ParallelPrismCuts.TryApply(geometry, part.GeometryOperations, options.ProfileCatalog, out var cut))
                {
                    if (cut is null) return false;
                    geometry = cut;
                }
                if (part.Subtype == 0)
                {
                    var trimmed = ConvexPrismCuts.ApplyThroughContours(geometry, part.GeometryOperations, options.ProfileCatalog);
                    if (trimmed is null) return false;
                    // Layering can leave edges that the side cut cannot reassemble. Retry both cuts on the stock.
                    if (ReferenceEquals(trimmed, geometry) && !ReferenceEquals(geometry, stock) &&
                        ConvexPrismCuts.TryApplyMixedContours(stock, part.GeometryOperations, options.ProfileCatalog, out var mixed))
                    {
                        if (mixed is null) return false;
                        trimmed = mixed;
                    }
                    geometry = trimmed;
                }
                return AddSolidGeometry(geometry, applyTaperedCuts: part.Subtype == 0, applyBoltHoles: true);
            }

            bool AddSolidGeometry(SceneGeometry geometry, bool applyTaperedCuts = false, bool applyContourCuts = false,
                bool applyBoltHoles = false, ModelISectionMemberGeometry? boltSection = null)
            {
                if (PlaneCutMesh.Apply(geometry, part.PlaneOperations) is not { } cut)
                    return false;
                if (ConvexPrismCuts.ApplyFiniteTools(cut, part.GeometryOperations, options.ProfileCatalog, applyContourCuts)
                    is not { } clipped)
                    return false;
                if (ConvexPrismCuts.ApplyISectionTools(clipped, part.GeometryOperations, options.ProfileCatalog) is not { } profileCut)
                    return false;
                cut = profileCut;
                if (applyTaperedCuts)
                    cut = TaperedRectangularCuts.Apply(cut, part.GeometryOperations);
                cut = ConvexPrismCuts.ApplyRoundPolybeamCuts(cut, part.GeometryOperations);
                if (applyBoltHoles && boltRimsByPart?[part.Id] is { } rims)
                    cut = ConvexPrismCuts.ApplyBoltHoles(cut, rims, boltSection, boltSlotsByPart?[part.Id],
                        part.BentPlateGeometry);
                AddGeometry(cut);
                return true;
            }

            void AddGeometry(SceneGeometry geometry)
            {
                scene.Geometries.Add(geometry);
                scene.Instances.Add(new SceneInstance
                {
                    ElementId = partId,
                    GeometryId = geometry.Id,
                    MaterialId = matId,
                    Color = color,
                });
                nextGeomId++;
                elementsWithGeometry++;
            }
        }

        // 3. Bolts
        if (options.IncludeBolts)
        {
            foreach (var bolt in bolts)
            {
                long boltId = nextElemId++;
                convertedElements++;

                long parentId = (bolt.Assembly != null && asmElementMap.TryGetValue(bolt.Assembly.Id, out var asmElemId))
                    ? asmElemId
                    : rootElemId;

                var boltElement = new SceneElement
                {
                    Id = boltId,
                    ModelId = ModelId,
                    Kind = SceneNodeKind.Element,
                    ParentId = parentId,
                    Name = $"Bolt Group ({bolt.Holes.Count} holes)",
                    Category = "Bolt",
                    TypeName = "Bolt Group",
                    SourceId = bolt.Guid != Guid.Empty ? bolt.Guid.ToString("D") : $"bolt:{bolt.Id}",
                    IfcGuid = bolt.IfcGuid,
                };

                var boltProps = new List<SceneProperty>
                {
                    new() { Name = "Hole Count", Key = "tekla:bolt:hole_count", Value = SceneValue.FromInteger(bolt.Holes.Count, bolt.Holes.Count.ToString(CultureInfo.InvariantCulture)) },
                    new() { Name = "Position Count", Key = "tekla:bolt:position_count", Value = SceneValue.FromInteger(bolt.Positions.Count, bolt.Positions.Count.ToString(CultureInfo.InvariantCulture)) },
                    new() { Name = "Phase", Key = "tekla:bolt:phase", Value = SceneValue.FromInteger(bolt.Phase, bolt.Phase.ToString(CultureInfo.InvariantCulture)) }
                };

                if (bolt.StoredAttributes is { } saved)
                {
                    if (!string.IsNullOrWhiteSpace(saved.Standard))
                        boltProps.Add(new SceneProperty { Name = "Bolt Standard", Key = "tekla:bolt:standard", Value = SceneValue.FromText(saved.Standard) });
                    if (saved.PointCount >= 0)
                        boltProps.Add(new SceneProperty { Name = "Stored Point Count", Key = "tekla:bolt:stored_point_count",
                            Value = SceneValue.FromInteger(saved.PointCount, saved.PointCount.ToString(CultureInfo.InvariantCulture)) });
                    if (float.IsFinite(saved.Diameter) && saved.Diameter > 0)
                        AddBoltDimension("Nominal Bolt Diameter", "nominal_diameter", saved.Diameter);
                    if (float.IsFinite(saved.HoleTolerance))
                        AddBoltDimension("Hole Tolerance", "hole_tolerance", saved.HoleTolerance);
                    // This is the configured round size, not a measurement of every actual opening.
                    if (saved.RoundHoleDiameter is double roundDiameter)
                        AddBoltDimension("Configured Round Hole Diameter", "configured_round_hole_diameter", roundDiameter, calculated: true);
                }

                void AddBoltDimension(string name, string key, double millimetres, bool calculated = false)
                    => boltProps.Add(new SceneProperty { Name = name, Key = $"tekla:bolt:{key}",
                        Value = SceneValue.FromNumber(millimetres * SectionExtrusionFrame.MetresPerMillimetre, SceneUnits.Metre,
                            calculated
                                ? FormattableString.Invariant($"{millimetres:G7} mm")
                                : FormattableString.Invariant($"{(float)millimetres:R} mm")) });

                AddConnectionAttributes(bolt, boltProps);

                var boltPset = new ScenePropertySet
                {
                    Id = nextPsetId++,
                    Name = "Bolt Group",
                    Key = "tekla:bolt",
                    Properties = boltProps,
                };
                scene.PropertySets.Add(boltPset);
                boltElement.PropertySetIds.Add(boltPset.Id);
                AddComponentProperties(boltElement, bolt);

                scene.Elements.Add(boltElement);
                sceneObjects?.Add(boltId, bolt);
                if (options.GenerateGeometry)
                    boltElements.Add((boltId, bolt));
            }
        }

        // 4. Welds
        if (options.IncludeWelds)
        {
            foreach (var weld in model.Welds.Where(weld => ReferenceEquals(model.FindWeld(weld.Id), weld)).DistinctBy(weld => weld.Id))
            {
                long weldId = nextElemId++;
                convertedElements++;

                long parentId = (weld.Assembly != null && asmElementMap.TryGetValue(weld.Assembly.Id, out var asmElemId))
                    ? asmElemId
                    : rootElemId;

                var weldElement = new SceneElement
                {
                    Id = weldId,
                    ModelId = ModelId,
                    Kind = SceneNodeKind.Element,
                    ParentId = parentId,
                    Name = "Weld",
                    Category = "Weld",
                    TypeName = "Weld",
                    SourceId = weld.Guid != Guid.Empty ? weld.Guid.ToString("D") : $"weld:{weld.Id}",
                    IfcGuid = weld.IfcGuid,
                };

                var weldProps = new List<SceneProperty>
                {
                    new() { Name = "Common Attr Id", Key = "tekla:weld:common_attr_id", Value = SceneValue.FromInteger(weld.CommonAttrId, weld.CommonAttrId.ToString(CultureInfo.InvariantCulture)) },
                    new() { Name = "Phase", Key = "tekla:weld:phase", Value = SceneValue.FromInteger(weld.Phase, weld.Phase.ToString(CultureInfo.InvariantCulture)) }
                };

                AddSeamProperties(weld.StoredSeam1Attributes, 1);
                AddSeamProperties(weld.StoredSeam2Attributes, 2);
                if (!string.IsNullOrEmpty(weld.ReferenceText))
                    weldProps.Add(new SceneProperty
                    {
                        Name = "Reference Text", Key = "tekla:weld:reference_text", Value = SceneValue.FromText(weld.ReferenceText),
                    });

                AddConnectionAttributes(weld, weldProps);

                var weldPset = new ScenePropertySet
                {
                    Id = nextPsetId++,
                    Name = "Weld",
                    Key = "tekla:weld",
                    Properties = weldProps,
                };
                scene.PropertySets.Add(weldPset);
                weldElement.PropertySetIds.Add(weldPset.Id);
                AddComponentProperties(weldElement, weld);

                scene.Elements.Add(weldElement);
                sceneObjects?.Add(weldId, weld);
                if (options.GenerateGeometry)
                {
                    if (weld.SeamSegments.Count > 0 || weld.SeamPath is not null || weld.ReferenceSegment.HasValue)
                        weldElements.Add((weldId, weld));
                    else if (weld.CoordinateSegment is { } segment)
                        coordinateWeldElements.Add((weldId, weld, segment));
                }

                void AddSeamProperties(WeldSeamAttrRow? attributes, int index)
                {
                    if (attributes is not { } seam) return;

                    weldProps.Add(new SceneProperty
                    {
                        Name = $"Seam {index} Size", Key = $"tekla:weld:seam{index}_size",
                        Value = SceneValue.FromNumber(seam.Size * SectionExtrusionFrame.MetresPerMillimetre, "m",
                            FormattableString.Invariant($"{seam.Size:G} mm")),
                    });
                    weldProps.Add(new SceneProperty
                    {
                        Name = $"Seam {index} Type", Key = $"tekla:weld:seam{index}_type",
                        Value = SceneValue.FromInteger(seam.TypeCode, seam.TypeCode.ToString(CultureInfo.InvariantCulture)),
                    });
                }
            }
        }

        var additionalStraightGroups = new List<(ModelReinforcement Bar, ModelReinforcementBarGeometry Geometry)>();
        var additionalBentGroups = new List<(ModelReinforcement Bar, ModelReinforcementBarGeometry Geometry)>();
        var additionalTranslatedGroups = new List<(ModelReinforcement Bar, ModelReinforcementBarGeometry Geometry)>();
        if (reinforcementCatalog != null && partElementMap != null)
        {
            foreach (var bar in model.Reinforcements)
            {
                if (bar.ResolveBarGeometry(reinforcementCatalog) is not { } geometry)
                    continue;
                // Append newly supported groups without renumbering existing scene elements.
                if (bar is { Subtype: 1, Splices.Count: > 0, ReferencePath.Count: 2, GroupPlacement: null })
                {
                    additionalStraightGroups.Add((bar, geometry));
                    continue;
                }
                if (bar is { Subtype: 0, ReferencePath: [var first, _, _] } && geometry.Path.Vertices[0] != first)
                {
                    additionalTranslatedGroups.Add((bar, geometry));
                    continue;
                }
                if (geometry.Placement is not null && (bar is
                    { Distribution.SpacingModeCode: 1, ReferencePath.Count: 2, ExactSpacingOffsets.Count: > 0 } &&
                    bar.ExactSpacingOffsets.Count == bar.Distribution.SpacingValues.Count ||
                    bar is { Distribution.SpacingModeCode: 1, ReferencePath.Count: 3, Distribution.PlacementPoints.Count: 5 } ||
                    bar.Distribution?.SpacingModeCode == 2 && UsesExtendedCountGeometry(bar.ReferencePath, geometry)))
                {
                    additionalTranslatedGroups.Add((bar, geometry));
                    continue;
                }
                if (bar.GroupPlacement is not null && bar is
                    ({ Distribution.SpacingModeCode: 6 } or { Distribution.SpacingModeCode: 3, ReferencePath.Count: 3 } or
                     { Distribution.SpacingModeCode: 1, ReferencePath.Count: 5 or 6 or 8 }))
                {
                    additionalBentGroups.Add((bar, geometry));
                    continue;
                }
                AddReinforcementBar(bar, bar.HostId, geometry);
            }
        }

        // Append bolt passages so existing part and reinforcement geometry keeps its IDs.
        var splitBoltPassages = new List<(long ElementId, ModelBoltHoleGeometry Geometry, RgbaColor Color)>();
        foreach (var (elementId, bolt) in boltElements)
        {
            var boltBlue = new RgbaColor(0, 0, 255);
            RgbaColor color = ResolveColor(bolt, boltBlue) ?? boltBlue;
            if (color.A == 0) continue;
            var geometry = boltGeometries![bolt.Id];
            if (geometry.Passages.Count == 0) continue;
            if (geometry.Passages[0].Source == ModelBoltPassageSource.SplitPlate)
                splitBoltPassages.Add((elementId, geometry, color));
            else
                AddBoltGeometry(elementId, geometry, color);
        }

        foreach (var (elementId, geometry, color) in splitBoltPassages)
            AddBoltGeometry(elementId, geometry, color);

        void AddBoltGeometry(long elementId, ModelBoltHoleGeometry geometry, RgbaColor color)
        {
            var vertices = new List<Vector3d>(geometry.Passages.Count * 2);
            foreach (var passage in geometry.Passages)
            {
                vertices.Add(ToMetres(passage.First));
                vertices.Add(ToMetres(passage.Second));
            }
            foreach (var rim in geometry.RoundHoleRims)
                AppendRoundHoleRim(vertices, rim);
            foreach (var rim in geometry.RoundHoleExitRims)
                AppendRoundHoleRim(vertices, rim);

            AddLineGeometry(elementId, vertices, color);
            boltPassageGroupCount++;
        }

        // Preserve IDs for previously supported elements and geometries.
        using var generated = model.ResolveGeneratedReinforcementGeometry(reinforcementCatalog,
            options.ReinforcementModelOptions, options.ProfileCatalog).GetEnumerator();
        bool hasGenerated = generated.MoveNext();
        if (reinforcementCatalog != null)
        {
            for (; hasGenerated && generated.Current is ModelResolvedGeneratedReinforcement.StraightGroup(var group, var geometry);
                 hasGenerated = generated.MoveNext())
            {
                if (geometry.TranslatedAxes is { } translated)
                {
                    var vertices = translated.ReferencePath.Vertices;
                    var mesh = RoundSectionMesh.CreateStraightBar(nextGeomId, vertices[0], vertices[1], geometry.ActualDiameter);
                    if (mesh is null) continue;

                    var element = AddReinforcementElement(group, group.Source?.HostId, geometry.Grade, geometry.Size,
                        geometry.ActualDiameter, translated.Placement.BarCount);
                    AddReinforcementMesh(element, mesh, translated.Placement);
                }
                else if (!AddIndividualReinforcementAxes(group, group.Source?.HostId, geometry.Grade, geometry.Size,
                    geometry.ActualDiameter, geometry.CutAxes))
                    continue;
                straightReinforcementGroupCount++;
            }

            foreach (var group in model.Reinforcements)
            {
                if (group.ResolveVariableBarGeometry(reinforcementCatalog) is { } geometry &&
                    AddIndividualReinforcementAxes(group, group.HostId, geometry.Grade, geometry.Size, geometry.ActualDiameter,
                        Enumerable.Range(0, geometry.BarCount).Select(geometry.GetAxis)))
                    straightReinforcementGroupCount++;
            }
        }
        foreach (var (bar, geometry) in additionalStraightGroups)
            AddReinforcementBar(bar, bar.HostId, geometry);
        foreach (var (bar, geometry) in additionalBentGroups.OrderBy(group => group.Bar.Distribution?.SpacingModeCode switch
                 {
                     6 => 0,
                     3 => 1,
                     _ => 2,
                 }).ThenBy(group => group.Bar.ReferencePath.Count))
            AddReinforcementBar(bar, bar.HostId, geometry);
        foreach (var (bar, geometry) in additionalTranslatedGroups.OrderBy(group => group.Bar.Subtype == 0))
            AddReinforcementBar(bar, bar.HostId, geometry);
        if (reinforcementCatalog is not null && partElementMap is not null)
        {
            foreach (var mesh in model.Reinforcements)
                if (mesh.ResolveMeshGeometry(reinforcementCatalog) is { } geometry)
                    AddBentMesh(mesh, geometry);

            for (; hasGenerated; hasGenerated = generated.MoveNext())
            {
                switch (generated.Current)
                {
                    case ModelResolvedGeneratedReinforcement.SharedPath(var group, var geometry):
                        AddReinforcementBar(group, group.Source?.HostId, geometry);
                        break;
                    case ModelResolvedGeneratedReinforcement.IndividualAxes(var group, var geometry):
                        if (AddIndividualReinforcementAxes(group, group.Source?.HostId, geometry.Grade, geometry.Size,
                            geometry.ActualDiameter, geometry.CutAxes))
                            straightReinforcementGroupCount++;
                        break;
                    case ModelResolvedGeneratedReinforcement.IndividualPaths(var group, var geometry):
                        AddIndividualReinforcementPaths(group, geometry);
                        break;
                }
            }
        }

        void AddIndividualReinforcementPaths(ModelGeneratedReinforcementGroup group, ModelGeneratedReinforcementPaths geometry)
        {
            if (geometry.Paths[0].Arcs.Count == 0)
            {
                if (AddIndividualReinforcementAxes(group, group.Source?.HostId, geometry.Grade, geometry.Size,
                    geometry.ActualDiameter, geometry.Paths.Select(path => new ModelStraightReinforcementAxis(
                        path.Vertices[0], path.Vertices[^1]))))
                    straightReinforcementGroupCount++;
                return;
            }

            var element = AddReinforcementElement(group, group.Source?.HostId, geometry.Grade, geometry.Size,
                geometry.ActualDiameter, geometry.Paths.Count);
            foreach (var centerline in geometry.Paths)
                AddReinforcementMesh(element, RoundReinforcementMesh.Create(nextGeomId, centerline, geometry.ActualDiameter), null);
            bentReinforcementGroupCount++;
        }

        void AddBentMesh(ModelReinforcement item, ModelReinforcementMeshGeometry geometry)
        {
            var cross = geometry.CrossBars;
            if (cross.Placement is not { } placement || placement.BarCount > int.MaxValue - geometry.LongitudinalCount)
                return;
            var straight = new List<SceneGeometry>();
            for (int i = 0; i < geometry.LongitudinalCount; i++)
            {
                var axis = geometry.GetLongitudinalAxis(i);
                if (RoundSectionMesh.CreateStraightBar(nextGeomId + i + 1, axis.Start, axis.End,
                    geometry.LongitudinalDiameter) is not { } cylinder)
                    return;
                straight.Add(cylinder);
            }
            var bent = RoundReinforcementMesh.Create(nextGeomId, cross.Path, cross.ActualDiameter);
            var element = AddReinforcementElement(item, item.HostId, cross.Grade, cross.Size, cross.ActualDiameter,
                placement.BarCount + geometry.LongitudinalCount, geometry);
            AddReinforcementMesh(element, bent, placement);
            foreach (var cylinder in straight)
                AddReinforcementMesh(element, cylinder, null);
            bentReinforcementGroupCount++;
        }

        void AddReinforcementBar(ModelObject bar, int? hostId, ModelReinforcementBarGeometry geometry)
        {
            var (grade, size, diameter, centerline, placement) = geometry;
            SceneGeometry mesh;
            if (centerline.Arcs.Count == 0)
            {
                if (RoundSectionMesh.CreateStraightBar(nextGeomId, centerline.Vertices[0], centerline.Vertices[1], diameter) is not { } cylinder)
                    return;
                mesh = cylinder;
                if (placement is null) straightReinforcementCount++;
                else straightReinforcementGroupCount++;
            }
            else
            {
                mesh = RoundReinforcementMesh.Create(nextGeomId, centerline, diameter);
                if (placement is null) bentReinforcementCount++;
                else bentReinforcementGroupCount++;
            }
            var element = AddReinforcementElement(bar, hostId, grade, size, diameter, placement?.BarCount);
            AddReinforcementMesh(element, mesh, placement);
        }

        bool AddIndividualReinforcementAxes(ModelObject group, int? hostId, string grade, string size, double diameter,
            IEnumerable<ModelStraightReinforcementAxis> axes)
        {
            var meshes = new List<SceneGeometry>();
            foreach (var axis in axes)
            {
                var mesh = RoundSectionMesh.CreateStraightBar(nextGeomId + meshes.Count, axis.Start, axis.End, diameter);
                if (mesh is null) return false;
                meshes.Add(mesh);
            }
            if (meshes.Count == 0) return false;
            var element = AddReinforcementElement(group, hostId, grade, size, diameter, meshes.Count);
            foreach (var mesh in meshes)
                AddReinforcementMesh(element, mesh, null);
            return true;
        }

        (long Id, RgbaColor? Color) AddReinforcementElement(ModelObject item, int? hostId, string grade, string size,
            double diameter, int? barCount, ModelReinforcementMeshGeometry? mesh = null)
        {
            long elementId = nextElemId++;
            int? reinforcementClass = item switch
            {
                ModelReinforcement reinforcement => reinforcement.Class,
                ModelGeneratedReinforcementGroup group => group.Class,
                _ => null,
            };
            var assembly = item switch
            {
                ModelReinforcement reinforcement => reinforcement.Assembly,
                ModelGeneratedReinforcementGroup group => group.Source?.Assembly,
                _ => null,
            };
            long parentId = rootElemId;
            if (hostId is int host && partElementMap != null && partElementMap.TryGetValue(host, out long partElementId))
                parentId = partElementId;
            else if (assembly is not null && asmElementMap.TryGetValue(assembly.Id, out long assemblyElementId))
                parentId = assemblyElementId;
            var properties = new ScenePropertySet
            {
                Id = nextPsetId++,
                Name = "Reinforcement",
                Key = "tekla:reinforcement",
                Properties =
                [
                    new() { Name = "Grade", Key = "tekla:reinforcement:grade", Value = SceneValue.FromText(grade) },
                    new() { Name = "Size", Key = "tekla:reinforcement:size", Value = SceneValue.FromText(size) },
                    new()
                    {
                        Name = "Actual Diameter",
                        Key = "tekla:reinforcement:diameter",
                        Value = SceneValue.FromNumber(diameter * SectionExtrusionFrame.MetresPerMillimetre, "m",
                            FormattableString.Invariant($"{diameter:G} mm")),
                    },
                ],
            };
            if (reinforcementClass is int @class)
            {
                properties.Properties.Add(new()
                {
                    Name = "Class",
                    Key = "tekla:reinforcement:class",
                    Value = SceneValue.FromInteger(@class, @class.ToString(CultureInfo.InvariantCulture)),
                });
            }
            if (assembly is not null)
            {
                properties.Properties.Add(new()
                {
                    Name = "Assembly",
                    Key = "tekla:reinforcement:assembly",
                    Value = SceneValue.FromText(AssemblyDisplayName(assembly)),
                });
            }
            if (barCount is int count)
            {
                properties.Properties.Add(new SceneProperty
                {
                    Name = "Bar Count",
                    Key = "tekla:reinforcement:bar-count",
                    Value = SceneValue.FromNumber(count, null, count.ToString(CultureInfo.InvariantCulture)),
                });
            }
            if (mesh is not null)
            {
                properties.Properties.Add(new()
                {
                    Name = "Longitudinal Size",
                    Key = "tekla:reinforcement:longitudinal-size",
                    Value = SceneValue.FromText(mesh.LongitudinalSize),
                });
                properties.Properties.Add(new()
                {
                    Name = "Longitudinal Diameter",
                    Key = "tekla:reinforcement:longitudinal-diameter",
                    Value = SceneValue.FromNumber(mesh.LongitudinalDiameter * SectionExtrusionFrame.MetresPerMillimetre, "m",
                        FormattableString.Invariant($"{mesh.LongitudinalDiameter:G} mm")),
                });
            }
            scene.PropertySets.Add(properties);
            var reinforcementElement = new SceneElement
            {
                Id = elementId,
                ModelId = ModelId,
                Kind = SceneNodeKind.Element,
                ParentId = parentId,
                Name = mesh is not null ? "Reinforcement mesh" : barCount is null ? $"Reinforcing bar {size}" : $"Reinforcement group {size}",
                Category = "Reinforcement",
                TypeName = size,
                SourceId = item.Guid != Guid.Empty ? item.Guid.ToString("D") : $"rebar:{item.Id}",
                IfcGuid = item.IfcGuid,
                PropertySetIds = [properties.Id],
            };
            AddComponentProperties(reinforcementElement, item);
            scene.Elements.Add(reinforcementElement);
            convertedElements++;
            sceneObjects?.Add(elementId, item);
            var color = ResolveColor(item, reinforcementClass is int colorClass ? ColorForClass(colorClass) : null);
            if (color is not { A: 0 }) elementsWithGeometry++;
            return (elementId, color);
        }

        void AddComponentProperties(SceneElement element, ModelObject item)
        {
            if (model.FindOwningComponent(item.Id) is not { } owner) return;
            if (!componentPropertySets.TryGetValue(owner.Id, out int propertySetId))
            {
                propertySetId = nextPsetId++;
                var properties = new List<SceneProperty>
                {
                    new() { Name = "ID", Key = "tekla:component:id",
                        Value = SceneValue.FromInteger(owner.Id, owner.Id.ToString(CultureInfo.InvariantCulture)) },
                };
                int? code = owner switch
                {
                    ModelConnection connection => connection.Number,
                    ModelMacroComponent macro => macro.StoredComponentCode,
                    _ => null,
                };
                if (code is int value)
                    properties.Add(new() { Name = "Code", Key = "tekla:component:code",
                        Value = SceneValue.FromInteger(value, value.ToString(CultureInfo.InvariantCulture)) });
                if (owner is ModelConnection { Name: { Length: > 0 } name })
                    properties.Add(new() { Name = "Name", Key = "tekla:component:name", Value = SceneValue.FromText(name) });
                scene.PropertySets.Add(new ScenePropertySet
                {
                    Id = propertySetId,
                    Name = "Component",
                    Key = "tekla:component",
                    Properties = properties,
                });
                componentPropertySets.Add(owner.Id, propertySetId);
            }
            element.PropertySetIds.Add(propertySetId);
        }

        void AddReinforcementMesh((long Id, RgbaColor? Color) element, SceneGeometry mesh, ModelReinforcementGroupPlacement? placement)
        {
            if (element.Color is { A: 0 }) return;
            scene.Geometries.Add(mesh);
            nextGeomId++;
            if (placement is null)
            {
                scene.Instances.Add(new SceneInstance { ElementId = element.Id, GeometryId = mesh.Id, Color = element.Color });
                return;
            }

            for (int i = 0; i < placement.BarCount; i++)
            {
                scene.Instances.Add(new SceneInstance
                {
                    ElementId = element.Id,
                    GeometryId = mesh.Id,
                    Color = element.Color,
                    Transform = Transform3d.Translate(ToMetres(placement.GetOffset(i))),
                });
            }
        }

        foreach (var (elementId, weld) in weldElements)
        {
            var color = ResolveColor(weld, null);
            if (color is { A: 0 }) continue;
            if (weld.SeamPath is { } seamPath)
            {
                var lines = new List<Vector3d>((seamPath.Points.Count - 1) * 2);
                for (int i = 1; i < seamPath.Points.Count; i++)
                {
                    if (seamPath.Points[i - 1] == seamPath.Points[i]) continue;
                    lines.Add(ToMetres(seamPath.Points[i - 1]));
                    lines.Add(ToMetres(seamPath.Points[i]));
                }
                if (lines.Count > 0)
                {
                    AddLineGeometry(elementId, lines, color);
                    continue;
                }
            }
            if (weld.SeamSegments.Count == 0 && weld.ReferenceSegment is { } reference)
            {
                AddLineGeometry(elementId, [ToMetres(reference.Start), ToMetres(reference.End)], color);
                continue;
            }

            var vertices = new List<Vector3d>(weld.SeamSegments.Count * 2);
            foreach (var seam in weld.SeamSegments)
            {
                vertices.Add(ToMetres(seam.Segment.Start));
                vertices.Add(ToMetres(seam.Segment.End));
            }
            AddLineGeometry(elementId, vertices, color);
        }

        foreach (var (elementId, weld, segment) in coordinateWeldElements)
        {
            var color = ResolveColor(weld, null);
            if (color is { A: 0 }) continue;
            AddLineGeometry(elementId, [ToMetres(segment.Start), ToMetres(segment.End)], color);
        }

        void AddLineGeometry(long elementId, List<Vector3d> vertices, RgbaColor? color = null)
        {
            int geometryId = nextGeomId++;
            scene.Geometries.Add(new SceneGeometry
            {
                Id = geometryId,
                Topology = SceneTopology.Lines,
                Vertices = vertices,
            });
            scene.Instances.Add(new SceneInstance { ElementId = elementId, GeometryId = geometryId, Color = color });
            elementsWithGeometry++;
        }

        var referenceTaskElements = taskHierarchies.Count > 0 && options.IncludeReferenceModels
            ? new List<(int ObjectId, long ElementId)>()
            : null;
        var referenceCacheFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (options.IncludeReferenceModels)
            AddReferenceModels(scene, model, referenceDirectory!, options, diagnostics, referenceTaskElements, referenceCacheFiles);
        if (taskHierarchies.Count > 0)
            AddTaskSchedules(scene, model, taskHierarchies, sceneObjects!, asmElementMap, referenceTaskElements,
                options.GenerateGeometry && reinforcementCatalog is null, diagnostics);
        AddGridAxes(scene, options.GridPlanes);
        var (viewpointBounds, viewpointHiddenElements) = AddModelViews(scene, model, options, sceneObjects, diagnostics);
        diagnostics.AddRange(scene.Validate());
        return new TdbSceneResult(scene, diagnostics, geometryDiagnostics, convertedElements, elementsWithGeometry,
            partCount, proxyBoxCount, centeredPlateCount, catalogISectionCount, roundSectionCount, rectangularHollowSectionCount,
            catalogAngleSectionCount, rectangularSectionCount, catalogChannelSectionCount, taperedISectionCount,
            catalogShapeCount, parametricAngleSectionCount, catalogOutlineCount, straightReinforcementCount, bentReinforcementCount,
            straightReinforcementGroupCount, bentReinforcementGroupCount, boltPassageGroupCount)
        {
            ParametricProfileCount = parametricProfileCount,
            ViewpointBounds = viewpointBounds,
            ViewpointHiddenElements = viewpointHiddenElements,
            ReferenceCacheFiles = referenceCacheFiles.ToArray(),
        };
    }

    private static void AddConnectionAttributes(ModelObject connection, List<SceneProperty> properties)
    {
        foreach (var (name, text) in connection.StringAttributes)
            properties.Add(new SceneProperty { Name = name, Key = $"tekla:attr:{name}", Value = SceneValue.FromText(text) });

        foreach (var (name, number) in connection.NumericAttributes)
        {
            // Keep the existing text key when both attribute tables use the same name.
            string key = connection.StringAttributes.ContainsKey(name) ? $"tekla:numattr:{name}" : $"tekla:attr:{name}";
            properties.Add(new SceneProperty { Name = name, Key = key,
                Value = SceneValue.FromNumber(number, null, number.ToString("G", CultureInfo.InvariantCulture)) });
        }
    }

    private static void AppendRoundHoleRim(List<Vector3d> vertices, ModelBoltRoundHoleRim rim)
    {
        var centre = ToMetres(rim.Center);
        var x = ToMetres(rim.RadiusX);
        var y = ToMetres(rim.RadiusY);
        var start = centre + x;
        var previous = start;
        for (int i = 1; i < BoltHoleOutline.Segments; i++)
        {
            var next = BoltHoleOutline.At(centre, x, y, i);
            vertices.Add(previous);
            vertices.Add(next);
            previous = next;
        }
        vertices.Add(previous);
        vertices.Add(start);
    }

    private static string AssemblyDisplayName(ModelAssembly assembly)
    {
        string mark = $"{assembly.Prefix}{assembly.PositionNumber}".Trim();
        string name = string.IsNullOrEmpty(assembly.Name) ? "Assembly" : assembly.Name;
        return mark.Length > 0 ? $"{mark} {name}" : name;
    }

    private static bool UsesExtendedCountGeometry(IReadOnlyList<ModelVector3D> reference, ModelReinforcementBarGeometry geometry)
    {
        // The original scene supported perpendicular translations and right-angle U profiles.
        if (geometry.Path.Arcs is [var first, var last] &&
            (Math.Abs(Math.Cos(first.SweepRadians)) > 1e-6 || Math.Abs(Math.Cos(last.SweepRadians)) > 1e-6 ||
                Length(first.Normal.X - last.Normal.X, first.Normal.Y - last.Normal.Y, first.Normal.Z - last.Normal.Z) > 1e-6))
            return true;
        if (geometry.Placement is not { BarCount: > 1, LastOffset: var translation })
            return false;
        double span = Length(translation.X, translation.Y, translation.Z);
        for (int i = 1; i < reference.Count; i++)
        {
            var a = reference[i - 1];
            var b = reference[i];
            double x = b.X - a.X, y = b.Y - a.Y, z = b.Z - a.Z;
            double length = Length(x, y, z);
            double projection = x / length * translation.X + y / length * translation.Y + z / length * translation.Z;
            if (Math.Abs(projection) > 1e-6 * span)
                return true;
        }
        return false;

        static double Length(double x, double y, double z) => double.Hypot(double.Hypot(x, y), z);
    }

    private static Vector3d ToMetres(ModelVector3D coordinate)
    {
        const double metres = SectionExtrusionFrame.MetresPerMillimetre;
        return new(coordinate.X * metres, coordinate.Y * metres, coordinate.Z * metres);
    }

    private static RgbaColor ColorForClass(int teklaClass) =>
        TeklaClassPalette.GetColor(teklaClass) is { } rgb
            ? new RgbaColor(rgb.Red, rgb.Green, rgb.Blue)
            : new RgbaColor(144, 202, 249);

    /// <summary>Builds the proxy box of one straight part.</summary>
    /// <returns>The mesh, whether the two points coincide, and whether the dimensions came from the catalog or name.</returns>
    private static (List<Vector3d> Vertices, List<Vector3d> Normals, List<int> Indices, bool DegenerateAxis, bool HasDimensions) BuildBoxMesh(
        ModelPoint p0, ModelPoint p1, string profile, double scale, ProfileCatalogDocument? catalog)
    {
        double dx = (p1.X - p0.X) * scale;
        double dy = (p1.Y - p0.Y) * scale;
        double dz = (p1.Z - p0.Z) * scale;
        double len = Math.Sqrt(dx * dx + dy * dy + dz * dz);

        if (len < 1e-6)
        {
            return ([], [], [], true, false);
        }

        double dirX = dx / len;
        double dirY = dy / len;
        double dirZ = dz / len;

        double perpX, perpY, perpZ;
        if (Math.Abs(dirZ) < 0.9)
        {
            perpX = dirY;
            perpY = -dirX;
            perpZ = 0.0;
        }
        else
        {
            perpX = -dirZ;
            perpY = 0.0;
            perpZ = dirX;
        }
        double perpLen = Math.Sqrt(perpX * perpX + perpY * perpY + perpZ * perpZ);
        if (perpLen > 1e-6)
        {
            perpX /= perpLen;
            perpY /= perpLen;
            perpZ /= perpLen;
        }

        double vX = dirY * perpZ - dirZ * perpY;
        double vY = dirZ * perpX - dirX * perpZ;
        double vZ = dirX * perpY - dirY * perpX;

        var (halfWidthMm, halfHeightMm, hasDimensions) = catalog is not null &&
            catalog.TryGetDimensions(profile, out ProfileCatalogDimensions dimensions)
            ? (dimensions.Width / 2, dimensions.Height / 2, true)
            : ProxyProfileDimensions.Estimate(profile);
        double hw = halfWidthMm * scale;
        double hh = halfHeightMm * scale;

        double x0 = p0.X * scale;
        double y0 = p0.Y * scale;
        double z0 = p0.Z * scale;
        double x1 = p1.X * scale;
        double y1 = p1.Y * scale;
        double z1 = p1.Z * scale;

        // 8 corner positions
        var c0 = new Vector3d(x0 - perpX * hw - vX * hh, y0 - perpY * hw - vY * hh, z0 - perpZ * hw - vZ * hh);
        var c1 = new Vector3d(x0 + perpX * hw - vX * hh, y0 + perpY * hw - vY * hh, z0 + perpZ * hw - vZ * hh);
        var c2 = new Vector3d(x0 + perpX * hw + vX * hh, y0 + perpY * hw + vY * hh, z0 + perpZ * hw + vZ * hh);
        var c3 = new Vector3d(x0 - perpX * hw + vX * hh, y0 - perpY * hw + vY * hh, z0 - perpZ * hw + vZ * hh);
        var c4 = new Vector3d(x1 - perpX * hw - vX * hh, y1 - perpY * hw - vY * hh, z1 - perpZ * hw - vZ * hh);
        var c5 = new Vector3d(x1 + perpX * hw - vX * hh, y1 + perpY * hw - vY * hh, z1 + perpZ * hw - vZ * hh);
        var c6 = new Vector3d(x1 + perpX * hw + vX * hh, y1 + perpY * hw + vY * hh, z1 + perpZ * hw + vZ * hh);
        var c7 = new Vector3d(x1 - perpX * hw + vX * hh, y1 - perpY * hw + vY * hh, z1 - perpZ * hw + vZ * hh);

        var vertices = new List<Vector3d>(24);
        var normals = new List<Vector3d>(24);
        var indices = new List<int>(36);

        void AddFace(Vector3d a, Vector3d b, Vector3d c, Vector3d d, Vector3d normal)
        {
            int baseIdx = vertices.Count;
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            vertices.Add(d);
            normals.Add(normal);
            normals.Add(normal);
            normals.Add(normal);
            normals.Add(normal);
            indices.Add(baseIdx);
            indices.Add(baseIdx + 1);
            indices.Add(baseIdx + 2);
            indices.Add(baseIdx);
            indices.Add(baseIdx + 2);
            indices.Add(baseIdx + 3);
        }

        var nStart = new Vector3d(-dirX, -dirY, -dirZ);
        var nEnd = new Vector3d(dirX, dirY, dirZ);
        var nBottom = new Vector3d(-vX, -vY, -vZ);
        var nRight = new Vector3d(perpX, perpY, perpZ);
        var nTop = new Vector3d(vX, vY, vZ);
        var nLeft = new Vector3d(-perpX, -perpY, -perpZ);

        AddFace(c3, c2, c1, c0, nStart);   // Start cap
        AddFace(c4, c5, c6, c7, nEnd);     // End cap
        AddFace(c0, c1, c5, c4, nBottom);  // Bottom
        AddFace(c1, c2, c6, c5, nRight);   // Right
        AddFace(c2, c3, c7, c6, nTop);     // Top
        AddFace(c3, c0, c4, c7, nLeft);    // Left

        return (vertices, normals, indices, false, hasDimensions);
    }
}
