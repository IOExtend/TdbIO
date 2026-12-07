namespace TdbIO;

/// <summary>The links from ZKit drawables to objects, layers and materials in an older reference cache.</summary>
public sealed class LegacyReferenceDrawablesDocument : TdbDocument
{
    internal LegacyReferenceDrawablesDocument(IReadOnlyList<LegacyReferenceDrawableLink> links)
        : base(TdbFileKind.LegacyReferenceDrawables, []) => Links = links;

    /// <summary>The drawable links in saved order.</summary>
    public IReadOnlyList<LegacyReferenceDrawableLink> Links { get; }

    /// <summary>Enumerates equivalent geometry instances in saved order. ZKit drawables are already placed in cache coordinates.</summary>
    public IEnumerable<LegacyReferenceInstance> ReadPlacedInstances() =>
        Links.Select(link => link.AsPlacedInstance());
}

/// <summary>A saved association between a drawable and its presentation data.</summary>
/// <param name="Id">The key in the ZKit geometry table.</param>
/// <param name="MaterialId">The key of the saved material.</param>
/// <param name="LayerId">The key of the saved layer.</param>
/// <param name="ObjectId">The key of the foreign object.</param>
public readonly record struct LegacyReferenceDrawableLink(uint Id, uint MaterialId, uint LayerId, uint ObjectId)
{
    internal LegacyReferenceInstance AsPlacedInstance() =>
        new(Id, MaterialId, LayerId, ObjectId, default, new(1, 0, 0), new(0, 1, 0), new(0, 0, 1));

    internal bool Matches(LegacyReferenceInstance instance) =>
        MaterialId == instance.MaterialId && LayerId == instance.LayerId && ObjectId == instance.ObjectId;
}

/// <summary>Placed geometry saved in the ZKit table of an older reference cache.</summary>
public sealed class LegacyReferenceZKitDocument : TdbDocument
{
    internal LegacyReferenceZKitDocument(IReadOnlyList<LegacyReferenceZKitMesh> meshes,
        IReadOnlyList<LegacyReferenceCurveSet> curveSets, int unsupportedDrawableCount)
        : base(TdbFileKind.LegacyReferenceZKit, [])
    {
        Meshes = meshes;
        CurveSets = curveSets;
        UnsupportedDrawableCount = unsupportedDrawableCount;
    }

    /// <summary>Creates a lookup from the instance and drawable link tables of the same cache.</summary>
    public LegacyReferenceZKitTriangleLookup CreateTriangleLookup(LegacyReferenceInstancesDocument instances,
        LegacyReferenceDrawablesDocument drawables)
    {
        ArgumentNullException.ThrowIfNull(instances);
        ArgumentNullException.ThrowIfNull(drawables);
        return new LegacyReferenceZKitTriangleLookup(instances, drawables, this);
    }

    /// <summary>Saved triangles and straight lines, keyed by their drawable ID.</summary>
    public IReadOnlyList<LegacyReferenceZKitMesh> Meshes { get; }

    /// <summary>Saved axis paths in cache coordinates, in metres.</summary>
    public IReadOnlyList<LegacyReferenceCurveSet> CurveSets { get; }

    /// <summary>Enumerates saved paths followed by the line segments of drawables without triangles.</summary>
    public IEnumerable<LegacyReferenceCurveSet> ReadCurveDefinitions() =>
        CurveSets.Concat(Meshes.Where(mesh => mesh.TriangleCornerIndices.Count == 0)
            .Select(mesh => new LegacyReferenceCurveSet(mesh.Id, Array.AsReadOnly(mesh.ReadLineSegments().ToArray()), [])));

    /// <summary>The number of drawable records with unsupported geometry layouts.</summary>
    public int UnsupportedDrawableCount { get; }
}

/// <summary>A drawable with saved triangles, straight lines or both.</summary>
/// <param name="Id">The key in the drawable link table.</param>
/// <param name="Origin">The cache-space origin in metres.</param>
/// <param name="Vertices">XYZ offsets from <paramref name="Origin"/> in metres.</param>
/// <param name="Normals">The saved cache-space normals.</param>
/// <param name="Corners">The saved pairs of vertex and normal indices.</param>
/// <param name="TriangleCornerIndices">Successive triples of zero-based indices into <paramref name="Corners"/>.</param>
/// <param name="LineVertexIndices">Successive pairs of zero-based indices into <paramref name="Vertices"/>.</param>
public readonly record struct LegacyReferenceZKitMesh(uint Id, ModelVector3D Origin,
    IReadOnlyList<ModelVector3D> Vertices, IReadOnlyList<ModelVector3D> Normals,
    IReadOnlyList<LegacyReferenceZKitCorner> Corners, IReadOnlyList<ushort> TriangleCornerIndices,
    IReadOnlyList<ushort> LineVertexIndices)
{
    /// <summary>The first saved group of polygon edges, in file order.</summary>
    public IReadOnlyList<LegacyReferenceZKitEdge> FirstEdges { get; init; } = [];

    /// <summary>The second saved group of polygon edges, in file order.</summary>
    public IReadOnlyList<LegacyReferenceZKitEdge> SecondEdges { get; init; } = [];

    /// <summary>The saved axis envelope, when its diameter and endpoints can be decoded.</summary>
    public LegacyReferenceZKitAxisEnvelope? AxisEnvelope { get; init; }

    /// <summary>The original trailer bytes when <see cref="AxisEnvelope"/> cannot be decoded.</summary>
    public ReadOnlyMemory<byte> UnparsedTrailer { get; init; }

    /// <summary>Enumerates the saved line segments in cache coordinates, in metres.</summary>
    public IEnumerable<TrimBimLineSegment> ReadLineSegments()
    {
        for (int index = 0; index < LineVertexIndices.Count; index += 2)
            yield return new TrimBimLineSegment(Place(Vertices[LineVertexIndices[index]]),
                Place(Vertices[LineVertexIndices[index + 1]]));
    }

    private ModelVector3D Place(ModelVector3D local) =>
        new(Origin.X + local.X, Origin.Y + local.Y, Origin.Z + local.Z);
}

/// <summary>A saved approximate axial envelope for a ZKit mesh.</summary>
/// <param name="StartOffset">The offset from the mesh origin to the first endpoint, in metres.</param>
/// <param name="EndOffset">The offset from the mesh origin to the second endpoint, in metres.</param>
/// <param name="Diameter">The stored envelope diameter in metres.</param>
public readonly record struct LegacyReferenceZKitAxisEnvelope(ModelVector3D StartOffset, ModelVector3D EndOffset,
    double Diameter);

/// <summary>Zero-based indices for one saved triangle corner.</summary>
/// <param name="VertexIndex">The index into the saved position list.</param>
/// <param name="NormalIndex">The index into the saved normal list.</param>
public readonly record struct LegacyReferenceZKitCorner(ushort VertexIndex, ushort NormalIndex);

/// <summary>A saved polygon edge with two vertex indices and two associated normal indices.</summary>
/// <param name="FirstVertexIndex">The first index into the saved position list.</param>
/// <param name="FirstNormalIndex">The first index into the saved normal list.</param>
/// <param name="SecondVertexIndex">The second index into the saved position list.</param>
/// <param name="SecondNormalIndex">The second index into the saved normal list.</param>
public readonly record struct LegacyReferenceZKitEdge(ushort FirstVertexIndex, ushort FirstNormalIndex,
    ushort SecondVertexIndex, ushort SecondNormalIndex);
