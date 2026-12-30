using System.Globalization;
using IOScene;

namespace TdbIO.Scene;

public static partial class TdbSceneReader
{
    private sealed record ReferenceScene(SceneDocument Source, Dictionary<int, int> Geometries, Dictionary<int, int> Materials,
        Dictionary<int, int> PropertySets, HashSet<string> UniqueIfcGuids);

    private static void AddReferenceModels(SceneDocument scene, TeklaModel model, string modelDirectory,
        TdbSceneOptions options, List<SceneDiagnostic> diagnostics, List<(int ObjectId, long ElementId)>? taskElements,
        HashSet<string> cacheFiles)
    {
        var caches = new Dictionary<string, ReferenceScene>(StringComparer.OrdinalIgnoreCase);
        var keys = scene.Models.Select(m => m.Key).ToHashSet(StringComparer.Ordinal);
        string hostKey = scene.Models[0].Key;
        long refElementId = scene.Elements.Max(e => e.Id) + 1;
        int geometryId = scene.Geometries.Select(g => g.Id).DefaultIfEmpty().Max() + 1;
        int textureId = scene.Textures.Select(t => t.Id).DefaultIfEmpty().Max() + 1;
        int materialId = scene.Materials.Select(m => m.Id).DefaultIfEmpty().Max() + 1;
        int propertySetId = scene.PropertySets.Select(p => p.Id).DefaultIfEmpty().Max() + 1;
        int levelId = scene.Levels.Select(level => level.Id).DefaultIfEmpty().Max() + 1;
        bool identityReaderAvailable = true;
        var linkedIdentities = new List<(SceneElement Element, Guid Guid)>();
        // A cache is tessellated once, so account for every visible placement before reading it.
        var references = model.ReferenceModels.Where(reference => options.VisibleReferenceModelGuids is not { } visible ||
            (reference.ObjectGuid is Guid guid && visible.Contains(guid))).Select(reference =>
        {
            var revision = model.GetReferenceModelRevisions(reference.Id).FirstOrDefault(r => r.IsCurrentRevision);
            bool hasPlacement = reference.TryGetPlacement(out var placement);
            return (Reference: reference, Revision: revision, HasPlacement: hasPlacement, Placement: placement);
        }).ToArray();
        // The whole linear placements are kept, so each arc is measured in its own placed plane.
        var cacheHosts = new Dictionary<string, HashSet<CircularArcSampling.LinearAxes>>(StringComparer.OrdinalIgnoreCase);
        if (options.GenerateGeometry)
        {
            foreach (var (_, revision, hasPlacement, placement) in references)
            {
                if (!hasPlacement || revision.CachedTrimBimRelativePath is not string path) continue;
                if (!cacheHosts.TryGetValue(path, out var hosts)) cacheHosts.Add(path, hosts = []);
                hosts.Add(new(ToSceneVector(placement.AxisX), ToSceneVector(placement.AxisY),
                    ToSceneVector(placement.AxisZ)));
            }
        }

        foreach (var (reference, revision, hasPlacement, placement) in references)
        {
            string? relativePath = revision.CachedTrimBimRelativePath;
            string name = string.IsNullOrEmpty(revision.FileName)
                ? string.Create(CultureInfo.InvariantCulture, $"Reference {reference.Id}") : revision.FileName;
            if (relativePath == null)
            {
                Warn(name, "reference-revision", "The current revision does not identify a supported TrimBIM cache.");
                continue;
            }
            if (!hasPlacement)
            {
                Warn(name, "reference-placement", "The saved placement or scale is invalid or unresolved.");
                continue;
            }
            var transform = new Transform3d(ToSceneVector(placement.AxisX), ToSceneVector(placement.AxisY),
                ToSceneVector(placement.AxisZ), ToMetres(placement.Origin));

            if (!caches.TryGetValue(relativePath, out var cached))
            {
                try
                {
                    var result = ReadCache(relativePath, revision.Hash, name, cacheHosts.GetValueOrDefault(relativePath));
                    if (result.Diagnostics.FirstOrDefault(d => d.Severity == SceneSeverity.Error) is { } error)
                        throw new InvalidDataException(error.Message);
                    foreach (var diagnostic in result.Diagnostics.Where(d => d.Severity == SceneSeverity.Warning))
                        Warn(name, "reference-geometry", diagnostic.Message);
                    cached = AppendResources(result.Document);
                    caches.Add(relativePath, cached);
                }
                catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException)
                {
                    string message = error is FileNotFoundException or DirectoryNotFoundException
                        ? "The current TrimBIM cache is missing from the model folder."
                        : $"The current TrimBIM cache could not be opened. {error.Message}";
                    Warn(name, "reference-cache", message);
                    continue;
                }
            }

            string id = reference.ObjectGuid is Guid stable && stable != Guid.Empty
                ? stable.ToString("D") : reference.Id.ToString(CultureInfo.InvariantCulture);
            string key = $"{hostKey}/reference/{id}";
            for (int suffix = 2; !keys.Add(key); suffix++)
                key = string.Create(CultureInfo.InvariantCulture, $"{hostKey}/reference/{id}#{suffix}");
            string extension = Path.GetExtension(revision.FileName).ToLowerInvariant();
            var linkedModel = new SceneModel
            {
                Id = scene.Models.Count + 1, Key = key, Name = name, SourceFormat = extension switch
                {
                    ".ifc" or ".ifczip" => "ifc",
                    ".dwg" => "dwg",
                    ".dxf" => "dxf",
                    ".skp" => "skp",
                    ".obj" => "obj",
                    _ => "trb",
                },
                Producer = Producer,
            };
            scene.Models.Add(linkedModel);
            AddPlacedReferenceGridAxes(scene, cached.Source.Grids, linkedModel.Id, transform);
            var levels = new Dictionary<int, int>();
            foreach (var level in cached.Source.Levels)
            {
                int idInHost = levelId++;
                levels.Add(level.Id, idInHost);
                scene.Levels.Add(new SceneLevel
                {
                    Id = idInHost, ModelId = linkedModel.Id, Name = level.Name,
                    Elevation = PlaceReferenceElevation(level.Elevation, transform),
                });
            }
            var identities = cached.UniqueIfcGuids.Count == 0
                ? null : ReadReferenceObjects(reference.Id);
            var elements = cached.Source.Elements.ToDictionary(e => e.Id, _ => refElementId++);
            foreach (var element in cached.Source.Elements)
            {
                var linkedElement = new SceneElement
                {
                    Id = elements[element.Id], ModelId = linkedModel.Id, Kind = element.Kind,
                    ParentId = element.ParentId is long parent ? elements[parent] : null,
                    SourceId = element.SourceId, IfcGuid = element.IfcGuid,
                    Name = element.Kind == SceneNodeKind.Model ? name : element.Name,
                    Category = element.Category,
                    LevelId = element.LevelId is int level ? levels[level] : null,
                    PropertySetIds = element.PropertySetIds.Select(id => cached.PropertySets[id]).ToList(),
                };
                if (identities is not null && element.IfcGuid is string ifcGuid &&
                    cached.UniqueIfcGuids.Contains(ifcGuid) && identities.TryGetValue(ifcGuid, out var identity))
                {
                    if (identity.ObjectGuid != Guid.Empty)
                        linkedIdentities.Add((linkedElement, identity.ObjectGuid));
                    taskElements?.Add((identity.Id, linkedElement.Id));
                }
                scene.Elements.Add(linkedElement);
            }

            var linear = transform with { Translation = Vector3d.Zero };
            foreach (var instance in cached.Source.Instances)
            {
                var placed = (instance.Transform ?? Transform3d.Identity).Then(linear);
                placed = placed with { Translation = placed.Translation + transform.Translation };
                scene.Instances.Add(new SceneInstance
                {
                    ElementId = elements[instance.ElementId],
                    GeometryId = cached.Geometries[instance.GeometryId],
                    MaterialId = instance.MaterialId is int material ? cached.Materials[material] : null,
                    Transform = placed == Transform3d.Identity ? null : placed, Color = instance.Color,
                });
            }
        }

