namespace TdbIO.Internal;

internal static class ShapeCatalogFiles
{
    internal static Dictionary<Guid, ShapeGeometryDocument> Read(IReadOnlyList<string> directories,
        TdbReadOptions? options, bool requireBothSubfolders)
    {
        var paths = new Dictionary<Guid, string?>();
        var shapes = new Dictionary<Guid, Guid?>();
        foreach (string root in directories)
        {
            ArgumentException.ThrowIfNullOrEmpty(root);
            if (!requireBothSubfolders && (File.GetAttributes(root) & FileAttributes.Directory) == 0)
                throw new DirectoryNotFoundException($"The shape catalog folder '{root}' does not exist.");

            // Keep ambiguity in the first matching folder, just as for a single catalog.
            foreach (var group in GeometryFiles(Files(root, "ShapeGeometries", requireBothSubfolders)).GroupBy(file => file.Id))
                paths.TryAdd(group.Key, group.Count() == 1 ? group.First().Path : null);

            var definitions = Files(root, "Shapes", requireBothSubfolders)
                .Where(path => Path.GetExtension(path).Equals(".xml", StringComparison.OrdinalIgnoreCase))
                .Select(path => TdbFile.Open(path, options) as ShapeDefinitionDocument
                    ?? throw new InvalidDataException("Expected a shape definition in the Shapes directory."));
            foreach (var group in definitions.GroupBy(shape => shape.ShapeId))
            {
                Guid geometryId = group.First().GeometryId;
                shapes.TryAdd(group.Key, group.All(shape => shape.GeometryId == geometryId) ? geometryId : null);
            }
        }

        var filesById = new Dictionary<Guid, ShapeGeometryDocument>();
        var byShape = new Dictionary<Guid, ShapeGeometryDocument>();
        foreach (var (shapeId, geometryId) in shapes)
        {
            if (geometryId is not Guid id || !paths.TryGetValue(id, out string? path) || path is null)
                continue;

            if (!filesById.TryGetValue(id, out var geometry))
            {
                if (TdbFile.Open(path, options) is not ShapeGeometryDocument loaded)
                    throw new InvalidDataException("Expected a shape geometry file in the ShapeGeometries directory.");
                if (loaded.GeometryId is Guid stored && stored != id)
                    throw new InvalidDataException("The stored shape geometry GUID disagrees with the file name.");
                filesById.Add(id, geometry = loaded);
            }
            byShape.Add(shapeId, geometry);
        }
        return byShape;
    }

    private static IEnumerable<string> Files(string root, string folder, bool required)
    {
        try
        {
            return Directory.GetFiles(Path.Combine(root, folder));
        }
        catch (DirectoryNotFoundException) when (!required)
        {
            return [];
        }
    }

    private static IEnumerable<(Guid Id, string Path)> GeometryFiles(IEnumerable<string> files)
    {
        foreach (string path in files)
        {
            string extension = Path.GetExtension(path);
            if ((extension.Equals(".tez", StringComparison.OrdinalIgnoreCase) ||
                 extension.Equals(".xml", StringComparison.OrdinalIgnoreCase)) &&
                Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "D", out Guid id))
                yield return (id, path);
        }
    }
}
