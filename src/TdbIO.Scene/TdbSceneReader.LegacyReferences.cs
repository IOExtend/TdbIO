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
        HashSet<string> cacheFiles)
    {
        var source = new SceneDocument { Title = name };
        var diagnostics = new List<SceneDiagnostic>();
        source.Models.Add(new SceneModel { Id = 1, Key = name, Name = name, SourceFormat = "tsfodat" });
        source.Elements.Add(new SceneElement { Id = 1, ModelId = 1, Kind = SceneNodeKind.Model, Name = name });
        var instances = Open<LegacyReferenceInstancesDocument>("instances.tsfodat").Instances;
        var layers = Open<LegacyReferenceLayersDocument>("layers.tsfodat").Layers.ToDictionary(layer => layer.Id);
        var identities = ReadObjectIdentities();
        var layerProperties = new Dictionary<uint, int>();
        var objectIds = new Dictionary<uint, long>();
        foreach (var group in instances.GroupBy(instance => instance.ObjectId))
        {
            string id = group.Key.ToString(CultureInfo.InvariantCulture);
            identities.TryGetValue(group.Key, out string? ifcGlobalId);
            var element = new SceneElement
            {
                Id = source.Elements.Count + 1, ModelId = 1, ParentId = 1, SourceId = ifcGlobalId ?? id,
                IfcGuid = ifcGlobalId, Kind = SceneNodeKind.Element, Name = $"Object {id}",
            };
            foreach (uint layerId in group.Select(instance => instance.LayerId).Distinct())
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
            objectIds.Add(group.Key, element.Id);
            source.Elements.Add(element);
        }

        if (generateGeometry)
        {
            var definitions = Open<LegacyReferenceDefinitionsDocument>("definitions.tsfodat");
            var materials = Open<LegacyReferenceMaterialsDocument>("materials.tsfodat").Materials
                .ToDictionary(material => material.Id);
            var textures = new Dictionary<uint, int?>();
            var textureTable = new Lazy<Dictionary<uint, LegacyReferenceTexture>>(ReadTextureTable);
            var geometries = new Dictionary<uint, (int? Mesh, int? Lines, int? Points)>();
            int skippedFaces = 0;
            foreach (var mesh in definitions.Meshes)
            {
                var vertices = mesh.Vertices.Select(ToSceneVector).ToArray();
                var normals = mesh.Normals?.Select(ToSceneVector).ToArray();
                var contours = mesh.Polygons.Select(polygon => ((IEnumerable<int>)polygon.VertexIndices, polygon.OuterContourIndex));
                var indices = TrimBimMeshTriangulation.TriangulateMesh(vertices, normals, contours, out _, out int skipped);
                skippedFaces += skipped;
                if (indices.Count == 0) continue;
                int id = source.Geometries.Count + 1;
                geometries.Add(mesh.Id, (id, null, null));
                source.Geometries.Add(new SceneGeometry
                {
                    Id = id, Topology = SceneTopology.Triangles, Vertices = vertices, Indices = indices, Normals = normals,
                    UVs = mesh.TextureCoordinates?.Select(uv => new Vector2d(uv.U, uv.V)).ToArray(),
                });
            }
            foreach (var curves in definitions.CurveSets)
            {
                if (curves.EnvelopeRadius != null) continue;
                var arcs = curves.Arcs.Select(arc => (arc.Center, arc.Normal, arc.StartDirection, arc.Radius, arc.SweepRadians));
                var (lines, points) = TrimBimSceneReader.AddCurveGeometry(source, curves.Segments, arcs, metresPerUnit: 1);
                if (lines != null || points != null) geometries.Add(curves.Id, (null, lines, points));
            }
            int skippedInstances = 0;
            foreach (var instance in instances)
            {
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
                    AddInstance(mesh, material.TextureId is uint texture ? AddLegacyTexture(texture) : null);
                if (geometry.Lines is int lines) AddInstance(lines, null);
                if (geometry.Points is int points) AddInstance(points, null);

                void AddInstance(int id, int? materialId) => source.Instances.Add(new SceneInstance
                {
                    ElementId = objectIds[instance.ObjectId], GeometryId = id,
                    Color = new RgbaColor(rgba.Red, rgba.Green, rgba.Blue, rgba.Alpha),
                    Transform = transform == Transform3d.Identity ? null : transform,
                    MaterialId = materialId,
                });
            }
            if (skippedInstances > 0 || skippedFaces > 0)
                diagnostics.Add(new SceneDiagnostic(SceneSeverity.Warning, "legacy-reference-incomplete",
                    string.Create(CultureInfo.InvariantCulture,
                        $"The older cache omitted {skippedInstances} instances without supported renderable geometry and {skippedFaces} faces that could not be triangulated.")));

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

        Dictionary<uint, string?> ReadObjectIdentities()
        {
            try
            {
                return Open<LegacyReferenceObjectsDocument>("foreignobjects.tsfodat").Objects
                    .ToDictionary(item => item.Id, item => item.IfcGlobalId);
            }
            catch (FileNotFoundException)
            {
                return [];
            }
            catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                diagnostics.Add(new SceneDiagnostic(SceneSeverity.Warning, "legacy-reference-identity",
                    $"The older cache object identities could not be read. {error.Message}"));
                return [];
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
