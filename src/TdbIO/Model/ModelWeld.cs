namespace TdbIO;

/// <summary>Represents a structural weld connecting two or more parts.</summary>
public sealed class ModelWeld : ModelObject
{
    internal ModelWeld(
        int id,
        Guid guid,
        int type,
        int subtype,
        int phase,
        int? parentId,
        int? assemblyId,
        int commonAttrId,
        IReadOnlyDictionary<string, string>? stringAttributes = null,
        IReadOnlyDictionary<string, double>? numericAttributes = null)
        : base(id, guid, type, subtype, phase, parentId, assemblyId, stringAttributes, numericAttributes)
    {
        CommonAttrId = commonAttrId;
        ConnectedParts = Array.Empty<ModelPart>();
    }

    /// <summary>The identifier of the common weld attributes row.</summary>
    public int CommonAttrId { get; }

    /// <summary>The saved weld record and all of its attribute references.</summary>
    public WeldingRow? StoredWelding { get; internal init; }

    /// <summary>The unique active row for the first saved seam, when available.</summary>
    public WeldSeamAttrRow? StoredSeam1Attributes { get; internal init; }

    /// <summary>The unique active row for the second saved seam, when available.</summary>
    public WeldSeamAttrRow? StoredSeam2Attributes { get; internal init; }

    /// <summary>The unique active common weld attribute row, when available.</summary>
    public WeldCommonAttrRow? StoredCommonAttributes { get; internal init; }

    /// <summary>The resolved weld reference text, or null if its string reference is unavailable.</summary>
    public string? ReferenceText { get; internal init; }

    /// <summary>The parent connection or component creating this weld, or <c>null</c> if none.</summary>
    public ModelObject? Parent { get; internal set; }

    /// <summary>The assembly this weld belongs to, or <c>null</c> if not set.</summary>
    public ModelAssembly? Assembly { get; internal set; }

    /// <summary>The parts joined by this weld.</summary>
    public IReadOnlyList<ModelPart> ConnectedParts { get; internal set; }

    /// <summary>The saved straight reference segment in model millimetres, when resolved.</summary>
    public ModelWeldSegment? ReferenceSegment { get; internal set; }

    /// <summary>The straight span resolved from the saved weld coordinate system in model millimetres.</summary>
    /// <remarks>Available for supported welds that have no active seam or reference polygon relation.</remarks>
    public ModelWeldSegment? CoordinateSegment { get; internal set; }

    /// <summary>The stored straight seam spans in relationship order.</summary>
    public IReadOnlyList<ModelWeldSeamSegment> SeamSegments { get; internal set; } = [];

    /// <summary>The decoded multi-point seam path, when stored in a supported pair of polygon records.</summary>
    public ModelWeldSeamPath? SeamPath { get; internal set; }

    /// <inheritdoc/>
    public override string ToString() => $"Weld #{Id} ({Guid}) AttrId={CommonAttrId}";
}

/// <summary>The endpoints of a straight weld span.</summary>
/// <param name="Start">The first point in model millimetres.</param>
/// <param name="End">The second point in model millimetres.</param>
public readonly record struct ModelWeldSegment(ModelVector3D Start, ModelVector3D End);

/// <summary>A straight span saved by the weld polygon records.</summary>
/// <param name="RecordId">The referenced table 43 identifier.</param>
/// <param name="SeamCode">The saved seam selector code.</param>
/// <param name="Segment">The endpoints in model millimetres.</param>
public readonly record struct ModelWeldSeamSegment(int RecordId, int SeamCode, ModelWeldSegment Segment);

/// <summary>The ordered points of a seam path stored in two weld polygon records.</summary>
/// <param name="RecordId">The table 43 identifier shared by the two records.</param>
/// <param name="SeamCode">The saved seam selector code.</param>
/// <param name="Points">The path in model millimetres, including the saved final point.</param>
public sealed record ModelWeldSeamPath(int RecordId, int SeamCode, IReadOnlyList<ModelVector3D> Points);