        // Append placement-specific identities after all shared cache properties to retain their IDs.
        foreach (var (element, guid) in linkedIdentities)
        {
            var identity = new ScenePropertySet
            {
                Id = propertySetId++, Name = "Tekla identity", Key = "tekla:reference-object",
                Properties = [new SceneProperty
                {
                    Name = "Tekla object GUID", Key = "tekla:reference-object:guid",
                    Value = SceneValue.FromText(guid.ToString("D")),
                }],
            };
            scene.PropertySets.Add(identity);
            element.PropertySetIds.Add(identity.Id);
        }

        void Warn(string name, string code, string message)
            => diagnostics.Add(new(SceneSeverity.Warning, code, $"{name}: {message}"));

        TrimBimSceneResult ReadCache(string relativePath, string hash, string name,
            IReadOnlyCollection<CircularArcSampling.LinearAxes>? hostPlacements)
        {
            string path = Path.Combine(modelDirectory, relativePath);
            try
            {
                var cache = TdbFile.Open(path) as TrimBimDocument
                    ?? throw new InvalidDataException("The saved cache is not a TRB8 file.");
                cacheFiles.Add(path);
                return TrimBimSceneReader.ReadReference(cache, name, options.GenerateGeometry, hostPlacements);
            }
            catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
            {
                string? legacy = FindLegacyReferenceCache(modelDirectory, hash);
                if (legacy == null) throw;
                return ReadLegacyReference(legacy, name, options.GenerateGeometry, cacheFiles, options.IncludeReferenceGridAxes,
                    hostPlacements);
            }
        }

