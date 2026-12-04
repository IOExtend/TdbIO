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
            var outer = new List<ushort[]>();
            var holes = new Dictionary<int, List<ushort[]>>();
            foreach (var contour in mesh.Polygons)
            {
                ushort[] indices = ContourIndices(contour, vertices);
                if (contour.OuterContourIndex is not int parent) outer.Add(indices);
                else
                {
                    if (!holes.TryGetValue(parent, out var rings)) holes.Add(parent, rings = []);
                    rings.Add(indices);
                }
            }
            var triangles = new List<int>();
            int skipped = 0;
            for (int i = 0; i < outer.Count; i++)
            {
                holes.TryGetValue(i, out var rings);
                if (TrimBimMeshTriangulation.Triangulate(vertices, outer[i], rings) is { } face)
                {
                    if (normals != null) OrientFace(face, vertices, normals, outer[i]);
                    triangles.AddRange(face);
                }
                else
                    skipped++;
            }
            if (skipped > 0)
            {
                diagnostics.Add(new(SceneSeverity.Warning, "trimbim-untriangulated",
                    string.Create(CultureInfo.InvariantCulture, $"TrimBIM mesh {mesh.MeshIndex} omitted {skipped} of {outer.Count} faces that could not be triangulated.")));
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

    private static ushort[] ContourIndices(TrimBimPolygon contour, Vector3d[] vertices)
    {
        var indices = new List<ushort>(contour.VertexCount);
        foreach (ushort index in contour.VertexIndices)
        {
            if (indices.Count == 0 || vertices[indices[^1]] != vertices[index]) indices.Add(index);
        }
        if (indices.Count > 1 && vertices[indices[^1]] == vertices[indices[0]])
            indices.RemoveAt(indices.Count - 1);
        return indices.ToArray();
    }

    private static void OrientFace(int[] face, Vector3d[] vertices, Vector3d[] normals, ushort[] contour)
    {
        var expected = Vector3d.Zero;
        foreach (ushort i in contour) expected += normals[i];
        var actual = Vector3d.Zero;
        for (int i = 0; i < face.Length; i += 3)
        {
            Vector3d origin = vertices[face[i]];
            actual += Vector3d.Cross(vertices[face[i + 1]] - origin, vertices[face[i + 2]] - origin);
        }
        if (Vector3d.Dot(actual, expected) >= 0) return;
        for (int i = 0; i < face.Length; i += 3)
            (face[i + 1], face[i + 2]) = (face[i + 2], face[i + 1]);
    }

    private static int? AddTextureMaterial(SceneDocument scene, TrimBimTexture texture, List<SceneDiagnostic> diagnostics)
    {
        ReadOnlySpan<byte> bytes = texture.ImageBytes.Span;
        string? mime = bytes.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }) ? "image/png"
            : bytes.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }) ? "image/jpeg" : null;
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
        var local = Transform(origin, axisX, axisY, metresPerUnit);
        var source = Transform(placement.Origin, placement.AxisX, placement.AxisY, metresPerUnit);
        var sourceAxes = source with { Translation = Vector3d.Zero };
        var transform = new Transform3d(sourceAxes.Apply(local.XAxis), sourceAxes.Apply(local.YAxis),
            sourceAxes.Apply(local.ZAxis), source.Apply(local.Translation));
        return new SceneInstance
        {
            ElementId = ElementId(placement.ObjectIndex), GeometryId = geometryId,
            Transform = transform == Transform3d.Identity ? null : transform,
            Color = color is { } rgba ? new RgbaColor(rgba.Red, rgba.Green, rgba.Blue, rgba.Alpha) : null,
        };
    }

    private static Transform3d Transform(ModelVector3D origin, ModelVector3D x, ModelVector3D y, double scale)
    {
        Vector3d axisX = Vector(x), axisY = Vector(y);
        return new(axisX, axisY, Vector3d.Cross(axisX, axisY), Vector(origin) * scale);
    }
}
