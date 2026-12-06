using System.Globalization;
using IOScene;

namespace TdbIO.Scene;

/// <summary>The exported TrimBIM scene and any conversion or scene validation diagnostics.</summary>
/// <param name="Document">The scene in metres with Z up.</param>
/// <param name="Diagnostics">Findings from conversion and scene validation.</param>
public sealed record TrimBimSceneResult(SceneDocument Document, IReadOnlyList<SceneDiagnostic> Diagnostics);

/// <summary>Converts polygon meshes and curve sets in a TrimBIM cache into a neutral scene.</summary>
public static partial class TrimBimSceneReader
{
    private const int NoParent = -1;
    private const int AmbiguousParent = -2;

    /// <summary>Reads the cache and converts its supported geometry into a scene.</summary>
    /// <param name="path">Path to the TrimBIM cache.</param>
    /// <param name="metresPerUnit">Metres in one cache unit. IFC-derived caches use metres.</param>
    /// <returns>The scene and conversion diagnostics.</returns>
    public static TrimBimSceneResult Read(string path, double metresPerUnit = 1)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (TdbFile.Open(path) is not TrimBimDocument document)
            throw new NotSupportedException("A TRB8 TrimBIM cache is required.");
        return Convert(document, Path.GetFileName(path), path, metresPerUnit);
    }

    /// <summary>Converts an already opened TrimBIM cache into a scene.</summary>
    /// <param name="document">The source cache.</param>
    /// <param name="modelKey">The stable key for the source model in the scene.</param>
    /// <param name="metresPerUnit">Metres in one cache unit. IFC-derived caches use metres.</param>
    /// <returns>The scene and conversion diagnostics.</returns>
    public static TrimBimSceneResult Read(TrimBimDocument document, string modelKey, double metresPerUnit = 1)
        => Convert(document, modelKey, null, metresPerUnit);

    internal static TrimBimSceneResult ReadReference(TrimBimDocument document, string key, bool generateGeometry)
        => Convert(document, key, null, metresPerUnit: 1, generateGeometry);

    private static TrimBimSceneResult Convert(TrimBimDocument document, string key, string? path, double metresPerUnit,
        bool generateGeometry = true)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrEmpty(key);
        if (!double.IsFinite(metresPerUnit) || metresPerUnit <= 0)
            throw new ArgumentOutOfRangeException(nameof(metresPerUnit));
        const int modelId = 1;
        const int rootId = 1;
        var diagnostics = new List<SceneDiagnostic>();
        var scene = new SceneDocument { Title = key };
        scene.Models.Add(new SceneModel
        {
            Id = modelId, Key = key, Name = key, Path = path, SourceFormat = "trb",
            SourceLengthUnit = metresPerUnit == 1 ? "m" : null,
            Application = "Tekla Structures",
            Producer = TdbSceneReader.Producer,
        });
        scene.Elements.Add(new SceneElement { Id = rootId, ModelId = modelId, Kind = SceneNodeKind.Model, Name = key });
        var placements = document.ReadObjectPlacements().ToArray();
        var relations = document.ReadObjectRelations().ToArray();
        int[] parents = ReadParents(relations, placements.Length, diagnostics, out var spatialParents);
        var groupMembers = relations.Where(relation => relation.IsGroupMembership)
            .ToLookup(relation => relation.ParentObjectIndex, relation => relation.ChildObjectIndex);
        var labels = document.ReadObjectLabels().ToDictionary(label => label.ObjectIndex);
        foreach (var placement in placements)
        {
            int index = placement.ObjectIndex;
            string? globalId = placement.IfcGlobalId;
            var label = labels.GetValueOrDefault(index);
            var element = new SceneElement
            {
                Id = ElementId(index), ModelId = modelId, ParentId = parents[index] < 0 ? rootId : ElementId(parents[index]),
                SourceId = globalId, IfcGuid = globalId,
                Kind = groupMembers.Contains(index) || label.TypeName is "IFCGROUP" or "IFCSYSTEM" or "IFCBUILDINGSYSTEM"
                    or "IFCDISTRIBUTIONSYSTEM" or "IFCDISTRIBUTIONCIRCUIT" or "IFCZONE"
                    ? SceneNodeKind.Group : SceneNodeKind.Element,
                Name = label.Name ?? globalId ?? string.Create(CultureInfo.InvariantCulture, $"Object {index + 1}"),
                Category = label.TypeName ?? string.Empty,
            };
            if (label.Description is { } description)
            {
                var properties = new ScenePropertySet
                {
                    Id = scene.PropertySets.Count + 1, Name = "TrimBIM", Key = "trimbim:object",
                    Properties = [new SceneProperty
                    {
                        Name = "Description", Key = "trimbim:object:description", Value = SceneValue.FromText(description),
                    }],
                };
                scene.PropertySets.Add(properties);
                element.PropertySetIds.Add(properties.Id);
            }
            scene.Elements.Add(element);
        }
        AddLevels(scene, placements, parents, spatialParents, metresPerUnit);
        AddPropertySets(scene, document);
        AddGroupMemberships(scene, groupMembers);
        AddCoordinateReferences(scene, document);
        AddImportMetadata(scene, document, diagnostics);

        if (!generateGeometry)
        {
            diagnostics.AddRange(scene.Validate());
            return new TrimBimSceneResult(scene, diagnostics);
        }

        var meshIds = new HashSet<int>();
        foreach (var mesh in document.ReadPolygonMeshes())
        {
            var vertices = mesh.Vertices.Select(Vector).ToArray();
            var normals = mesh.Normals?.Select(Vector).ToArray();
            var polygons = mesh.Polygons.Select(contour => (contour.VertexIndices.Select(index => (int)index),
                contour.OuterContourIndex));
            var triangles = TrimBimMeshTriangulation.TriangulateMesh(vertices, normals, polygons, out int faces, out int skipped);
            if (skipped > 0)
            {
                diagnostics.Add(new(SceneSeverity.Warning, "trimbim-untriangulated",
                    string.Create(CultureInfo.InvariantCulture, $"TrimBIM mesh {mesh.MeshIndex} omitted {skipped} of {faces} faces that could not be triangulated.")));
            }
            if (triangles.Count == 0) continue;
            int id = mesh.MeshIndex + 1;
            meshIds.Add(id);
            scene.Geometries.Add(new SceneGeometry
            {
                Id = id, Topology = SceneTopology.Triangles,
                Vertices = metresPerUnit == 1 ? vertices : vertices.Select(v => v * metresPerUnit).ToArray(),
                Normals = normals,
                UVs = mesh.TextureCoordinates?.Select(uv => new Vector2d(uv.U, uv.V)).ToArray(),
                Indices = triangles,
            });
        }

        var textures = new Lazy<Dictionary<int, TrimBimTexture>>(() => document.ReadTextures().ToDictionary(t => t.TextureIndex));
        var textureMaterials = new Dictionary<int, int?>();
        foreach (var instance in document.ReadPolygonMeshInstances())
        {
            int id = instance.MeshIndex + 1;
            if (!meshIds.Contains(id)) continue;
            var placed = CreateInstance(id, placements[instance.ObjectIndex], instance.Origin,
                instance.AxisX, instance.AxisY, instance.Color, metresPerUnit);
            if (instance.TextureIndex is int texture)
            {
                if (!textureMaterials.TryGetValue(texture, out int? material))
                {
                    material = AddTextureMaterial(scene, textures.Value[texture], diagnostics);
                    textureMaterials.Add(texture, material);
                }
                placed.MaterialId = material;
            }
            scene.Instances.Add(placed);
        }
        AddCurves(scene, document, placements, metresPerUnit);
        diagnostics.AddRange(scene.Validate());
        return new TrimBimSceneResult(scene, diagnostics);
    }

    private static int? AddTextureMaterial(SceneDocument scene, TrimBimTexture texture, List<SceneDiagnostic> diagnostics)
    {
        string? mime = TextureMimeType(texture.ImageBytes.Span);
        if (mime == null)
        {
            diagnostics.Add(new(SceneSeverity.Warning, "trimbim-texture-format",
                string.Create(CultureInfo.InvariantCulture, $"TrimBIM texture {texture.TextureIndex} uses an unsupported image format.")));
            return null;
        }
        int id = texture.TextureIndex + 1;
        scene.Textures.Add(new SceneTexture { Id = id, MimeType = mime, Data = texture.ImageBytes.ToArray() });
        scene.Materials.Add(new SceneMaterial
        {
            Id = id, TextureId = id, Color = new RgbaColor(255, 255, 255, 255),
        });
        return id;
    }

    internal static string? TextureMimeType(ReadOnlySpan<byte> bytes)
        => bytes.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }) ? "image/png"
            : bytes.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }) ? "image/jpeg" : null;

    private static int[] ReadParents(IReadOnlyList<TrimBimObjectRelation> relations, int count,
        List<SceneDiagnostic> diagnostics, out int[] spatialParents)
    {
        var parent = new int[count];
        spatialParents = new int[count];
        Array.Fill(parent, NoParent);
        Array.Fill(spatialParents, NoParent);
        foreach (var relation in relations)
        {
            if (!relation.IsHierarchy) continue;
            int child = relation.ChildObjectIndex;
            var candidates = relation.KindCode == 2 ? spatialParents : parent;
            int previous = candidates[child];
            if (previous == NoParent) candidates[child] = relation.ParentObjectIndex;
            else if (previous != relation.ParentObjectIndex) candidates[child] = AmbiguousParent;
        }

        var visited = new bool[count];
        var onPath = new bool[count];
        var path = new List<int>();
        int discarded = 0;
        // An element may be nested under another element and also contained in a storey.
        for (int i = 0; i < count; i++)
            if (parent[i] == NoParent) parent[i] = spatialParents[i];
        for (int i = 0; i < count; i++)
        {
            if (parent[i] == AmbiguousParent) discarded++;
            int index = i;
            while (index >= 0 && !visited[index] && !onPath[index])
            {
                path.Add(index);
                onPath[index] = true;
                index = parent[index];
            }
            if (index >= 0 && onPath[index])
            {
                parent[path[^1]] = NoParent;
                discarded++;
            }
            foreach (int node in path)
            {
                visited[node] = true;
                onPath[node] = false;
            }
            path.Clear();
        }
        if (discarded > 0)
        {
            diagnostics.Add(new(SceneSeverity.Warning, "trimbim-parent",
                string.Create(CultureInfo.InvariantCulture, $"TrimBIM left {discarded} objects at the scene root after encountering conflicting or cyclic parents.")));
        }
        return parent;
    }

    private static long ElementId(int index) => index + 2L;
    private static Vector3d Vector(ModelVector3D v) => new(v.X, v.Y, v.Z);

    private static SceneInstance CreateInstance(int geometryId, TrimBimObjectPlacement placement,
        ModelVector3D origin, ModelVector3D axisX, ModelVector3D axisY, TrimBimColor? color, double metresPerUnit)
    {
        var resolved = placement.ResolveGeometryPlacement(origin, axisX, axisY, metresPerUnit);
        var transform = new Transform3d(Vector(resolved.AxisX), Vector(resolved.AxisY),
            Vector(resolved.AxisZ), Vector(resolved.Origin));
        return new SceneInstance
        {
            ElementId = ElementId(placement.ObjectIndex), GeometryId = geometryId,
            Transform = transform == Transform3d.Identity ? null : transform,
            Color = color is { } rgba ? new RgbaColor(rgba.Red, rgba.Green, rgba.Blue, rgba.Alpha) : null,
        };
    }
}