        Dictionary<string, Db1ReferenceModelObjectIdentity>? ReadReferenceObjects(int referenceId)
        {
            if (!identityReaderAvailable) return null;
            try
            {
                return model.GetReferenceModelObjectIdentities(referenceId)
                    .Where(identity => identity.IfcGlobalId is not null)
                    .GroupBy(identity => identity.IfcGlobalId!, StringComparer.Ordinal)
                    .Where(group => group.Count() == 1)
                    .Select(group => group.First())
                    .Where(identity => identity.ObjectGuid != Guid.Empty || taskElements is not null)
                    .ToDictionary(identity => identity.IfcGlobalId!, StringComparer.Ordinal);
            }
            catch (InvalidDataException error)
            {
                identityReaderAvailable = false;
                diagnostics.Add(new(SceneSeverity.Warning, "reference-identity",
                    $"The saved reference object identities could not be read. {error.Message}"));
                return null;
            }
        }

        ReferenceScene AppendResources(SceneDocument source)
        {
            var geometries = new Dictionary<int, int>();
            foreach (var geometry in source.Geometries)
            {
                geometries.Add(geometry.Id, geometryId);
                geometry.Id = geometryId++;
                scene.Geometries.Add(geometry);
            }
            var textures = new Dictionary<int, int>();
            foreach (var texture in source.Textures)
            {
                textures.Add(texture.Id, textureId);
                texture.Id = textureId++;
                scene.Textures.Add(texture);
            }
            var materials = new Dictionary<int, int>();
            foreach (var material in source.Materials)
            {
                materials.Add(material.Id, materialId);
                material.Id = materialId++;
                if (material.TextureId is int texture) material.TextureId = textures[texture];
                scene.Materials.Add(material);
            }
            var propertySets = new Dictionary<int, int>();
            foreach (var set in source.PropertySets)
            {
                propertySets.Add(set.Id, propertySetId);
                set.Id = propertySetId++;
                scene.PropertySets.Add(set);
            }
            var uniqueIfcGuids = source.Elements.Select(element => element.IfcGuid).OfType<string>()
                .GroupBy(guid => guid, StringComparer.Ordinal).Where(group => group.Count() == 1)
                .Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
            return new ReferenceScene(source, geometries, materials, propertySets, uniqueIfcGuids);
        }
    }

    private static double? PlaceReferenceElevation(double? elevation, Transform3d transform)
    {
        if (elevation is not double height || transform.XAxis.Z != 0 || transform.YAxis.Z != 0) return null;
        double placed = transform.Translation.Z + transform.ZAxis.Z * height;
        return double.IsFinite(placed) ? placed : null;
    }

    private static Vector3d ToSceneVector(ModelVector3D vector) => new(vector.X, vector.Y, vector.Z);
}
