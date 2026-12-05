using System.Globalization;
using IOScene;

namespace TdbIO.Scene;

public static partial class TdbSceneReader
{
    private sealed record ReferenceScene(SceneDocument Source, Dictionary<int, int> Geometries, Dictionary<int, int> Materials,
        Dictionary<int, int> PropertySets);

    private static void AddReferenceModels(SceneDocument scene, TeklaModel model, string modelDirectory,
        TdbSceneOptions options, List<SceneDiagnostic> diagnostics)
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
        foreach (var reference in model.ReferenceModels)
        {
            if (options.VisibleReferenceModelGuids is { } visible &&
                (reference.ObjectGuid is not Guid guid || !visible.Contains(guid)))
                continue;

            var revision = model.GetReferenceModelRevisions(reference.Id).FirstOrDefault(r => r.IsCurrentRevision);
            string? relativePath = revision.CachedTrimBimRelativePath;
            string name = string.IsNullOrEmpty(revision.FileName)
                ? string.Create(CultureInfo.InvariantCulture, $"Reference {reference.Id}") : revision.FileName;
            if (relativePath == null)
            {
                Warn(name, "reference-revision", "The current revision does not identify a supported TrimBIM cache.");
                continue;
            }
            if (!TryReferenceTransform(reference, out var transform))
            {
                Warn(name, "reference-placement", "The saved placement or scale is invalid or unresolved.");
                continue;
            }

            if (!caches.TryGetValue(relativePath, out var cached))
            {
                try
                {
                    string cachePath = Path.Combine(modelDirectory, relativePath);
                    if (TdbFile.Open(cachePath) is not TrimBimDocument trimBim)
                        throw new InvalidDataException("The saved cache is not a TRB8 file.");
                    var result = TrimBimSceneReader.ReadReference(trimBim, name, options.GenerateGeometry);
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
            var elements = cached.Source.Elements.ToDictionary(e => e.Id, _ => refElementId++);
            foreach (var element in cached.Source.Elements)
            {
                scene.Elements.Add(new SceneElement
                {
                    Id = elements[element.Id], ModelId = linkedModel.Id, Kind = element.Kind,
                    ParentId = element.ParentId is long parent ? elements[parent] : null,
                    SourceId = element.SourceId, IfcGuid = element.IfcGuid,
                    Name = element.Kind == SceneNodeKind.Model ? name : element.Name,
                    Category = element.Category,
                    LevelId = element.LevelId is int level ? levels[level] : null,
                    PropertySetIds = element.PropertySetIds.Select(id => cached.PropertySets[id]).ToList(),
                });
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

        void Warn(string name, string code, string message)
            => diagnostics.Add(new(SceneSeverity.Warning, code, $"{name}: {message}"));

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
            return new ReferenceScene(source, geometries, materials, propertySets);
        }
    }

    private static double? PlaceReferenceElevation(double? elevation, Transform3d transform)
    {
        if (elevation is not double height || transform.XAxis.Z != 0 || transform.YAxis.Z != 0) return null;
        double placed = transform.Translation.Z + transform.ZAxis.Z * height;
        return double.IsFinite(placed) ? placed : null;
    }

    private static bool TryReferenceTransform(Db1ReferenceModel reference, out Transform3d transform)
    {
        transform = default;
        if (reference.ModelLocation is not ModelVector3D location || reference.Axes is not CoordsysAxesRow axes ||
            !double.IsFinite(reference.Scale) || reference.Scale <= 0)
            return false;
        var x = new Vector3d(axes.FirstDirection.X, axes.FirstDirection.Y, axes.FirstDirection.Z);
        var y = new Vector3d(axes.SecondDirection.X, axes.SecondDirection.Y, axes.SecondDirection.Z);
        var z = Vector3d.Cross(x, y);
        if (z == Vector3d.Zero) return false;
        double scale = reference.Scale;
        var origin = ToMetres(location);
        transform = new Transform3d(x * scale, y * scale, z * scale, origin);
        return IsFinite(transform.XAxis) && IsFinite(transform.YAxis) && IsFinite(transform.ZAxis) && IsFinite(origin);

        static bool IsFinite(Vector3d v) => double.IsFinite(v.X) && double.IsFinite(v.Y) && double.IsFinite(v.Z);
    }
}
