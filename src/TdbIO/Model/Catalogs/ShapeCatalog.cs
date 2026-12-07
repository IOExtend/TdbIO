using System.Diagnostics.CodeAnalysis;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>Geometries resolved by shape GUID from explicitly supplied catalog folders or archives.</summary>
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

    /// <summary>Reads a Tekla <c>.tsc</c> shape archive or the <c>Shapes</c> and <c>ShapeGeometries</c>
    /// directories in a model folder. Legacy folders can store both files in <c>Shapes</c>.
    /// Only unambiguous definitions with a matching geometry are indexed.</summary>
    public static ShapeCatalog Open(string modelDirectory, TdbReadOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(modelDirectory);
        return new(ShapeCatalogFiles.Read([modelDirectory], options, requireBothSubfolders: true));
    }

    /// <summary>Reads shape definitions and meshes from ordered catalog folders and Tekla <c>.tsc</c> archives.</summary>
    /// <remarks>For each shape or geometry GUID, the first source containing that GUID takes precedence.
    /// A definition can resolve to geometry from another source. Missing subfolders are skipped.
    /// Ambiguous entries in the first matching source remain unresolved.</remarks>
    public static ShapeCatalog OpenSearchPath(IReadOnlyList<string> directories, TdbReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(directories);
        if (directories.Count == 0)
            throw new ArgumentException("At least one shape catalog path is required.", nameof(directories));
        return new(ShapeCatalogFiles.Read(directories, options, requireBothSubfolders: false));
    }
}
