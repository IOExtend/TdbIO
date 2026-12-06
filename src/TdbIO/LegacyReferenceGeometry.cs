namespace TdbIO;

/// <summary>The supported geometry definitions in an older reference cache.</summary>
public sealed class LegacyReferenceDefinitionsDocument : TdbDocument
{
    internal LegacyReferenceDefinitionsDocument(IReadOnlyList<LegacyReferenceMesh> meshes,
        IReadOnlyList<LegacyReferenceCurveSet> curveSets, int unsupportedDefinitionCount)
        : base(TdbFileKind.LegacyReferenceDefinitions, [])
    {
        Meshes = meshes;
        CurveSets = curveSets;
        UnsupportedDefinitionCount = unsupportedDefinitionCount;
    }

    /// <summary>The saved polygon meshes, in file order.</summary>
    public IReadOnlyList<LegacyReferenceMesh> Meshes { get; }

    /// <summary>The saved sets of line segments and circular arcs, in file order.</summary>
    public IReadOnlyList<LegacyReferenceCurveSet> CurveSets { get; }

    /// <summary>The number of saved definitions with an unsupported geometry type.</summary>
    public int UnsupportedDefinitionCount { get; }
}

/// <summary>A saved polygon mesh in an older reference cache.</summary>
/// <param name="Id">The geometry definition key referenced by instances in the same cache.</param>
/// <param name="Vertices">Mesh-local XYZ coordinates in index order.</param>
/// <param name="Polygons">The outer contours followed by the hole contours.</param>
public readonly record struct LegacyReferenceMesh(uint Id, IReadOnlyList<ModelVector3D> Vertices,
    IReadOnlyList<LegacyReferencePolygon> Polygons)
{
    /// <summary>Stored vertex normals in index order, when present.</summary>
    public IReadOnlyList<ModelVector3D>? Normals { get; init; }

    /// <summary>Stored texture coordinates in index order, when present.</summary>
    public IReadOnlyList<TrimBimTextureCoordinate>? TextureCoordinates { get; init; }
}

/// <summary>A saved polygon or hole contour in an older reference cache mesh.</summary>
/// <param name="VertexIndices">Zero-based indices into the mesh vertices, in saved order.</param>
/// <param name="OuterContourIndex">The zero-based outer contour index for a hole, or null for an outer contour.</param>
public readonly record struct LegacyReferencePolygon(IReadOnlyList<int> VertexIndices, int? OuterContourIndex);

/// <summary>A saved set of analytic curves in an older reference cache.</summary>
/// <param name="Id">The geometry definition key referenced by instances in the same cache.</param>
/// <param name="Segments">The saved line segments, including points with coincident endpoints.</param>
/// <param name="Arcs">The saved circular arcs.</param>
public readonly record struct LegacyReferenceCurveSet(uint Id, IReadOnlyList<TrimBimLineSegment> Segments,
    IReadOnlyList<LegacyReferenceCircularArc> Arcs)
{
    /// <summary>The saved radius that expands the bounds of a radius-bearing path, or null for a curve-only definition.</summary>
    public double? EnvelopeRadius { get; init; }
}

/// <summary>A saved circular arc using double precision in an older reference cache.</summary>
/// <param name="Center">The local center of the circle.</param>
/// <param name="Normal">The stored normal of the circle.</param>
/// <param name="StartDirection">The stored direction from the center to the start.</param>
/// <param name="Radius">The stored arc radius.</param>
/// <param name="SweepRadians">The signed sweep angle in radians.</param>
public readonly record struct LegacyReferenceCircularArc(ModelVector3D Center, ModelVector3D Normal,
    ModelVector3D StartDirection, double Radius, double SweepRadians);

/// <summary>The saved images in an older reference cache, in file order.</summary>
public sealed class LegacyReferenceTexturesDocument : TdbDocument
{
    internal LegacyReferenceTexturesDocument(IReadOnlyList<LegacyReferenceTexture> textures)
        : base(TdbFileKind.LegacyReferenceTextures, []) => Textures = textures;

    /// <summary>The images identified by their saved keys.</summary>
    public IReadOnlyList<LegacyReferenceTexture> Textures { get; }
}

/// <summary>An encoded image in an older reference cache.</summary>
/// <param name="Id">The image key referenced by materials in the same cache.</param>
/// <param name="ImageBytes">The original encoded image.</param>
public readonly record struct LegacyReferenceTexture(uint Id, ReadOnlyMemory<byte> ImageBytes);
