using System.Globalization;
using IOScene;

namespace TdbIO.Scene;

public static partial class TdbSceneReader
{
    private static string? FindLegacyReferenceCache(string modelDirectory, string hash)
    {
        foreach (string? parent in new[] { modelDirectory, Path.GetDirectoryName(modelDirectory) })
        {
            if (parent == null) continue;
            string root = Path.Combine(parent, "RefCacheFolders");
            var matches = Directory.Exists(root) ? Directory.EnumerateDirectories(root).Where(path =>
            {
                string name = Path.GetFileName(path);
                int separator = name.IndexOf('_');
                return separator > 0 && name.AsSpan(0, separator).IndexOfAnyExceptInRange('0', '9') < 0 &&
                    name.AsSpan(separator + 1).Equals(hash, StringComparison.OrdinalIgnoreCase);
            }).Take(2).ToArray() : [];
            if (matches.Length > 1) throw new InvalidDataException("Several older cache folders match the current revision.");
            if (matches.Length == 1) return matches[0];
        }
        return null;
    }

    private static TrimBimSceneResult ReadLegacyReference(string directory, string name, bool generateGeometry,
        HashSet<string> cacheFiles, bool includeGridAxes = false,
        IReadOnlyCollection<CircularArcSampling.LinearAxes>? hostPlacements = null)
    {
        var source = new SceneDocument { Title = name };
        var diagnostics = new List<SceneDiagnostic>();
        source.Models.Add(new SceneModel { Id = 1, Key = name, Name = name, SourceFormat = "tsfodat" });
        source.Elements.Add(new SceneElement { Id = 1, ModelId = 1, Kind = SceneNodeKind.Model, Name = name });
        bool useZKit = (!HasFile("instances.tsfodat") || !HasFile("definitions.tsfodat")) &&
            HasFile("objects.tsfodat") && HasFile("zkit.tsfodat");
        var instanceTable = useZKit ? null : Open<LegacyReferenceInstancesDocument>("instances.tsfodat");
        var drawables = useZKit ? Open<LegacyReferenceDrawablesDocument>("objects.tsfodat") : null;
        var instances = instanceTable?.Instances ?? drawables!.ReadPlacedInstances().ToArray();
        if (useZKit) cacheFiles.Add(Path.Combine(directory, "zkit.tsfodat"));
        var layers = Open<LegacyReferenceLayersDocument>("layers.tsfodat").Layers.ToDictionary(layer => layer.Id);
        var foreignObjects = ReadOptional<LegacyReferenceObjectsDocument>("foreignobjects.tsfodat",
            "legacy-reference-identity", "object identities");
        var objects = foreignObjects?.Objects.ToDictionary(item => item.Id) ?? [];
        var hierarchy = ReadOptional<LegacyReferenceHierarchyDocument>("hierarchy.tsfodat",
            "legacy-reference-hierarchy", "object relationships");
        var savedRelations = hierarchy?.Relations ?? [];
        var attributes = ReadOptional<LegacyReferenceAttributesDocument>("attributes.tsfodat",
            "legacy-reference-attributes", "object attributes");
        var mechanicalFasteners = attributes != null && foreignObjects != null
            ? attributes.ReadMechanicalFastenerIds(foreignObjects).ToHashSet() : [];
        var instancesByObject = instances.ToLookup(instance => instance.ObjectId);
        var usableRelations = new List<LegacyReferenceRelation>();
        int invalidRelations = 0;
        foreach (var relation in savedRelations)
        {
            if (relation.KindCode is < 1 or > 6) continue;
            if (!HasObject(relation.ParentObjectId) || !HasObject(relation.ChildObjectId) ||
                (relation.KindCode is 5 or 6 && relation.ParentObjectId == relation.ChildObjectId))
            {
                invalidRelations++;
                continue;
            }
            usableRelations.Add(relation);
        }
        if (invalidRelations > 0)
            diagnostics.Add(new(SceneSeverity.Warning, "legacy-reference-hierarchy",
                string.Create(CultureInfo.InvariantCulture, $"The older cache omitted {invalidRelations} relationships with invalid endpoints.")));

        // Keep instance objects in their original order, then add non-geometric objects with saved metadata.
        var propertySets = attributes?.PropertySets ?? [];
        var calculatedGeometry = attributes?.CalculatedGeometryValues;
        var circularHollowExtrusions = attributes?.CircularHollowExtrusions;
        var circularExtrusions = attributes?.CircularExtrusions;
        var rectangularExtrusions = attributes?.RectangularExtrusions;
        var iSectionExtrusions = attributes?.ISectionExtrusions;
        var angleExtrusions = attributes?.AngleExtrusions;
        var channelExtrusions = attributes?.ChannelExtrusions;
        var customExtrusions = attributes?.CustomExtrusions;
        uint[] objectKeys = instances.Select(instance => instance.ObjectId)
            .Union(usableRelations.SelectMany(relation => new[] { relation.ParentObjectId, relation.ChildObjectId }))
            .Union(propertySets.Where(set => HasObject(set.ObjectId)).Select(set => set.ObjectId))
            .Union(objects.Values.Where(item => item.IfcTypeName != null).Select(item => item.Id))
            .Union(attributes?.IfcGlobalIds.Keys.Where(key => objects.GetValueOrDefault(key).IfcGlobalId is null) ?? [])
            .Union(calculatedGeometry?.Keys.Where(HasObject) ?? [])
            .Union(circularHollowExtrusions?.Keys.Where(HasObject) ?? [])
            .Union(circularExtrusions?.Keys.Where(HasObject) ?? [])
            .Union(rectangularExtrusions?.Keys.Where(HasObject) ?? [])
            .Union(iSectionExtrusions?.Keys.Where(HasObject) ?? [])
            .Union(angleExtrusions?.Keys.Where(HasObject) ?? [])
            .Union(channelExtrusions?.Keys.Where(HasObject) ?? [])
            .Union(customExtrusions?.Keys.Where(HasObject) ?? []).ToArray();
        var objectIndices = objectKeys.Select((key, index) => (key, index)).ToDictionary(pair => pair.key, pair => pair.index);
        var relations = usableRelations.Select(relation => new TrimBimObjectRelation(objectIndices[relation.ParentObjectId],
            objectIndices[relation.ChildObjectId], (int)relation.KindCode)).ToArray();
        var objectHierarchy = TrimBimObjectHierarchy.Resolve(relations, objectKeys.Length);
        if (objectHierarchy.DiscardedParentCount > 0)
            diagnostics.Add(new(SceneSeverity.Warning, "legacy-reference-parent",
                string.Create(CultureInfo.InvariantCulture, $"The older cache left {objectHierarchy.DiscardedParentCount} objects at the scene root after encountering conflicting or cyclic parents.")));
        var groupMembers = relations.Where(relation => relation.IsGroupMembership)
            .ToLookup(relation => relation.ParentObjectIndex, relation => relation.ChildObjectIndex);
        var layerProperties = new Dictionary<uint, int>();
        for (int index = 0; index < objectKeys.Length; index++)
        {
            uint objectKey = objectKeys[index];
            string id = objectKey.ToString(CultureInfo.InvariantCulture);
            var savedObject = objects.GetValueOrDefault(objectKey);
            string? ifcGlobalId = savedObject.IfcGlobalId ?? attributes?.IfcGlobalIds.GetValueOrDefault(objectKey);
            var label = attributes?.Labels.GetValueOrDefault(objectKey) ?? default;
            var element = new SceneElement
            {
                Id = ElementId(index), ModelId = 1, ParentId = objectHierarchy.GetParentIndex(index) is int parent ? ElementId(parent) : 1,
                SourceId = ifcGlobalId ?? id, IfcGuid = ifcGlobalId,
                Kind = groupMembers.Contains(index) || TrimBimSceneReader.IsIfcGroup(savedObject.IfcTypeName)
                    ? SceneNodeKind.Group : SceneNodeKind.Element,
                Name = label.Name ?? $"Object {id}",
                Category = savedObject.IfcTypeName ?? (mechanicalFasteners.Contains(objectKey) ? "IFCMECHANICALFASTENER" : string.Empty),
            };
            foreach (uint layerId in instancesByObject[objectKey].Select(instance => instance.LayerId).Distinct())
            {
                if (!layerProperties.TryGetValue(layerId, out int propertySetId))
                {
                    if (!layers.TryGetValue(layerId, out var layer))
                        throw new InvalidDataException("An older cache instance references a missing layer.");
                    propertySetId = source.PropertySets.Count + 1;
                    string key = string.Create(CultureInfo.InvariantCulture, $"tekla:reference-layer:{layerId}");
                    source.PropertySets.Add(new ScenePropertySet
                    {
                        Id = propertySetId, Key = key, Name = "Geometry layer",
                        Properties = [new SceneProperty { Key = $"{key}:name", Name = "Name", Value = SceneValue.FromText(layer.Name) }],
                    });
                    layerProperties.Add(layerId, propertySetId);
                }
                element.PropertySetIds.Add(propertySetId);
            }
            TrimBimSceneReader.AddObjectMetadata(source, element, label.Description, label.ObjectType,
                attributes?.MaterialNames.GetValueOrDefault(objectKey));
            source.Elements.Add(element);
        }
        TrimBimSceneReader.AddLevels(source, objectHierarchy,
            index => objects.GetValueOrDefault(objectKeys[index]).StoreyElevation);
        TrimBimSceneReader.AddGroupMemberships(source, groupMembers);
        var units = (attributes != null && foreignObjects != null ? attributes.ReadPropertyUnits(foreignObjects) : [])
            .ToDictionary(unit => unit.Kind);
        foreach (var set in propertySets)
        {
            if (objectIndices.TryGetValue(set.ObjectId, out int index) &&
                TrimBimSceneReader.AddSavedPropertySet(source, set.Name, set.Properties, units) is int setId)
                source.Elements[index + 1].PropertySetIds.Add(setId);
        }
        if (calculatedGeometry != null)
            AddLegacyCalculatedGeometry(source, objectIndices, calculatedGeometry);
        if (circularHollowExtrusions != null)
            AddLegacyCircularHollowExtrusions(source, objectIndices, circularHollowExtrusions);
        if (circularExtrusions != null)
        {
            foreach (var (objectId, extrusion) in circularExtrusions)
                if (objectIndices.TryGetValue(objectId, out int index))
                    AddLegacyCircularExtrusion(source, source.Elements[index + 1], extrusion);
        }
        if (rectangularExtrusions != null)
            AddLegacyRectangularExtrusions(source, objectIndices, rectangularExtrusions);
        if (iSectionExtrusions != null)
            AddLegacyISectionExtrusions(source, objectIndices, iSectionExtrusions);
        if (angleExtrusions != null)
            AddLegacyAngleExtrusions(source, objectIndices, angleExtrusions);
        if (channelExtrusions != null)
            AddLegacyChannelExtrusions(source, objectIndices, channelExtrusions);
        if (customExtrusions != null)
            AddLegacyCustomExtrusions(source, objectIndices, customExtrusions);
        if (foreignObjects != null && hierarchy != null)
            AddLegacyPortRelations(source, objectIndices, hierarchy.ReadPortRelations(foreignObjects));
        if (attributes != null)
            TrimBimSceneReader.AddCoordinateReferences(source, attributes.CoordinateReferences.Select(entry => entry.Reference));
        if (foreignObjects != null)
        {
            AddLegacyOrientedBounds(source, objectIndices, foreignObjects.OrientedBounds);
            AddLegacyObjectMeasurements(source, objectIndices, foreignObjects.Measurements, calculatedGeometry);
        }

        var gridAttributes = includeGridAxes && attributes is { GridAxes.Count: > 0 } ? attributes : null;
        var zkit = useZKit && (generateGeometry || gridAttributes != null)
            ? Open<LegacyReferenceZKitDocument>("zkit.tsfodat") : null;
        var definitions = useZKit ? null : generateGeometry ? Open<LegacyReferenceDefinitionsDocument>("definitions.tsfodat")
            : gridAttributes != null ? ReadOptional<LegacyReferenceDefinitionsDocument>("definitions.tsfodat",
                "legacy-reference-grid", "grid definitions") : null;
        var curves = zkit == null ? definitions?.CurveSets ?? [] : zkit.ReadCurveDefinitions().ToArray();
        var gridPlacements = gridAttributes?.ResolveGridPlacements(instances, curves) ?? [];
        if (gridAttributes != null && zkit != null && drawables != null)
        {
            var gridFrames = HasFile("instances.tsfodat")
                ? ReadOptional<LegacyReferenceInstancesDocument>("instances.tsfodat", "legacy-reference-grid", "grid placements") : null;
            var byInstance = new Dictionary<LegacyReferenceInstance, LegacyReferenceGridPlacement>();
            if (gridFrames != null)
                foreach (var placement in gridAttributes.ResolveZKitGridPlacements(gridFrames, drawables, zkit))
                    byInstance.TryAdd(placement.Instance, placement);
            foreach (var placement in gridPlacements)
                byInstance.TryAdd(placement.Instance, placement);
            if (gridFrames == null && foreignObjects != null)
                foreach (var placement in gridAttributes.RecoverZKitGridPlacements(foreignObjects, drawables, zkit))
                    byInstance.TryAdd(placement.Instance, placement);
            gridPlacements = instances.Where(byInstance.ContainsKey).Select(instance => byInstance[instance]);
        }
        var gridInstances = gridAttributes != null
            ? AddLegacyGridAxes(source, gridAttributes.Labels, gridPlacements) : [];

        if (generateGeometry)
        {
            var materials = Open<LegacyReferenceMaterialsDocument>("materials.tsfodat").Materials
                .ToDictionary(material => material.Id);
            var textures = new Dictionary<uint, int?>();
            var textureTable = new Lazy<Dictionary<uint, LegacyReferenceTexture>>(ReadTextureTable);
            var geometries = new Dictionary<uint, (int? Mesh, int? Lines, int? Points)>();
            var savedTriangles = new Lazy<LegacyReferenceZKitTriangleLookup?>(ReadSavedTriangles);
            int skippedFaces = 0;
            foreach (var mesh in definitions?.Meshes ?? [])
            {
                var vertices = mesh.Vertices.Select(ToSceneVector).ToArray();
                var normals = mesh.Normals?.Select(ToSceneVector).ToArray();
                var contours = mesh.Polygons.Select(polygon => ((IEnumerable<int>)polygon.VertexIndices, polygon.OuterContourIndex));
                IReadOnlyList<int> indices = TrimBimMeshTriangulation.TriangulateMesh(vertices, normals, contours, out _, out int skipped,
                    recoverRetracedBoundaries: false);
                if (skipped > 0 && mesh.TextureCoordinates == null &&
                    savedTriangles.Value?.ResolveTriangles(mesh) is { } recovered &&
                    recovered.SurfaceArea > LegacyMeshSurfaceArea(vertices, indices) * (1 + 1e-12))
                    indices = recovered.Indices;
                else if (skipped > 0)
                {
                    indices = TrimBimMeshTriangulation.TriangulateMesh(vertices, normals, contours, out _, out skipped);
                    skippedFaces += skipped;
                }
                if (indices.Count == 0) continue;
                int id = source.Geometries.Count + 1;
                geometries.Add(mesh.Id, (id, null, null));
                source.Geometries.Add(new SceneGeometry
                {
                    Id = id, Topology = SceneTopology.Triangles, Vertices = vertices, Indices = indices, Normals = normals,
                    UVs = mesh.TextureCoordinates?.Select(uv => new Vector2d(uv.U, uv.V)).ToArray(),
                });
            }
            foreach (var mesh in zkit?.Meshes ?? [])
                if (mesh.TriangleCornerIndices.Count > 0)
                    geometries.Add(mesh.Id, AddZKitMesh(source, mesh));
            var axisDefinitions = new Dictionary<uint, LegacyReferenceCurveSet>();
            foreach (var curve in curves)
            {
                if (curve.EnvelopeRadius.HasValue) axisDefinitions.Add(curve.Id, curve);
            }
            // Only sets with arcs to sample need their placements.
            var arcIds = curves.Where(curve => curve.Arcs.Any(arc => arc.Radius != 0 && arc.SweepRadians != 0))
                .Select(curve => curve.Id).ToHashSet();
            var curvePlacements = new Dictionary<uint, HashSet<CircularArcSampling.LinearAxes>>();
            foreach (var instance in instances)
            {
                if (gridInstances.Contains(instance) ||
                    axisDefinitions.ContainsKey(instance.DefinitionId)) continue;
                AddCurvePlacement(instance);
            }
            foreach (var curve in curves)
            {
                if (!curve.EnvelopeRadius.HasValue) AddCurveDefinition(curve);
            }
            HashSet<uint> representedObjects = [];
            if (axisDefinitions.Count > 0)
            {
                representedObjects = instances.Where(instance => geometries.ContainsKey(instance.DefinitionId) ||
                    gridInstances.Contains(instance)).Select(instance => instance.ObjectId).ToHashSet();
                foreach (var instance in instances)
                {
                    if (!axisDefinitions.ContainsKey(instance.DefinitionId) || gridInstances.Contains(instance) ||
                        representedObjects.Contains(instance.ObjectId)) continue;
                    AddCurvePlacement(instance);
                }
                var usedAxisIds = instances.Where(instance => axisDefinitions.ContainsKey(instance.DefinitionId) &&
                    !representedObjects.Contains(instance.ObjectId)).Select(instance => instance.DefinitionId).Distinct();
                foreach (uint id in usedAxisIds)
                    AddCurveDefinition(axisDefinitions[id]);
            }

            var axisDiameters = new Dictionary<uint, double?>();
            int skippedInstances = 0, renderedAxisInstances = 0, untexturedInstances = 0;
            foreach (var instance in instances)
            {
                if (gridInstances.Contains(instance)) continue;
                bool isAxis = axisDefinitions.TryGetValue(instance.DefinitionId, out var axis);
                if (isAxis && representedObjects.Contains(instance.ObjectId)) continue;
                if (!geometries.TryGetValue(instance.DefinitionId, out var geometry))
                {
                    skippedInstances++;
                    continue;
                }
                if (!materials.TryGetValue(instance.MaterialId, out var material))
                    throw new InvalidDataException("An older cache instance references a missing material.");
                var rgba = material.Color;
                var transform = new Transform3d(ToSceneVector(instance.AxisX), ToSceneVector(instance.AxisY),
                    ToSceneVector(instance.AxisZ), ToSceneVector(instance.Origin));
                if (geometry.Mesh is int mesh)
                {
                    int? materialId = null;
                    if (material.TextureId is uint texture)
                    {
                        if (useZKit) untexturedInstances++;
                        else materialId = AddLegacyTexture(texture);
                    }
                    AddInstance(mesh, materialId);
                }
                if (geometry.Lines is int lines) AddInstance(lines, null);
                if (geometry.Points is int points) AddInstance(points, null);
                if (axis.EnvelopeRadius is double radius)
                {
                    renderedAxisInstances++;
                    double diameter = 2 * radius;
                    if (diameter <= 0 || !double.IsFinite(diameter) ||
                        (axisDiameters.TryGetValue(instance.ObjectId, out double? previous) && previous != diameter))
                        axisDiameters[instance.ObjectId] = null;
                    else
                        axisDiameters[instance.ObjectId] = diameter;
                }

                void AddInstance(int id, int? materialId) => source.Instances.Add(new SceneInstance
                {
                    ElementId = ElementId(objectIndices[instance.ObjectId]), GeometryId = id,
                    Color = new RgbaColor(rgba.Red, rgba.Green, rgba.Blue, rgba.Alpha),
                    Transform = transform == Transform3d.Identity ? null : transform,
                    MaterialId = materialId,
                });
            }
            foreach (var group in axisDiameters.Where(item => item.Value.HasValue).GroupBy(item => item.Value))
            {
                TrimBimProperty[] properties = [new("Envelope diameter", TrimBimPropertyKind.Length, group.Key.GetValueOrDefault())];
                if (TrimBimSceneReader.AddSavedPropertySet(source, "Saved axis geometry", properties,
                    LegacyMetrePropertyUnits) is int setId)
                {
                    foreach (var (objectId, _) in group)
                        source.Elements[objectIndices[objectId] + 1].PropertySetIds.Add(setId);
                }
            }
            if (renderedAxisInstances > 0)
                diagnostics.Add(new SceneDiagnostic(SceneSeverity.Warning, "legacy-reference-axis-geometry",
                    string.Create(CultureInfo.InvariantCulture,
                        $"The older cache shows saved axes where surfaces are unavailable (instance count {renderedAxisInstances}).")));
            if (untexturedInstances > 0)
                diagnostics.Add(new SceneDiagnostic(SceneSeverity.Warning, "legacy-reference-zkit-texture",
                    string.Create(CultureInfo.InvariantCulture,
                        $"ZKit geometry used saved colors where texture coordinates were unavailable (instance count {untexturedInstances}).")));
            if (skippedInstances > 0 || skippedFaces > 0)
                diagnostics.Add(new SceneDiagnostic(SceneSeverity.Warning, "legacy-reference-incomplete",
                    string.Create(CultureInfo.InvariantCulture,
                        $"The older cache omitted {skippedInstances} instances without supported renderable geometry and {skippedFaces} faces that could not be triangulated.")));

            void AddCurvePlacement(LegacyReferenceInstance instance)
            {
                if (!arcIds.Contains(instance.DefinitionId)) return;
                if (!curvePlacements.TryGetValue(instance.DefinitionId, out var placements))
                    curvePlacements[instance.DefinitionId] = placements = [];
                placements.Add(new(ToSceneVector(instance.AxisX), ToSceneVector(instance.AxisY),
                    ToSceneVector(instance.AxisZ)));
            }

            void AddCurveDefinition(LegacyReferenceCurveSet curves)
            {
                var arcs = curves.Arcs.Select(arc => (arc.Center, arc.Normal, arc.StartDirection,
                    arc.Radius, arc.SweepRadians)).ToArray();
                double[]? arcScales = null;
                if (arcIds.Contains(curves.Id))
                {
                    var radii = new (Vector3d X, Vector3d Y)[arcs.Length];
                    var active = new bool[arcs.Length];
                    for (int index = 0; index < arcs.Length; index++)
                    {
                        var arc = arcs[index];
                        Vector3d radiusX = ToSceneVector(arc.StartDirection) * arc.Radius;
                        radii[index] = (radiusX, Vector3d.Cross(ToSceneVector(arc.Normal), radiusX));
                        active[index] = arc.Radius != 0 && arc.SweepRadians != 0;
                    }
                    arcScales = CircularArcSampling.MaxArcStretches(radii, active,
                        curvePlacements.GetValueOrDefault(curves.Id) ?? [], hostPlacements);
                }
                var (lines, points) = TrimBimSceneReader.AddCurveGeometry(source, curves.Segments, arcs, metresPerUnit: 1,
                    arcScales);
                if (lines != null || points != null) geometries.Add(curves.Id, (null, lines, points));
            }

            int? AddLegacyTexture(uint textureId)
            {
                if (textures.TryGetValue(textureId, out int? id)) return id;
                if (textureTable.Value.TryGetValue(textureId, out var texture) &&
                    TrimBimSceneReader.TextureMimeType(texture.ImageBytes.Span) is string mime)
                {
                    id = source.Textures.Count + 1;
                    source.Textures.Add(new SceneTexture { Id = id.Value, MimeType = mime, Data = texture.ImageBytes.ToArray() });
                    source.Materials.Add(new SceneMaterial { Id = id.Value, TextureId = id, Color = new RgbaColor(255, 255, 255, 255) });
                }
                else
                {
                    diagnostics.Add(new SceneDiagnostic(SceneSeverity.Warning, "legacy-reference-texture",
                        string.Create(CultureInfo.InvariantCulture, $"Image {textureId} is missing or has an unsupported format.")));
                }
                textures.Add(textureId, id);
                return id;
            }
        }

        diagnostics.AddRange(source.Validate());
        return new TrimBimSceneResult(source, diagnostics);

        T Open<T>(string fileName) where T : TdbDocument
        {
            string path = Path.Combine(directory, fileName);
            cacheFiles.Add(path);
            return TdbFile.Open(path) as T ?? throw new InvalidDataException($"Invalid older cache file '{fileName}'.");
        }

        LegacyReferenceZKitTriangleLookup? ReadSavedTriangles()
        {
            if (instanceTable == null || !HasFile("objects.tsfodat") || !HasFile("zkit.tsfodat")) return null;
            var links = ReadOptional<LegacyReferenceDrawablesDocument>("objects.tsfodat",
                "legacy-reference-zkit-links", "ZKit drawable links");
            var saved = ReadOptional<LegacyReferenceZKitDocument>("zkit.tsfodat",
                "legacy-reference-zkit", "ZKit geometry");
            return links != null ? saved?.CreateTriangleLookup(instanceTable, links) : null;
        }

        bool HasFile(string fileName) => File.Exists(Path.Combine(directory, fileName));

        bool HasObject(uint key) => instancesByObject.Contains(key) || objects.ContainsKey(key) ||
            attributes?.IfcGlobalIds.ContainsKey(key) == true;

        static long ElementId(int index) => index + 2L;

        T? ReadOptional<T>(string fileName, string code, string description) where T : TdbDocument
        {
            try
            {
                return Open<T>(fileName);
            }
            catch (FileNotFoundException)
            {
                return null;
            }
            catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                diagnostics.Add(new SceneDiagnostic(SceneSeverity.Warning, code,
                    $"The older cache {description} could not be read. {error.Message}"));
                return null;
            }
        }

        Dictionary<uint, LegacyReferenceTexture> ReadTextureTable()
        {
            try
            {
                return Open<LegacyReferenceTexturesDocument>("textures.tsfodat").Textures.ToDictionary(texture => texture.Id);
            }
            catch (FileNotFoundException)
            {
                return [];
            }
        }
    }
}
