namespace TdbIO;

/// <summary>Saved import diagnostics and geometry bounds in an older reference cache.</summary>
public sealed class LegacyReferenceInfoDocument : TdbDocument
{
    internal LegacyReferenceInfoDocument(IReadOnlyList<string> importMessages,
        IReadOnlyList<LegacyReferenceClassCount> classCounts, LegacyReferencePrimitiveCounts? primitiveCounts,
        LegacyReferenceCacheBounds? savedBounds, int unsupportedRecordCount)
        : base(TdbFileKind.LegacyReferenceInfo, [])
    {
        ImportMessages = importMessages;
        ClassCounts = classCounts;
        PrimitiveCounts = primitiveCounts;
        SavedBounds = savedBounds;
        UnsupportedRecordCount = unsupportedRecordCount;
    }

    /// <summary>The saved import messages in file order, including their line endings.</summary>
    public IReadOnlyList<string> ImportMessages { get; }

    /// <summary>The saved class counts in file order. The table may omit classes.</summary>
    public IReadOnlyList<LegacyReferenceClassCount> ClassCounts { get; }

    /// <summary>Saved counts of ZKit mesh primitives, or null when the record is absent.</summary>
    public LegacyReferencePrimitiveCounts? PrimitiveCounts { get; }

    /// <summary>The bounds saved by the importer, or null when the record is absent.</summary>
    public LegacyReferenceCacheBounds? SavedBounds { get; }

    /// <summary>The number of records whose kind is not decoded.</summary>
    public int UnsupportedRecordCount { get; }
}

/// <summary>A saved count of reference objects with a given class group and code.</summary>
/// <param name="ClassGroup">The saved class group.</param>
/// <param name="ClassCode">The saved class code within the group.</param>
/// <param name="Count">The saved object count for the class.</param>
public readonly record struct LegacyReferenceClassCount(uint ClassGroup, uint ClassCode, uint Count);

/// <summary>Saved totals across ZKit mesh drawables. Separate path drawables are excluded.</summary>
/// <param name="Triangles">The number of triangles.</param>
/// <param name="FirstEdges">The number of edges in the first edge group.</param>
/// <param name="SecondEdges">The number of edges in the second edge group.</param>
/// <param name="Lines">The number of indexed line segments.</param>
public readonly record struct LegacyReferencePrimitiveCounts(uint Triangles, uint FirstEdges, uint SecondEdges, uint Lines);

/// <summary>Axis-aligned bounds in cache coordinates, in metres.</summary>
/// <param name="Minimum">The minimum extent along each axis.</param>
/// <param name="Maximum">The maximum extent along each axis.</param>
public readonly record struct LegacyReferenceCacheBounds(ModelVector3D Minimum, ModelVector3D Maximum);
