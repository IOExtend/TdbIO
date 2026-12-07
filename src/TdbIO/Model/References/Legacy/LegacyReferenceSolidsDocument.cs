namespace TdbIO;

/// <summary>The saved polygonal geometry from the solids table of an older reference cache.</summary>
public sealed class LegacyReferenceSolidsDocument : TdbDocument
{
    internal LegacyReferenceSolidsDocument(IReadOnlyList<LegacyReferenceSolid> solids, int unsupportedRecordCount)
        : base(TdbFileKind.LegacyReferenceSolids, [])
    {
        Solids = solids;
        UnsupportedRecordCount = unsupportedRecordCount;
    }

    /// <summary>The saved polygonal records in file order, including records with empty geometry.</summary>
    public IReadOnlyList<LegacyReferenceSolid> Solids { get; }

    /// <summary>The number of records with a kind whose topology is not decoded.</summary>
    public int UnsupportedRecordCount { get; }
}

/// <summary>Saved polygonal geometry associated with an object in an older reference cache.</summary>
/// <param name="Id">The record's own key.</param>
/// <param name="ObjectId">The owner key in the foreign object table.</param>
/// <param name="KindCode">The saved record kind, 2 or 3.</param>
/// <param name="Vertices">The saved positions in index order, without any additional instance transform.</param>
/// <param name="Polygons">Exterior contours in face order followed by their hole contours.</param>
public readonly record struct LegacyReferenceSolid(uint Id, uint ObjectId, uint KindCode,
    IReadOnlyList<ModelVector3D> Vertices, IReadOnlyList<LegacyReferencePolygon> Polygons);
