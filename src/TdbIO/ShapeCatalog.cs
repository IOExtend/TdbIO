using System.Diagnostics.CodeAnalysis;

namespace TdbIO;

/// <summary>The resolved definitions and geometries from an explicitly supplied model's shape catalog.</summary>
public sealed class ShapeCatalog
{
    private readonly Dictionary<Guid, ShapeGeometryDocument> geometries;

    private ShapeCatalog(Dictionary<Guid, ShapeGeometryDocument> geometries) => this.geometries = geometries;

    /// <summary>Looks up the geometry for a shape GUID from a model part.</summary>
    public bool TryGetGeometry(Guid shapeId, [NotNullWhen(true)] out ShapeGeometryDocument? geometry) =>
        geometries.TryGetValue(shapeId, out geometry);

    /// <summary>Reads the <c>Shapes</c> and <c>ShapeGeometries</c> directories in the supplied model folder.
    /// Only unambiguous definitions with a matching geometry file are indexed.</summary>
    public static ShapeCatalog Open(string modelDirectory, TdbReadOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(modelDirectory);
        string shapes = Path.Combine(modelDirectory, "Shapes");
        string geometryFolder = Path.Combine(modelDirectory, "ShapeGeometries");
        var geometryFiles = new List<(Guid Id, string Path)>();
        foreach (string path in Directory.EnumerateFiles(geometryFolder))
        {
            string extension = Path.GetExtension(path);
            if ((extension.Equals(".tez", StringComparison.OrdinalIgnoreCase) ||
                 extension.Equals(".xml", StringComparison.OrdinalIgnoreCase)) &&
                Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "D", out Guid id))
                geometryFiles.Add((id, path));
        }
        var paths = geometryFiles.ToLookup(item => item.Id, item => item.Path);
        var definitions = new List<ShapeDefinitionDocument>();
        foreach (string path in Directory.EnumerateFiles(shapes))
        {
            if (!Path.GetExtension(path).Equals(".xml", StringComparison.OrdinalIgnoreCase)) continue;
            if (TdbFile.Open(path, options) is not ShapeDefinitionDocument definition)
                throw new InvalidDataException("Expected a shape definition in the Shapes directory.");
            definitions.Add(definition);
        }

        var filesById = new Dictionary<Guid, ShapeGeometryDocument>();
        var byShape = new Dictionary<Guid, ShapeGeometryDocument>();
        foreach (var group in definitions.GroupBy(shape => shape.ShapeId))
        {
            Guid geometryId = group.First().GeometryId;
            if (group.Any(shape => shape.GeometryId != geometryId) || paths[geometryId].Count() != 1)
                continue;
            if (!filesById.TryGetValue(geometryId, out var geometry))
            {
                if (TdbFile.Open(paths[geometryId].Single(), options) is not ShapeGeometryDocument loaded)
                    throw new InvalidDataException("Expected a shape geometry file in the ShapeGeometries directory.");
                if (loaded.GeometryId is Guid stored && stored != geometryId)
                    throw new InvalidDataException("The stored shape geometry GUID disagrees with the file name.");
                filesById.Add(geometryId, geometry = loaded);
            }
            byShape.Add(group.Key, geometry);
        }
        return new(byShape);
    }
}
