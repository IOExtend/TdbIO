namespace TdbIO.Internal;

internal static class ShapeCatalogFiles
{
    internal static Dictionary<Guid, ShapeGeometryDocument> Read(IReadOnlyList<string> directories,
        TdbReadOptions? options, bool requireBothSubfolders)
    {
        var sources = new Dictionary<Guid, Func<ShapeGeometryDocument>?>();
        var shapes = new Dictionary<Guid, Guid?>();
        foreach (string root in directories)
        {
            ArgumentException.ThrowIfNullOrEmpty(root);
            if (Path.GetExtension(root).Equals(".tsc", StringComparison.OrdinalIgnoreCase) && !Directory.Exists(root))
            {
                var (shapeId, geometryId, mesh) = ShapeCatalogArchive.Read(root, options);
                shapes.TryAdd(shapeId, geometryId);
                sources.TryAdd(geometryId, () => ShapeGeometryDocument.Create(mesh));
                continue;
            }
            if (!requireBothSubfolders && (File.GetAttributes(root) & FileAttributes.Directory) == 0)
                throw new DirectoryNotFoundException($"The shape catalog folder '{root}' does not exist.");

            var definitions = new List<ShapeDefinitionDocument>();
            var legacyMeshes = new List<(Guid Id, Func<ShapeGeometryDocument> Open)>();
            foreach (var path in Files(root, "Shapes", requireBothSubfolders))
            {
                if (!Path.GetExtension(path).Equals(".xml", StringComparison.OrdinalIgnoreCase)) continue;
                switch (TdbFile.Open(path, options))
                {
                    case ShapeDefinitionDocument definition:
                        definitions.Add(definition);
                        break;
                    case ShapeGeometryDocument { GeometryId: Guid id } mesh:
                        legacyMeshes.Add((id, () => mesh));
                        break;
                    default:
                        throw new InvalidDataException("Expected a shape definition or legacy geometry with a GUID in the Shapes directory.");
                }
            }

            var geometryFiles = GeometryFiles(Files(root, "ShapeGeometries",
                requireBothSubfolders && legacyMeshes.Count == 0))
                .Select(file => (file.Id, Open: OpenGeometryFile(file.Path)));
            // Keep ambiguity in the first matching source, including mixed layouts in the same folder.
            foreach (var group in geometryFiles.Concat(legacyMeshes).GroupBy(file => file.Id))
                sources.TryAdd(group.Key, group.Count() == 1 ? group.First().Open : null);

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
            if (geometryId is not Guid id || !sources.TryGetValue(id, out var openGeometry) || openGeometry is null)
                continue;

            if (!filesById.TryGetValue(id, out var geometry))
            {
                var loaded = openGeometry();
                if (loaded.GeometryId is Guid stored && stored != id)
                    throw new InvalidDataException("The stored shape geometry GUID disagrees with the catalog entry.");
                filesById.Add(id, geometry = loaded);
            }
            byShape.Add(shapeId, geometry);
        }
        return byShape;

        Func<ShapeGeometryDocument> OpenGeometryFile(string path) =>
            () => TdbFile.Open(path, options) as ShapeGeometryDocument
                ?? throw new InvalidDataException("Expected a shape geometry file in the ShapeGeometries directory.");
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
