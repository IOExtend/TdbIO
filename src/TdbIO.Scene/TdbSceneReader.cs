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
/// The scene uses reconstructed meshes for supported convex centered base plates and rectangular proxy boxes for
/// other parts with usable axes. Confirmed bolt passages are represented by line segments.
/// <see cref="TdbSceneResult.GeometryDiagnostics"/> reports default proxy dimensions
/// and parts without a mesh.
/// </summary>
public static class TdbSceneReader
{
    private const int ModelId = 1;

    private static readonly string Producer = "TdbIO.Scene "
        + (typeof(TdbSceneReader).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.2.0");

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
        var scene = new SceneDocument { Title = key };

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
            CreatedAt = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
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
        int straightReinforcementCount = 0;
        int bentReinforcementCount = 0;
        int straightReinforcementGroupCount = 0;
        int bentReinforcementGroupCount = 0;
        int boltPassageGroupCount = 0;
        var boltElements = new List<(long ElementId, ModelBolt Bolt)>();
        var catalogMeshes = new Dictionary<ShapeGeometryDocument, CatalogShapeMesh?>();
        var roundExtensions = options.GenerateGeometry ? model.ResolveRoundExtensions() : null;
        var joinedOperands = roundExtensions?.Values.Select(extension => extension.OperandId).ToHashSet();
        int partCount = 0;
        var geometryDiagnostics = new List<TdbGeometryDiagnostic>();

        // 1. Assemblies
        foreach (var asm in model.Assemblies)
        {
            long asmId = nextElemId++;
            asmElementMap[asm.Id] = asmId;
            convertedElements++;

            string asmMark = $"{asm.Prefix}{asm.PositionNumber}".Trim();
            string asmName = string.IsNullOrEmpty(asm.Name) ? "Assembly" : asm.Name;
            if (!string.IsNullOrEmpty(asmMark))
            {
                asmName = $"{asmMark} {asmName}";
            }

            var asmElement = new SceneElement
            {
                Id = asmId,
                ModelId = ModelId,
                Kind = SceneNodeKind.Group,
                ParentId = rootElemId,
                Name = asmName,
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
            if (part.IsCuttingOperand || joinedOperands?.Contains(part.Id) == true)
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
                AddPartProp("Length", "tekla:part:length", SceneValue.FromNumber(part.Length * 0.001, "m", $"{part.Length:F1} mm"));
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

            scene.Elements.Add(partElement);

            // Material
            string matKey = $"{part.Class}_{part.Material}";
            if (!materialCache.TryGetValue(matKey, out int matId))
            {
                matId = nextMatId++;
                var color = ColorForClass(part.Class);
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
            if (part.GetCenteredPlateGeometry(options.ProfileCatalog) is { } plate &&
                CenteredPlateMesh.TryCreate(nextGeomId, plate, part.GeometryOperations, options.ProfileCatalog, out var plateMesh))
            {
                if (plateMesh is not null && AddSolidGeometry(plateMesh))
                    centeredPlateCount++;
                continue;
            }

            if (part.StartPoint is not { } start || part.EndPoint is not { } end)
            {
                geometryDiagnostics.Add(new(TdbGeometryDiagnosticKind.NoGeometry, partId, partElement.SourceId, part.Profile,
                    string.Create(CultureInfo.InvariantCulture, $"Part {partElement.SourceId}: no start or end point; no mesh was emitted.")));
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

            if (part.ResolveISectionMemberGeometry(options.ProfileCatalog) is { } iSection &&
                CatalogISectionMesh.Create(nextGeomId, iSection) is { } sectionMesh)
            {
                if (AddSectionGeometry(sectionMesh)) catalogISectionCount++;
                continue;
            }

            ModelRoundSection? round = part.RoundSection;
            if (part.PolybeamPath is { } polybeamPath && round is { } tube &&
                RoundPolybeamMesh.Create(nextGeomId, polybeamPath, tube) is { } bentTube)
            {
                if (AddSolidGeometry(bentTube)) roundSectionCount++;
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

            if (!hasDimensions)
            {
                geometryDiagnostics.Add(new(TdbGeometryDiagnosticKind.FallbackDimensions, partId, partElement.SourceId, part.Profile,
                    string.Create(CultureInfo.InvariantCulture, $"Part {partElement.SourceId}: no dimensions were read from the profile name; the proxy box uses the default dimensions 150x150 mm.")));
            }

            bool AddSectionGeometry(SceneGeometry geometry)
            {
                SectionEndFittings.Apply(geometry, part);
                return AddSolidGeometry(geometry);
            }

            bool AddRectangularGeometry(SceneGeometry geometry)
            {
                if (ParallelPrismCuts.TryApply(geometry, part.GeometryOperations, options.ProfileCatalog, out var cut))
                {
                    if (cut is null) return false;
                    geometry = cut;
                }
                if (part.Subtype == 0)
                {
                    var trimmed = ConvexPrismCuts.ApplyThroughContours(geometry, part.GeometryOperations, options.ProfileCatalog);
                    if (trimmed is null) return false;
                    geometry = trimmed;
                }
                return AddSolidGeometry(geometry, applyTaperedCuts: part.Subtype == 0);
            }

            bool AddSolidGeometry(SceneGeometry geometry, bool applyTaperedCuts = false)
            {
                if (PlaneCutMesh.Apply(geometry, part.PlaneOperations) is not { } cut)
                    return false;
                if (ConvexPrismCuts.ApplyFiniteTools(cut, part.GeometryOperations) is not { } clipped)
                    return false;
                cut = clipped;
                if (applyTaperedCuts)
                    cut = TaperedRectangularCuts.Apply(cut, part.GeometryOperations);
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
                    Color = ColorForClass(part.Class),
                });
                nextGeomId++;
                elementsWithGeometry++;
            }
        }

        // 3. Bolts
        if (options.IncludeBolts)
        {
            foreach (var bolt in model.Bolts)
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

                foreach (var (k, v) in bolt.StringAttributes)
                {
                    boltProps.Add(new SceneProperty { Name = k, Key = $"tekla:attr:{k}", Value = SceneValue.FromText(v) });
                }

                var boltPset = new ScenePropertySet
                {
                    Id = nextPsetId++,
                    Name = "Bolt Group",
                    Key = "tekla:bolt",
                    Properties = boltProps,
                };
                scene.PropertySets.Add(boltPset);
                boltElement.PropertySetIds.Add(boltPset.Id);

                scene.Elements.Add(boltElement);
                if (options.GenerateGeometry)
                    boltElements.Add((boltId, bolt));
            }
        }

        // 4. Welds
        if (options.IncludeWelds)
        {
            foreach (var weld in model.Welds)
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

                foreach (var (k, v) in weld.StringAttributes)
                {
                    weldProps.Add(new SceneProperty { Name = k, Key = $"tekla:attr:{k}", Value = SceneValue.FromText(v) });
                }

                var weldPset = new ScenePropertySet
                {
                    Id = nextPsetId++,
                    Name = "Weld",
                    Key = "tekla:weld",
                    Properties = weldProps,
                };
                scene.PropertySets.Add(weldPset);
                weldElement.PropertySetIds.Add(weldPset.Id);

                scene.Elements.Add(weldElement);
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
        var splitBoltPassages = new List<(long ElementId, IReadOnlyList<ModelBoltSplitPlatePassage> Passages)>();
        foreach (var (elementId, bolt) in boltElements)
        {
            var passages = bolt.ResolveBasePassages(options.ProfileCatalog);
            if (passages.Count == 0)
            {
                var split = bolt.ResolveSplitPlatePassages();
                if (split.Count > 0) splitBoltPassages.Add((elementId, split));
                continue;
            }

            var vertices = new List<Vector3d>(passages.Count * 2);
            foreach (var passage in passages)
            {
                vertices.Add(ToMetres(passage.First));
                vertices.Add(ToMetres(passage.Second));
            }
            AddBoltGeometry(elementId, vertices);
        }

        foreach (var (elementId, passages) in splitBoltPassages)
        {
            var vertices = new List<Vector3d>(passages.Count * 2);
            foreach (var passage in passages)
            {
                vertices.Add(ToMetres(passage.Start));
                vertices.Add(ToMetres(passage.End));
            }
            AddBoltGeometry(elementId, vertices);
        }

        void AddBoltGeometry(long elementId, List<Vector3d> vertices)
        {
            int geometryId = nextGeomId++;
            scene.Geometries.Add(new SceneGeometry
            {
                Id = geometryId,
                Topology = SceneTopology.Lines,
                Vertices = vertices,
            });
            scene.Instances.Add(new SceneInstance { ElementId = elementId, GeometryId = geometryId });
            boltPassageGroupCount++;
            elementsWithGeometry++;
        }

        // Preserve IDs for previously supported elements and geometries.
        if (reinforcementCatalog != null)
        {
            foreach (var group in model.GeneratedReinforcementGroups)
            {
                if (group.ResolveBarGeometry(reinforcementCatalog, options.ReinforcementModelOptions) is not { } geometry)
                    continue;

                if (geometry.TranslatedAxes is { } translated)
                {
                    var vertices = translated.ReferencePath.Vertices;
                    var mesh = RoundSectionMesh.CreateStraightBar(nextGeomId, vertices[0], vertices[1], geometry.ActualDiameter);
                    if (mesh is null) continue;

                    long id = AddReinforcementElement(group, group.Source?.HostId, geometry.Grade, geometry.Size,
                        geometry.ActualDiameter, translated.Placement.BarCount);
                    AddReinforcementMesh(id, mesh, translated.Placement);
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

            foreach (var group in model.GeneratedReinforcementGroups)
                if (group.ResolveBentBarGeometry(reinforcementCatalog) is { } geometry)
                    AddReinforcementBar(group, group.Source?.HostId, geometry);

            foreach (var group in model.GeneratedReinforcementGroups)
                if (group.ResolveLegFaceBarGeometry(reinforcementCatalog) is { } geometry)
                    AddReinforcementBar(group, group.Source?.HostId, geometry);

            foreach (var group in model.GeneratedReinforcementGroups)
                if (group.ResolveLegSurfaceBarGeometry(reinforcementCatalog, options.ProfileCatalog) is { } geometry &&
                    AddIndividualReinforcementAxes(group, group.Source?.HostId, geometry.Grade, geometry.Size,
                        geometry.ActualDiameter, geometry.CutAxes))
                    straightReinforcementGroupCount++;

            foreach (var group in model.GeneratedReinforcementGroups)
                if (group.ResolveCurvedLegSurfaceBarGeometry(reinforcementCatalog, options.ProfileCatalog) is { } geometry &&
                    AddIndividualReinforcementAxes(group, group.Source?.HostId, geometry.Grade, geometry.Size,
                        geometry.ActualDiameter, geometry.CutAxes))
                    straightReinforcementGroupCount++;

            foreach (var group in model.GeneratedReinforcementGroups)
                if (group.ResolveFacetedGuideBarGeometry(reinforcementCatalog) is { } geometry)
                    AddIndividualReinforcementPaths(group, geometry);

            foreach (var group in model.GeneratedReinforcementGroups)
                if (group.ResolveCurvedLegFaceBarGeometry(reinforcementCatalog) is { } geometry)
                    AddIndividualReinforcementPaths(group, geometry);

            // Keep element and geometry IDs stable for groups on the source axis.
            var hookedStirrups = model.GeneratedReinforcementGroups
                .Select(group => (Group: group, Geometry: group.ResolveHookedStirrupGeometry(reinforcementCatalog, options.ProfileCatalog)))
                .OrderBy(item => IsObliqueHookedGuide(item.Group, item.Geometry));
            foreach (var (group, geometry) in hookedStirrups)
                if (geometry is not null)
                    AddReinforcementBar(group, group.Source?.HostId, geometry);

            foreach (var group in model.GeneratedReinforcementGroups)
                if (group.ResolveSplitLegSurfaceBarGeometry(reinforcementCatalog, options.ProfileCatalog) is { } geometry)
                    AddReinforcementBar(group, group.Source?.HostId, geometry);

            foreach (var group in model.GeneratedReinforcementGroups)
                if (group.ResolveSplitCurvedLegSurfaceBarGeometry(reinforcementCatalog, options.ProfileCatalog) is { } geometry)
                    AddReinforcementBar(group, group.Source?.HostId, geometry);

            foreach (var group in model.GeneratedReinforcementGroups)
                if (group.ResolveStaggeredLegSurfaceBarGeometry(reinforcementCatalog, options.ProfileCatalog) is { } geometry)
                    AddReinforcementBar(group, group.Source?.HostId, geometry);

            foreach (var group in model.GeneratedReinforcementGroups)
                if (group.ResolveJoinedSplitLegSurfaceBarGeometry(reinforcementCatalog, options.ProfileCatalog) is { } geometry)
                    AddIndividualReinforcementPaths(group, geometry);

            foreach (var group in model.GeneratedReinforcementGroups)
                if (group.ResolveLappedSplitLegSurfaceBarGeometry(reinforcementCatalog, options.ProfileCatalog) is { } geometry)
                    AddIndividualReinforcementPaths(group, geometry);

            foreach (var group in model.GeneratedReinforcementGroups)
                if (group.ResolveCutStaggeredLegSurfaceBarGeometry(reinforcementCatalog, options.ProfileCatalog) is { } geometry &&
                    AddIndividualReinforcementAxes(group, group.Source?.HostId, geometry.Grade, geometry.Size,
                        geometry.ActualDiameter, geometry.CutAxes))
                    straightReinforcementGroupCount++;

            foreach (var group in model.GeneratedReinforcementGroups)
                if (group.ResolveSplitEndLoopGeometry(reinforcementCatalog, options.ProfileCatalog) is { } geometry)
                    AddIndividualReinforcementPaths(group, geometry);

            foreach (var group in model.GeneratedReinforcementGroups)
                if (group.ResolveCurvedHookedStirrupGeometry(reinforcementCatalog, options.ProfileCatalog) is { } geometry)
                    AddIndividualReinforcementPaths(group, geometry);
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

            long id = AddReinforcementElement(group, group.Source?.HostId, geometry.Grade, geometry.Size,
                geometry.ActualDiameter, geometry.Paths.Count);
            foreach (var centerline in geometry.Paths)
                AddReinforcementMesh(id, RoundReinforcementMesh.Create(nextGeomId, centerline, geometry.ActualDiameter), null);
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
            long id = AddReinforcementElement(item, item.HostId, cross.Grade, cross.Size, cross.ActualDiameter,
                placement.BarCount + geometry.LongitudinalCount, geometry);
            AddReinforcementMesh(id, bent, placement);
            foreach (var cylinder in straight)
                AddReinforcementMesh(id, cylinder, null);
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
            long elementId = AddReinforcementElement(bar, hostId, grade, size, diameter, placement?.BarCount);
            AddReinforcementMesh(elementId, mesh, placement);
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
            long id = AddReinforcementElement(group, hostId, grade, size, diameter, meshes.Count);
            foreach (var mesh in meshes)
                AddReinforcementMesh(id, mesh, null);
            return true;
        }

        long AddReinforcementElement(ModelObject item, int? hostId, string grade, string size, double diameter, int? barCount,
            ModelReinforcementMeshGeometry? mesh = null)
        {
            long elementId = nextElemId++;
            long parentId = hostId is int host && partElementMap != null && partElementMap.TryGetValue(host, out long partElementId)
                ? partElementId
                : rootElemId;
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
            scene.Elements.Add(new SceneElement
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
            });
            convertedElements++;
            elementsWithGeometry++;
            return elementId;
        }

        void AddReinforcementMesh(long elementId, SceneGeometry mesh, ModelReinforcementGroupPlacement? placement)
        {
            scene.Geometries.Add(mesh);
            nextGeomId++;
            if (placement is null)
            {
                scene.Instances.Add(new SceneInstance { ElementId = elementId, GeometryId = mesh.Id });
                return;
            }

            for (int i = 0; i < placement.BarCount; i++)
            {
                scene.Instances.Add(new SceneInstance
                {
                    ElementId = elementId,
                    GeometryId = mesh.Id,
                    Transform = Transform3d.Translate(ToMetres(placement.GetOffset(i))),
                });
            }
        }

        var diagnostics = scene.Validate();
        return new TdbSceneResult(scene, diagnostics, geometryDiagnostics, convertedElements, elementsWithGeometry,
            partCount, centeredPlateCount, catalogISectionCount, roundSectionCount, rectangularHollowSectionCount,
            catalogAngleSectionCount, rectangularSectionCount, catalogChannelSectionCount, taperedISectionCount,
            catalogShapeCount, parametricAngleSectionCount, catalogOutlineCount, straightReinforcementCount, bentReinforcementCount,
            straightReinforcementGroupCount, bentReinforcementGroupCount, boltPassageGroupCount);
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

    private static bool IsObliqueHookedGuide(ModelGeneratedReinforcementGroup group, ModelReinforcementBarGeometry? geometry)
    {
        if (geometry?.Placement is not { } positions || group.Source?.StoredSubtype9Definition?.StoredFrame is not { } frame)
            return false;
        var cross = Vector3d.Cross(ToMetres(positions.LastOffset).Normalized(), ToMetres(frame.AxisX).Normalized());
        return Vector3d.Dot(cross, cross) > 1e-12;
    }

    private static Vector3d ToMetres(ModelVector3D coordinate)
    {
        const double metres = SectionExtrusionFrame.MetresPerMillimetre;
        return new(coordinate.X * metres, coordinate.Y * metres, coordinate.Z * metres);
    }

    private static RgbaColor ColorForClass(int teklaClass) => teklaClass switch
    {
        1 => new RgbaColor(178, 178, 178), // Grey
        2 => new RgbaColor(217, 56, 58),   // Red
        3 => new RgbaColor(92, 184, 92),   // Green
        4 => new RgbaColor(51, 122, 183),  // Blue
        5 => new RgbaColor(91, 192, 222),  // Cyan
        6 => new RgbaColor(217, 83, 79),   // Magenta
        7 => new RgbaColor(240, 173, 78),  // Orange / Yellow
        8 => new RgbaColor(139, 69, 19),   // Brown
        9 => new RgbaColor(46, 125, 50),   // Dark Green
        10 => new RgbaColor(21, 101, 192), // Dark Blue
        11 => new RgbaColor(123, 31, 162), // Purple
        12 => new RgbaColor(0, 137, 123),  // Teal
        13 => new RgbaColor(233, 30, 99),  // Pink
        14 => new RgbaColor(84, 110, 122), // Dark Grey
        _ => new RgbaColor(144, 202, 249), // Default Light Blue
    };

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
