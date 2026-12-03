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

    /// <summary>Resolves the part's exact catalogue shape and its supported model placement together.</summary>
    public bool TryGetGeometry(ModelPart part, [NotNullWhen(true)] out ShapeGeometryDocument? geometry,
        out ModelPartFrame frame)
    {
        geometry = null;
        frame = default;
        if (part.CatalogShapeId is not Guid id || !TryGetGeometry(id, out var shape) ||
            (part.CatalogShapeFrame ?? ResolveDepthTwo(part, shape)) is not { } placement)
            return false;

        geometry = shape;
        frame = placement;
        return true;
    }

    /// <summary>Resolves the catalogue geometry and a verified right-handed placement in model millimetres.</summary>
    public bool TryGetPlacedGeometry(ModelPart part, [NotNullWhen(true)] out ShapeGeometryDocument? geometry,
        out ModelShapePlacement placement)
    {
        geometry = null;
        placement = default;
        const double directionTolerance = 1e-8;
        if (!TryGetGeometry(part, out var shape, out var frame) ||
            frame.Axes.FirstDirection.Unit() is not { } x || frame.Axes.SecondDirection.Unit() is not { } y ||
            !(Math.Abs(x.Dot(y)) <= directionTolerance) || x.Cross(y).Unit() is not { } z ||
            !double.IsFinite(frame.Origin.X) || !double.IsFinite(frame.Origin.Y) || !double.IsFinite(frame.Origin.Z))
            return false;

        geometry = shape;
        placement = new(frame.Origin, x, z.Cross(x), z);
        return true;
    }

    internal static ModelPartFrame? ResolveDepthTwo(ModelPart part, ShapeGeometryDocument geometry)
    {
        if (!part.HasCatalogShapeDepthTwo || part.LocalFrame is not { } frame ||
            part.StartPoint is not { } start || geometry.Points.Count == 0)
            return null;

        double lower = geometry.Points.Min(point => point.Z), upper = geometry.Points.Max(point => point.Z);
        const double toleranceMm = 0.001;
        if (!(lower < 0 && upper > 0) || Math.Abs(lower + upper) > toleranceMm)
            return null;

        ModelVector3D x = frame.Axes.FirstDirection, y = frame.Axes.SecondDirection;
        var z = new ModelVector3D(x.Y * y.Z - x.Z * y.Y, x.Z * y.X - x.X * y.Z, x.X * y.Y - x.Y * y.X);
        double length = double.Hypot(double.Hypot(z.X, z.Y), z.Z);
        if (!(length > 0) || !double.IsFinite(length)) return null;

        // K10 already includes the half-depth shift. K13 anchors the positive Z side of the shape.
        double shift = (upper - lower) / (2 * length);
        double dx = frame.Origin.X - start.X + z.X * shift;
        double dy = frame.Origin.Y - start.Y + z.Y * shift;
        double dz = frame.Origin.Z - start.Z + z.Z * shift;
        return double.Hypot(double.Hypot(dx, dy), dz) <= toleranceMm ? frame : null;
    }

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
